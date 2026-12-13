using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using BuildingBlocks.Contracts.Basket;
using BuildingBlocks.Contracts.Catalog;
using Wolverine;

namespace Ordering.API.IntegrationTests.Contracts;

[Collection(nameof(OrderingApiCollection))]
public class MessageContractTests(OrderingApiFactory factory)
{
    private static readonly Guid FixedId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly DateTime FixedTime = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    // 1) What Basket writes today must match the agreed shape
    [Fact]
    public void BasketCheckedOut_JsonShape_MatchesSnapshot()
    {
        var message = new BasketCheckedOutIntegrationEvent(
            "user-1",
            "EGP",
            new CheckoutAddress("Tahrir St", "Cairo", "Egypt", "11511"),
            [new CheckoutItem(FixedId, "Phone", 100.50m, 2)])
        {
            Id = FixedId,
            OccurredOn = FixedTime
        };

        AssertMatchesSnapshot("BasketCheckedOut.snapshot", message);
    }

    // 2) A message written in the old shape must still be readable
    [Fact]
    public void BasketCheckedOut_OldMessage_IsStillReadable()
    {
        var json = File.ReadAllBytes(SnapshotPath("BasketCheckedOut.v1"));

        var message = (BasketCheckedOutIntegrationEvent)factory.MessageSerializer.ReadFromData(
            typeof(BasketCheckedOutIntegrationEvent), new Envelope { Data = json });

        Assert.Equal(FixedId, message.Id);
        Assert.Equal("user-1", message.BuyerId);
        Assert.Equal("EGP", message.Currency);
        Assert.Equal("Cairo", message.ShippingAddress.City);
        var item = Assert.Single(message.Items);
        Assert.Equal(100.50m, item.UnitPrice);
        Assert.Equal(2, item.Quantity);
    }

    // 3) Wolverine routes by the full type name: moving the class breaks consumers
    [Fact]
    public void BasketCheckedOut_TypeName_IsStable()
    {
        Assert.Equal(
            "BuildingBlocks.Contracts.Basket.BasketCheckedOutIntegrationEvent",
            typeof(BasketCheckedOutIntegrationEvent).FullName);
    }

    //4 ) What Basket writes today must match the agreed shape
    [Fact]
    public void StockReservationFailed_JsonShape_MatchesSnapshot()
    {
        var message = new StockReservationFailedIntegrationEvent(
            FixedId,
            "Out of stock")
        {
            Id = FixedId,
            OccurredOn = FixedTime
        };

        AssertMatchesSnapshot("StockReservationFailed.snapshot", message);
    }
      // 5) A message written in the old shape must still be readable
    [Fact]
    public void StockReservationFailed_OldMessage_IsStillReadable()
    {
        var json = File.ReadAllBytes(SnapshotPath("StockReservationFailed.v1"));

        var message = (StockReservationFailedIntegrationEvent)factory.MessageSerializer.ReadFromData(
            typeof(StockReservationFailedIntegrationEvent), new Envelope { Data = json });

        Assert.Equal(FixedId, message.Id);
        Assert.Equal("Out of stock", message.Reason);
    }
       // 6) Wolverine routes by the full type name: moving the class breaks consumers
    [Fact]
    public void StockReservationFailed_TypeName_IsStable()
    {
        Assert.Equal(
            "BuildingBlocks.Contracts.Catalog.StockReservationFailedIntegrationEvent",
            typeof(StockReservationFailedIntegrationEvent).FullName);
    }

    // ---------- helpers ----------

    private void AssertMatchesSnapshot(string name, object message)
    {
        var actual = Pretty(factory.MessageSerializer.Write(new Envelope(message)));
        var path = SnapshotPath(name);

        if (!File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, actual);
            Assert.Fail($"Snapshot created: {path}. Review it, commit it, run again.");
        }

        Assert.Equal(File.ReadAllText(path).TrimEnd(), actual.TrimEnd());
    }

    private static string Pretty(byte[] json) =>
        JsonNode.Parse(json)!.ToJsonString(new JsonSerializerOptions { WriteIndented = true });

    // Snapshots live next to this file in the repo, not in bin/
    private static string SnapshotPath(string name, [CallerFilePath] string here = "") =>
        Path.Combine(Path.GetDirectoryName(here)!, "Snapshots", $"{name}.json");
}