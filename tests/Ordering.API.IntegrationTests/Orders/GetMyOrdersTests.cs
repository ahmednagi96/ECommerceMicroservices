using System.Net;
using System.Net.Http.Json;
using BuildingBlocks.Authentication;
using Ordering.Application.DTOs.Orders.Queries;

namespace Ordering.API.IntegrationTests.Orders;

[Collection(nameof(OrderingApiCollection))]
public class GetMyOrdersTests(OrderingApiFactory factory)
{
    [Fact]
    public async Task GetMine_WithoutToken_Returns401()
    {
        var client = factory.CreateClient();

        var response = await client.GetAsync("/api/orders", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetMine_ReturnsOnlyTheCallersOrders()
    {
        var ct = TestContext.Current.CancellationToken;

        // Arrange: one order for me, one for someone else
        var me = $"user-{Guid.NewGuid()}";
        var someoneElse = $"user-{Guid.NewGuid()}";
        var myOrder = await factory.SeedOrderAsync(me);
        await factory.SeedOrderAsync(someoneElse);
        var client = factory.CreateClientAs(me, AppRoles.Customer);
        
        // Act
        var orders = await client.GetFromJsonAsync<List<OrderDetailsDTO>>("/api/orders", ct);

        // Assert
        Assert.NotNull(orders);
        var order = Assert.Single(orders);
        Assert.Equal(myOrder.Id.Value, order.Id);
    }
}