namespace BuildingBlocks.Contracts.Catalog;

public sealed record ReserveStockCommand(
    Guid OrderId,
    IReadOnlyList<StockItem> Items) : IntegrationCommand;

public sealed record StockItem(
    Guid ProductId,
    int Quantity);