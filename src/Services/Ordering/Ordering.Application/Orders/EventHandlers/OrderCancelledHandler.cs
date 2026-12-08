
using Microsoft.Extensions.Logging;
using Ordering.Application.Common;
using Ordering.Domain.Orders.Events;
namespace Ordering.Application.Orders.EventHandlers;
public class OrderCancelledHandler(ILogger<OrderCancelledHandler> logger,OrderingMetrics metrics)
    : IDomainEventHandler<OrderCancelledDomainEvent>
{
    public Task Handle(OrderCancelledDomainEvent e, CancellationToken ct)
    {
        logger.LogInformation("Order {OrderId} cancelled for {BuyerId}.", e.OrderId, e.BuyerId);
        metrics.OrderCancelled();    
        // هنا بعدين: إرسال إيميل
        return Task.CompletedTask;
    }
}