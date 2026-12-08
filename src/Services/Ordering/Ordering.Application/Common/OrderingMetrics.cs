using System.Diagnostics.Metrics;

namespace Ordering.Application.Common;

// 13.4: business metrics for Ordering
public sealed class OrderingMetrics
{
    public const string MeterName = "ECommerce.Ordering";

    private readonly Counter<long> _ordersCompleted;

    public OrderingMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MeterName);

        _ordersCompleted = meter.CreateCounter<long>(
            "ordering.orders.completed",
            unit: "{order}",
            description: "Orders that reached a final state (confirmed or cancelled)");
    }

    public void OrderConfirmed() =>
        _ordersCompleted.Add(1, new KeyValuePair<string, object?>("order.status", "confirmed"));

    public void OrderCancelled() =>
        _ordersCompleted.Add(1, new KeyValuePair<string, object?>("order.status", "cancelled"));
}