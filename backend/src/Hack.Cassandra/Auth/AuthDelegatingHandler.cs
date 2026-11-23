using System.Net;
using System.Net.Http.Headers;

namespace Hack.Cassandra.Auth
{
    public sealed class AuthDelegatingHandler(CassandraSession session) : DelegatingHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var token = await session.GetAccessTokenAsync(ct);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            var response = await base.SendAsync(request, ct);

            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                response.Dispose();
                token = await session.ForceRefreshAsync(token, ct);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                response = await base.SendAsync(request, ct);
            }

            for (var attempt = 0; response.StatusCode == (HttpStatusCode)429 && attempt < 3; attempt++)
            {
                var retryAfterMs = await CassandraAuthClient.TryReadRetryAfterAsync(response, ct) ?? 250 * (attempt + 1);
                response.Dispose();
                await Task.Delay(Math.Min(retryAfterMs, 5000), ct);
                response = await base.SendAsync(request, ct);
            }

            return response;
        }
    }
}
