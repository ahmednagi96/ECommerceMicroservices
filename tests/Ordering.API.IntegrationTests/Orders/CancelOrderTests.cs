using System.Net;
using System.Net.Http.Json;
using BuildingBlocks.Authentication;
using Microsoft.AspNetCore.Mvc;
using Ordering.Domain.Orders;

namespace Ordering.API.IntegrationTests.Orders;

[Collection(nameof(OrderingApiCollection))]
public class CancelOrderTests(OrderingApiFactory factory)
{
    private static string NewUser() => $"user-{Guid.NewGuid()}";

    [Fact]
    public async Task Cancel_OwnPendingOrder_Returns204_AndOrderIsCancelled()
    {
        var ct = TestContext.Current.CancellationToken;
        var me = NewUser();
        var order = await factory.SeedOrderAsync(me);
        var client = factory.CreateClientAs(me, AppRoles.Customer);

        var response = await client.PostAsync($"/api/orders/{order.Id.Value}/cancel", null, ct);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var saved = await factory.FindOrderAsync(order.Id);
        Assert.Equal(OrderStatus.Cancelled, saved!.Status);
    }

    [Fact]
    public async Task Cancel_SomeoneElsesOrder_Returns404_AndOrderIsUntouched()
    {
        var ct = TestContext.Current.CancellationToken;
        var order = await factory.SeedOrderAsync(NewUser());
        var attacker = factory.CreateClientAs(NewUser(), AppRoles.Customer);

        var response = await attacker.PostAsync($"/api/orders/{order.Id.Value}/cancel", null, ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var saved = await factory.FindOrderAsync(order.Id);
        Assert.Equal(OrderStatus.Pending, saved!.Status);
    }

    [Fact]
    public async Task Cancel_SomeoneElsesOrder_LooksExactlyLikeAMissingOrder()
    {
        var ct = TestContext.Current.CancellationToken;
        var order = await factory.SeedOrderAsync(NewUser());
        var attacker = factory.CreateClientAs(NewUser(), AppRoles.Customer);

        var notMine = await attacker.PostAsync($"/api/orders/{order.Id.Value}/cancel", null, ct);
        var missing = await attacker.PostAsync($"/api/orders/{Guid.NewGuid()}/cancel", null, ct);

        Assert.Equal(missing.StatusCode, notMine.StatusCode);
        var notMineBody = await notMine.Content.ReadFromJsonAsync<ProblemDetails>(ct);
        var missingBody = await missing.Content.ReadFromJsonAsync<ProblemDetails>(ct);
        Assert.Equal(missingBody!.Title, notMineBody!.Title);
    }

    [Fact]
    public async Task Cancel_AsAdmin_AnyonesOrder_Returns204()
    {
        var ct = TestContext.Current.CancellationToken;
        var order = await factory.SeedOrderAsync(NewUser());
        var admin = factory.CreateClientAs(NewUser(), AppRoles.Customer, AppRoles.Admin);

        var response = await admin.PostAsync($"/api/orders/{order.Id.Value}/cancel", null, ct);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var saved = await factory.FindOrderAsync(order.Id);
        Assert.Equal(OrderStatus.Cancelled, saved!.Status);
    }
}