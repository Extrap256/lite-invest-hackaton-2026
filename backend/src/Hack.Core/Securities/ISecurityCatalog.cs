using Hack.Core.Securities.models;

namespace Hack.Core.Securities
{
    public interface ISecurityCatalog
    {
        bool IsReady { get; }
        bool TryGet(string securityId, out SecurityInfo security);
        IReadOnlyList<SecurityInfo> Search(string? query, int limit = 50);
        Task EnsureReadyAsync(CancellationToken ct = default);
    }
}
