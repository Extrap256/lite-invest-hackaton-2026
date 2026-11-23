using Hack.Cassandra.Auth.Models;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Hack.Cassandra.Auth
{
    /// <summary>
    /// Единственный владелец пары токенов: вход, продление на 80% срока, повтор при ошибках
    /// </summary>
    public sealed class CassandraSession(
    CassandraAuthClient auth,
    IOptions<CassandraOptions> options,
    ILogger<CassandraSession> logger) : BackgroundService
    {
        private readonly SemaphoreSlim _gate = new(1, 1);
        private TokenPair? _tokens;
        private DateTimeOffset _refreshAt;

        public bool IsAuthenticated => Volatile.Read(ref _tokens) is not null;

        public async Task<string> GetAccessTokenAsync(CancellationToken ct = default)
        {
            await _gate.WaitAsync(ct);
            try
            {
                if (_tokens is null)
                    await LoginAsync(ct);
                else if (DateTimeOffset.UtcNow >= _tokens.ExpiresAt)
                    await RefreshAsync(ct);
                return _tokens!.AccessToken;
            }
            finally { _gate.Release(); }
        }

        /// <summary>
        /// Продление после 401. Если токен уже сменился другим вызовом — возвращает актуальный
        /// </summary>
        public async Task<string> ForceRefreshAsync(string staleToken, CancellationToken ct = default)
        {
            await _gate.WaitAsync(ct);
            try
            {
                if (_tokens is null)
                    await LoginAsync(ct);
                else if (_tokens.AccessToken == staleToken)
                    await RefreshAsync(ct);
                return _tokens!.AccessToken;
            }
            finally { _gate.Release(); }
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            try
            {
                while (!stoppingToken.IsCancellationRequested)
                {
                    TimeSpan delay;
                    await _gate.WaitAsync(stoppingToken);
                    try
                    {
                        if (_tokens is null) await LoginAsync(stoppingToken);
                        else if (DateTimeOffset.UtcNow >= _refreshAt) await RefreshAsync(stoppingToken);

                        delay = _refreshAt - DateTimeOffset.UtcNow;
                        if (delay < TimeSpan.FromSeconds(1)) delay = TimeSpan.FromSeconds(1);
                    }
                    catch (CassandraAuthException ex)
                    {
                        logger.LogWarning("Cassandra auth: {Message}", ex.Message);
                        delay = TimeSpan.FromMilliseconds(ex.RetryAfterMs ?? 15_000);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        logger.LogWarning(ex, "Cassandra auth недоступна, повтор через 15 с");
                        delay = TimeSpan.FromSeconds(15);
                    }
                    finally { _gate.Release(); }

                    await Task.Delay(delay, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        }

        private async Task LoginAsync(CancellationToken ct)
        {
            var o = options.Value;
            if (string.IsNullOrWhiteSpace(o.Email) || string.IsNullOrWhiteSpace(o.Password))
                throw new CassandraAuthException(0, null, "Не заданы CASSANDRA__EMAIL / CASSANDRA__PASSWORD");

            SetTokens(await auth.LoginAsync(o.Email, o.Password, ct));
            logger.LogInformation("Cassandra: вход выполнен, токен до {ExpiresAt:O}", _tokens!.ExpiresAt);
        }

        private async Task RefreshAsync(CancellationToken ct)
        {
            try
            {
                SetTokens(await auth.RefreshAsync(_tokens!, ct));
                logger.LogDebug("Cassandra: токен продлён до {ExpiresAt:O}", _tokens!.ExpiresAt);
            }
            catch (CassandraAuthException ex) when (ex.Status is 400 or 401 or 403)
            {
                // Refresh-пара умерла (ротация/отзыв) — терминал завершает сессию, мы входим заново.
                logger.LogWarning("Cassandra: refresh отклонён ({Status}), повторный вход", ex.Status);
                _tokens = null;
                await LoginAsync(ct);
            }
        }

        private void SetTokens(TokenPair pair)
        {
            _tokens = pair;
            _refreshAt = DateTimeOffset.UtcNow + (pair.ExpiresAt - DateTimeOffset.UtcNow) * 0.8;
        }
    }
}
