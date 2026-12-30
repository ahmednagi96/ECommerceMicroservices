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

    [Theory]
    [InlineData("pageNumber=0")]
    [InlineData("pageNumber=101")]
    [InlineData("pageNumber=abc")]
    [InlineData("pageSize=0")]
    [InlineData("pageSize=101")]
    public async Task GetMine_WithInvalidPaging_Returns400(string query)
    {
        var client = factory.CreateClientAs($"user-{Guid.NewGuid()}", AppRoles.Customer);

        var response = await client.GetAsync($"/api/orders?{query}", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task GetMine_WithMaxPagingValues_Returns200()
    {
        var client = factory.CreateClientAs($"user-{Guid.NewGuid()}", AppRoles.Customer);

        var response = await client.GetAsync(
            "/api/orders?pageNumber=100&pageSize=100", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task GetMine_ReturnsPagesNewestFirst()
    {
        var ct = TestContext.Current.CancellationToken;

        // Arrange: 25 orders, then flip the ids so the newest comes first
        var me = $"user-{Guid.NewGuid()}";
        var ids = new List<Guid>();
        for (var i = 0; i < 25; i++)
        {
            ids.Add((await factory.SeedOrderAsync(me)).Id.Value);
            await Task.Delay(5, ct);   // a distinct CreatedAt for each order
        }
        ids.Reverse();
        var client = factory.CreateClientAs(me, AppRoles.Customer);

        // Act
        var defaultPage = await client.GetFromJsonAsync<List<OrderDetailsDTO>>("/api/orders", ct);
        var secondPage = await client.GetFromJsonAsync<List<OrderDetailsDTO>>("/api/orders?pageNumber=2", ct);
        var customSize = await client.GetFromJsonAsync<List<OrderDetailsDTO>>("/api/orders?pageNumber=2&pageSize=10", ct);

        // Assert
        Assert.Equal(ids.Take(20), defaultPage!.Select(o => o.Id));
        Assert.Equal(ids.Skip(20), secondPage!.Select(o => o.Id));
        Assert.Equal(ids.Skip(10).Take(10), customSize!.Select(o => o.Id));
    }
}