namespace BuildingBlocks.Contracts.Catalog;

// Catalog reserved every item of the order
public sealed record StockReservedIntegrationEvent(
    Guid OrderId) : IntegrationEvent;

// Catalog could not reserve (not enough stock, unknown product, ...)
public sealed record StockReservationFailedIntegrationEvent(
    Guid OrderId,
    string Reason) : IntegrationEvent;