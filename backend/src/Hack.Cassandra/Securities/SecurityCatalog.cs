using Hack.Cassandra.Auth;
using Hack.Core.Securities;
using Hack.Core.Securities.models;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Hack.Cassandra.Securities
{
    public sealed class SecurityCatalog(
    IHttpClientFactory httpFactory,
    ILogger<SecurityCatalog> logger) : BackgroundService, ISecurityCatalog
    {
        private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(30);
        private static readonly int[] Boards = [0, 1, 2];

        private readonly SemaphoreSlim _loadGate = new(1, 1);
        private Dictionary<string, SecurityInfo>? _snapshot;
        private DateTimeOffset _loadedAt;

        public bool IsReady => Volatile.Read(ref _snapshot) is not null;

        public bool TryGet(string securityId, out SecurityInfo security)
        {
            var snapshot = Volatile.Read(ref _snapshot);
            if (snapshot is not null && snapshot.TryGetValue(securityId, out var found))
            {
                security = found;
                return true;
            }
            security = null!;
            return false;
        }

        public IReadOnlyList<SecurityInfo> Search(string? query, int limit = 50)
        {
            var snapshot = Volatile.Read(ref _snapshot);
            return snapshot is null ? [] : SecuritySearch.Search(snapshot.Values, query, limit);
        }

        public async Task EnsureReadyAsync(CancellationToken ct = default)
        {
            if (Fresh()) return;
            try { await LoadIfStaleAsync(ct); }
            catch (Exception ex) when (ex is not OperationCanceledException && Volatile.Read(ref _snapshot) is not null)
            {
                // Есть устаревший кэш — лучше отдать его, чем 503.
            }
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                TimeSpan delay;
                try
                {
                    await LoadIfStaleAsync(stoppingToken);
                    delay = _loadedAt + Ttl - DateTimeOffset.UtcNow;
                    if (delay < TimeSpan.FromMinutes(1)) delay = TimeSpan.FromMinutes(1);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Справочник: обновление не удалось, повтор через 30 с");
                    delay = TimeSpan.FromSeconds(30);
                }
                try { await Task.Delay(delay, stoppingToken); }
                catch (OperationCanceledException) { break; }
            }
        }

        private bool Fresh() => Volatile.Read(ref _snapshot) is not null && DateTimeOffset.UtcNow < _loadedAt + Ttl;

        private async Task LoadIfStaleAsync(CancellationToken ct)
        {
            if (Fresh()) return;
            await _loadGate.WaitAsync(ct);
            try
            {
                if (Fresh()) return;
                var loaded = await LoadAllAsync(ct);
                if (loaded.Count == 0)
                    throw new InvalidOperationException("Справочник пуст: /Security/{board} не вернул инструментов");

                var snapshot = new Dictionary<string, SecurityInfo>(StringComparer.OrdinalIgnoreCase);
                foreach (var s in loaded) snapshot[s.Id] = s;
                Volatile.Write(ref _snapshot, snapshot);
                _loadedAt = DateTimeOffset.UtcNow;
                logger.LogInformation("Справочник обновлён: {Count} инструментов", snapshot.Count);
            }
            finally { _loadGate.Release(); }
        }

        private async Task<List<SecurityInfo>> LoadAllAsync(CancellationToken ct)
        {
            var result = new List<SecurityInfo>();
            foreach (var board in Boards)
            {
                var rows = await LoadBoardAsync(board, pageSize: 100, ct);
                // Наблюдение 17.10: /Security/2 с pageSize=100 отдавал пусто, с дефолтным размером — данные.
                if (rows.Count == 0) rows = await LoadBoardAsync(board, pageSize: 30, ct);
                result.AddRange(rows);
                logger.LogDebug("Справочник: борд {Board} — {Count} инструментов", board, rows.Count);
            }
            return result;
        }

        private async Task<List<SecurityInfo>> LoadBoardAsync(int board, int pageSize, CancellationToken ct)
        {
            var rows = new List<SecurityInfo>();
            for (var page = 1; page <= 50; page++)
            {
                using var http = httpFactory.CreateClient(CassandraServiceCollectionExtensions.HttpClientName);
                var url = $"/Security/{board}?pageNumber={page}&pageSize={pageSize}&favorite=0";
                using var resp = await http.GetAsync(url, ct);
                resp.EnsureSuccessStatusCode();
                var parsed = SecurityCatalogParser.ParsePage(await resp.Content.ReadAsStringAsync(ct));
                rows.AddRange(parsed.Items);
                if (parsed.RawCount < pageSize) break;
                await Task.Delay(50, ct); // равномерно, без burst-нагрузки
            }
            return rows;
        }
    }
}
