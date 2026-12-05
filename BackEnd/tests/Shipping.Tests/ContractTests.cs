using Samagra.Contracts.Shipping;
using Shouldly;

namespace Shipping.Tests;

/// <summary>
/// Phase 1 has no Shipment entity yet, so these guard the contract itself:
/// the ids must stay Guid (the pasted plan said int, the codebase uses Guid)
/// and the queue names are shared so publisher and consumer cannot drift.
/// </summary>
public class ContractTests
{
    [Fact]
    public void Order_and_product_ids_are_guids()
    {
        typeof(OrderConfirmed).GetProperty(nameof(OrderConfirmed.OrderId))!
            .PropertyType.ShouldBe(typeof(Guid));
        typeof(OrderLine).GetProperty(nameof(OrderLine.ProductId))!
            .PropertyType.ShouldBe(typeof(Guid));
        typeof(ShipmentDispatched).GetProperty(nameof(ShipmentDispatched.OrderId))!
            .PropertyType.ShouldBe(typeof(Guid));
    }

    [Fact]
    public void Address_snapshot_matches_the_order_columns()
    {
        var names = typeof(ShippingAddress).GetProperties().Select(p => p.Name).ToArray();

        names.ShouldContain("PostalCode");   // entity says PostalCode, not PinCode
        names.ShouldNotContain("PinCode");
        foreach (var expected in new[] { "Name", "Line1", "Line2", "City", "State", "Country", "Phone" })
            names.ShouldContain(expected);
    }

    [Fact]
    public void Every_event_carries_an_idempotency_key()
    {
        foreach (var type in new[]
                 {
                     typeof(OrderConfirmed), typeof(OrderCancelled),
                     typeof(ShipmentDispatched), typeof(ShipmentDelivered)
                 })
        {
            type.GetProperty("EventId").ShouldNotBeNull($"{type.Name} needs an EventId");
        }
    }

    [Fact]
    public void Queue_names_are_distinct()
    {
        var queues = new[]
        {
            ShippingQueues.OrderConfirmed, ShippingQueues.OrderCancelled,
            ShippingQueues.ShipmentDispatched, ShippingQueues.ShipmentDelivered
        };

        queues.Distinct().Count().ShouldBe(queues.Length);
    }
}
