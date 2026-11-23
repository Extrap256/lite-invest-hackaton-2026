using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Hack.Cassandra.Auth.Models;

namespace Hack.Cassandra.Auth
{
    public sealed class CassandraAuthClient(IHttpClientFactory factory)
    {
        public Task<TokenPair> LoginAsync(string email, string password, CancellationToken ct) =>
            PostAsync("/api/Authentication/login", new { email, password }, ct);

        // Продлевать только парой {refreshToken, accessToken}; refresh ротируется — один владелец (CassandraSession).
        public Task<TokenPair> RefreshAsync(TokenPair current, CancellationToken ct) =>
            PostAsync("/api/Authentication/refresh",
                new { refreshToken = current.RefreshToken, accessToken = current.AccessToken }, ct);

        private async Task<TokenPair> PostAsync(string url, object body, CancellationToken ct)
        {
            using var http = factory.CreateClient(CassandraServiceCollectionExtensions.AuthClientName);
            using var resp = await http.PostAsJsonAsync(url, body, CassandraJson.Web, ct);

            if (resp.StatusCode == (HttpStatusCode)429)
                throw new CassandraAuthException(429, await TryReadRetryAfterAsync(resp, ct),
                    "429: слишком частые запросы аутентификации");

            if (resp.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                throw new CassandraAuthException((int)resp.StatusCode, null,
                    $"{(int)resp.StatusCode}: {await resp.Content.ReadAsStringAsync(ct)}");

            resp.EnsureSuccessStatusCode();

            var dto = await resp.Content.ReadFromJsonAsync<AuthResponse>(CassandraJson.Web, ct)
                      ?? throw new CassandraAuthException(500, null, "Пустой ответ аутентификации");

            var minutes = dto.ExpireMinute > 0 ? dto.ExpireMinute : 30;
            return new TokenPair(dto.AccessToken, dto.RefreshToken, DateTimeOffset.UtcNow.AddMinutes(minutes));
        }

        internal static async Task<int?> TryReadRetryAfterAsync(HttpResponseMessage resp, CancellationToken ct)
        {
            try
            {
                using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
                return doc.RootElement.TryGetProperty("retryAfter", out var v) && v.TryGetInt32(out var ms) ? ms : null;
            }
            catch { return null; }
        }
    }
}
