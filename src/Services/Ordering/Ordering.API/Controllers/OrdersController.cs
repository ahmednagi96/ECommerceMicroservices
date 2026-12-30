using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Ordering.Application.Orders.Queries;
using Ordering.Domain.Exceptions;
using Ordering.Domain.Orders;
using Ordering.Domain.ValueObjects;
using BuildingBlocks.Authentication;
using BuildingBlocks.Pagination;
using Ordering.Infrastructure.Data;
using Wolverine.EntityFrameworkCore;
using BuildingBlocks.Contracts.Catalog;
using Microsoft.EntityFrameworkCore;

namespace Ordering.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Produces("application/json")]
public class OrdersController(IOrderRepository orderRepository, ILogger<OrdersController> logger,IOrderQueries OrderQueries) : ControllerBase
{

    // POST api/orders/{id}/cancel
    [Authorize]
    [HttpPost("{id:guid}/cancel")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Cancel(
        Guid id, [FromServices] IDbContextOutbox<OrderingDbContext> outbox, CancellationToken cancellationToken)
    {
        var order = await orderRepository.GetByIdAsync(new OrderId(id), cancellationToken);
        if (order is null || !CanAccess(order))
            return Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Order not found",
                detail: $"Order '{id}' was not found.");

        // Confirmed = the saga finished WITH a reservation → the stock is ours
        var stockWasReserved = order.Status == OrderStatus.Confirmed;

        try
        {
            order.Cancel();
        }
        catch (DomainException ex)
        {
            logger.LogWarning("Domain rule violated on order {OrderId}: {Reason}", id, ex.Message);
            return Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Business rule violation",
                detail: ex.Message);
        }

        // NEW 11.6) Give the stock back (queued in memory, not sent yet)
        if (stockWasReserved)
            await outbox.PublishAsync(new ReleaseStockCommand(order.Id.Value));

        // ONE transaction: cancelled order + outbox row, THEN send to RabbitMQ
        try
        {
            await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Order changed",
                detail: "The order was updated a moment ago. Refresh and try again.");
        }        return NoContent();
    }
    private bool CanAccess(Order order) =>
    User.IsInRole(AppRoles.Admin) || order.BuyerId == User.GetRequiredUserId();


    // GET api/orders?pageNumber=1&pageSize=20  (newest first; buyerId comes from the token's "sub" claim)
    [Authorize]
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetMine([FromQuery] PageRequest paging, CancellationToken cancellationToken)
    {
        var buyerId = User.GetRequiredUserId();
        var orders = await OrderQueries.GetByBuyerAsync(buyerId, paging, cancellationToken);
        return Ok(orders);
    }
}
