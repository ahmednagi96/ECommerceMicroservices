using Catalog.Domain.Exceptions;

namespace Catalog.Domain.Catalog;

public enum StockReservationStatus
{
    Reserved = 1,   // stock was taken for this order
    Rejected = 2,   // not enough stock, nothing was taken
    Released = 3    // stock was given back (compensation, 11.6)
}

public class StockReservation
{
    private readonly List<StockReservationItem> _items = new();

    public Guid Id { get; private set; }
    public Guid OrderId { get; private set; }
    public StockReservationStatus Status { get; private set; }
    public string? RejectionReason { get; private set; }
    public DateTime CreatedAt { get; private set; }

    public IReadOnlyCollection<StockReservationItem> Items => _items.AsReadOnly();

    private StockReservation() { } // EF Core

    public static StockReservation Reserved(Guid orderId, IEnumerable<(Guid ProductId, int Quantity)> items)
    {
        var reservation = New(orderId, StockReservationStatus.Reserved);
        foreach (var (productId, quantity) in items)
            reservation._items.Add(new StockReservationItem(productId, quantity));
        return reservation;
    }

    public static StockReservation Rejected(Guid orderId, string reason)
    {
        var reservation = New(orderId, StockReservationStatus.Rejected);
        reservation.RejectionReason = reason;
        return reservation;
    }

    public void MarkReleased()
    {
        if (Status != StockReservationStatus.Reserved)
            throw new DomainException("Only a reserved reservation can be released.");

        Status = StockReservationStatus.Released;
    }
    private static StockReservation New(Guid orderId, StockReservationStatus status) => new()
    {
        Id = Guid.NewGuid(),
        OrderId = orderId,
        Status = status,
        CreatedAt = DateTime.UtcNow
    };
}

public class StockReservationItem
{
    public Guid ProductId { get; private set; }
    public int Quantity { get; private set; }

    private StockReservationItem() { } // EF Core

    internal StockReservationItem(Guid productId, int quantity)
    {
        ProductId = productId;
        Quantity = quantity;
    }
}