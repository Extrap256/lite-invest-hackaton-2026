namespace Hack.Core.Securities.models
{
    /// <summary>
    /// Метаданные инструмента. PriceStep/PriceStepCost — рубли, Lot — лот терминала
    /// </summary>
    public sealed record SecurityInfo(
    string Id,
    string Name,
    string ShortName,
    string? Isin,
    int Board,
    int Lot,
    int Decimals,
    decimal PriceStep,
    decimal PriceStepCost);
}
