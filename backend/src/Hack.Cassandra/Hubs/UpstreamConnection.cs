using System.Text.Json;
using System.Threading.Channels;
using Hack.Cassandra.Auth;
using Hack.Core.Market;
using Hack.Core.Market.Models;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Logging;

namespace Hack.Cassandra.Hubs
{
    public sealed class UpstreamConnection : IAsyncDisposable
    {
        private readonly HubConnection _conn;
        private readonly SemaphoreSlim _lifecycle = new(1, 1);
        private readonly CancellationTokenSource _cts = new();
        private readonly ChannelWriter<UpstreamMessage> _out;
        private readonly ILogger _logger;
        private readonly TimeSpan _silenceTimeout;
        private readonly Task _supervisor;
        private int _needSnapshot = 1;
        private long _lastDataTicks;
        private TaskCompletionSource _closedTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public HubKind Kind { get; }
        public string SecurityId { get; }

        public UpstreamConnection(HubKind kind, string securityId, Uri hubUrl, CassandraSession session,
            ChannelWriter<UpstreamMessage> output, TimeSpan silenceTimeout, ILogger logger)
        {
            Kind = kind;
            SecurityId = securityId;
            _out = output;
            _logger = logger;
            _silenceTimeout = silenceTimeout;
            TouchData();

            _conn = new HubConnectionBuilder()
                .WithUrl(hubUrl, o => o.AccessTokenProvider = async () => await session.GetAccessTokenAsync())
                .WithAutomaticReconnect(new ExponentialRetryPolicy())
                .Build();

            if (kind == HubKind.OrderBook)
                _conn.On<JsonElement>("OrderBook", OnOrderBook);
            else
            {
                _conn.On<JsonElement>("Tick", OnTicks);
                _conn.On<JsonElement>("ChangePrice", _ => TouchData()); // процент за сессию — данные не нужны, но это признак жизни
            }

            _conn.Reconnecting += _ => { Emit(UpstreamState.Reconnecting, "Обрыв, переподключение"); return Task.CompletedTask; };
            _conn.Reconnected += _ =>
            {
                Interlocked.Exchange(ref _needSnapshot, 1);
                TouchData();
                Emit(UpstreamState.Live, null);
                return Task.CompletedTask;
            };
            _conn.Closed += _ => { _closedTcs.TrySetResult(); return Task.CompletedTask; };

            _supervisor = Task.Run(() => SuperviseAsync(_cts.Token));
        }

        private void OnOrderBook(JsonElement payload)
        {
            TouchData();
            var snapshot = Interlocked.Exchange(ref _needSnapshot, 0) == 1;
            var frame = HubFrameParsers.ParseOrderBook(payload, SecurityId, snapshot, DateTimeOffset.UtcNow);
            if (frame is not null) _out.TryWrite(frame);
            else if (snapshot) Interlocked.Exchange(ref _needSnapshot, 1); // невалидный кадр не съедает снимок
        }

        private void OnTicks(JsonElement payload)
        {
            TouchData();
            var history = Interlocked.Exchange(ref _needSnapshot, 0) == 1;
            var batch = HubFrameParsers.ParseTicks(payload, SecurityId, history, DateTimeOffset.UtcNow);
            if (batch is not null) _out.TryWrite(batch);
            else if (history) Interlocked.Exchange(ref _needSnapshot, 1);
        }

        private async Task SuperviseAsync(CancellationToken ct)
        {
            var attempt = 0;
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    await _lifecycle.WaitAsync(ct);
                    try
                    {
                        if (_conn.State == HubConnectionState.Disconnected)
                        {
                            await _conn.StartAsync(ct);
                            Interlocked.Exchange(ref _needSnapshot, 1);
                            TouchData();
                            attempt = 0;
                            Emit(UpstreamState.Live, null);
                            _logger.LogInformation("Upstream {Hub}/{Security}: подключено", Kind, SecurityId);
                        }
                    }
                    finally { _lifecycle.Release(); }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
                catch (Exception ex)
                {
                    Emit(UpstreamState.Reconnecting, ex.Message);
                    _logger.LogWarning(ex, "Upstream {Hub}/{Security}: подключение не удалось", Kind, SecurityId);
                }

                // Живём до закрытия/запроса рестарта, по пути проверяем молчание данных.
                try
                {
                    while (!ct.IsCancellationRequested)
                    {
                        var closed = _closedTcs.Task;
                        await Task.WhenAny(closed, Task.Delay(TimeSpan.FromSeconds(5), ct));
                        if (ct.IsCancellationRequested) break;

                        var silent = _conn.State == HubConnectionState.Connected &&
                                     DateTimeOffset.UtcNow - LastData > _silenceTimeout;
                        if (silent)
                        {
                            _logger.LogWarning("Upstream {Hub}/{Security}: молчит {Seconds}с при живом соединении — реконнект",
                                Kind, SecurityId, (int)_silenceTimeout.TotalSeconds);
                            Emit(UpstreamState.Reconnecting, "Нет данных — принудительное переподключение");
                        }

                        if (closed.IsCompleted || silent || _conn.State == HubConnectionState.Disconnected)
                        {
                            await _lifecycle.WaitAsync(ct);
                            try { await _conn.StopAsync(ct); }
                            finally { _lifecycle.Release(); }
                            break;
                        }
                    }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }

                if (ct.IsCancellationRequested) break;

                _closedTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                try { await Task.Delay(ExponentialRetryPolicy.Delay(attempt), ct); }
                catch (OperationCanceledException) { break; }
                attempt++;
            }
        }

        private void TouchData() => Interlocked.Exchange(ref _lastDataTicks, DateTimeOffset.UtcNow.Ticks);
        private DateTimeOffset LastData => new(Interlocked.Read(ref _lastDataTicks), TimeSpan.Zero);
        private void Emit(UpstreamState state, string? message) =>
            _out.TryWrite(new UpstreamStatus(SecurityId, Kind, state, message));

        public async ValueTask DisposeAsync()
        {
            await _cts.CancelAsync();
            try { await _supervisor; } catch (OperationCanceledException) { }
            await _conn.DisposeAsync();
            _lifecycle.Dispose();
            _cts.Dispose();
        }
    }
}
