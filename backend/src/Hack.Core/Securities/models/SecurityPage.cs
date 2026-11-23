namespace Hack.Core.Securities.models
{
    public sealed record SecurityPage(int RawCount, IReadOnlyList<SecurityInfo> Items);
}
