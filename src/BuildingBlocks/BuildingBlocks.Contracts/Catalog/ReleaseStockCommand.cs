namespace BuildingBlocks.Contracts.Catalog;

public sealed record ReleaseStockCommand(Guid OrderId) : IntegrationCommand;