using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Ordering.Domain.Orders;
using Ordering.Domain.ValueObjects;

namespace Ordering.API.IntegrationTests.Persistence;

[Collection(nameof(OrderingApiCollection))]
public class OrderPersistenceTests(OrderingApiFactory factory)
{
    private static Order NewOrder(Guid? checkoutId = null)
    {
        var order = Order.Create(
            "user-1",
            Address.Create("Tahrir St", "Cairo", "Egypt", "11511"),
            "EGP",
            checkoutId);

        order.AddItem(Guid.NewGuid(), "Phone", Money.Of(100.50m, "EGP"), 2);
        return order;
    }

    [Fact]
    public async Task SaveThenLoad_InNewScope_RestoresTheWholeAggregate()
    {
        var ct = TestContext.Current.CancellationToken;
        var order = NewOrder();
        Order? result;
        // Act 1: save with one scope (one DbContext)
        using (var scope = factory.Services.CreateScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<IOrderRepository>();
            repo.Add(order);
            await repo.SaveChangesAsync(ct);
            result=await repo.GetByIdAsync(order.Id, ct);

        }

        // Act 2: load with a NEW scope (fresh DbContext, nothing cached)
        Order? loaded;
        using (var scope = factory.Services.CreateScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<IOrderRepository>();
            loaded = await repo.GetByIdAsync(order.Id, ct);
        }

        // Assert
        Assert.NotNull(loaded);
        Assert.Same(result, order);
        Assert.NotSame(loaded, order);
        Assert.Equal("user-1", loaded.BuyerId);
        Assert.Equal(order.Status, loaded.Status);
        Assert.Equal(order.ShippingAddress, loaded.ShippingAddress);

        var item = Assert.Single(loaded.Items);
        Assert.Equal(Money.Of(100.50m, "EGP"), item.UnitPrice);
        Assert.Equal(Money.Of(201m, "EGP"), loaded.Total);
    }

    [Fact]
    public async Task SaveTwoOrders_WithSameCheckoutId_IsRejectedByDatabase()
    {
        var ct = TestContext.Current.CancellationToken;
        var checkoutId = Guid.NewGuid();

        using var scope = factory.Services.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IOrderRepository>();

        repo.Add(NewOrder(checkoutId));
        repo.Add(NewOrder(checkoutId));

        await Assert.ThrowsAsync<DbUpdateException>(() => repo.SaveChangesAsync(ct));
    }


    [Fact]
    public async Task TwoWritersOnTheSameOrder_SecondSaveIsRejected()
    {
        var ct = TestContext.Current.CancellationToken;
        var order = await factory.SeedOrderAsync("user-race");

        using var sagaScope = factory.Services.CreateScope();
        using var customerScope = factory.Services.CreateScope();
        var sagaRepo = sagaScope.ServiceProvider.GetRequiredService<IOrderRepository>();
        var customerRepo = customerScope.ServiceProvider.GetRequiredService<IOrderRepository>();

        // Both read the order while it is Pending
        var seenBySaga = await sagaRepo.GetByIdAsync(order.Id, ct);
        var seenByCustomer = await customerRepo.GetByIdAsync(order.Id, ct);

        // The saga saves first
        seenBySaga!.Confirm();
        await sagaRepo.SaveChangesAsync(ct);

        // The customer saves an old copy: must fail
        seenByCustomer!.Cancel();
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(
            () => customerRepo.SaveChangesAsync(ct));
    }
}