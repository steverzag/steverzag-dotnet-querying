using System.Linq.Expressions;

namespace Steverzag.PropertySelectors.Tests;

#nullable disable
public class UnannotatedOrder
{
    public int Id { get; set; }
    public UnannotatedShipment Shipment { get; set; }
    public UnannotatedShipment Invoice { get; set; }
    public DateTime PlacedAt { get; set; }
}

public class UnannotatedShipment
{
    public DateTime ShippedAt { get; set; }
    public string Carrier { get; set; }
}
#nullable restore

/// <summary>
/// Decision 102: a policy can say a member can be null where its type and annotation don't, as for an optional
/// navigation in code without nullable annotations. Null then propagates through it as through an annotated one.
/// </summary>
public class MayBeNullHintTests
{
    private static readonly SelectorPolicy OptionalShipment
        = SelectorPolicy.All.MayBeNull((type, property) => type == typeof(UnannotatedOrder) && property.Name == nameof(UnannotatedOrder.Shipment));

    private static readonly UnannotatedOrder NotShipped = new() { Id = 1 };

    private static readonly UnannotatedOrder Shipped = new() { Id = 2, Shipment = new() { ShippedAt = new(2026, 3, 1), Carrier = "Post" } };

    private static object? Run(PropertySelector<UnannotatedOrder> selector, UnannotatedOrder order)
    {
        var parameter = Expression.Parameter(typeof(UnannotatedOrder), "o");
        var body = SelectorExpressions.CreateMemberAccess(parameter, selector);
        return Expression.Lambda(Expression.Convert(body, typeof(object)), parameter).Compile().DynamicInvoke(order);
    }

    private static Type Built(PropertySelector<UnannotatedOrder> selector)
        => SelectorExpressions.CreateMemberAccess(Expression.Parameter(typeof(UnannotatedOrder), "o"), selector).Type;

    [Fact]
    public void WithoutTheHint_AnUnannotatedReference_IsNotNull()
    {
        PropertySelector<UnannotatedOrder> selector = "Shipment.ShippedAt";

        Assert.Equal(typeof(DateTime), selector.Type);
        Assert.ThrowsAny<Exception>(() => Run(selector, NotShipped));
    }

    [Fact]
    public void WithTheHint_AValueBehindIt_IsNullable_AndPropagatesNull()
    {
        var selector = OptionalShipment.Parse<UnannotatedOrder>("Shipment.ShippedAt");

        Assert.Equal(typeof(DateTime?), selector.Type);
        Assert.Equal(typeof(DateTime?), Built(selector));
        Assert.Null(Run(selector, NotShipped));
        Assert.Equal(new DateTime(2026, 3, 1), Run(selector, Shipped));
    }

    [Fact]
    public void ThroughAFunction_TheHintStillApplies()
    {
        var selector = OptionalShipment.Parse<UnannotatedOrder>("Shipment.Carrier|ToUpper()");

        Assert.Null(Run(selector, NotShipped));
        Assert.Equal("POST", Run(selector, Shipped));
    }

    [Fact]
    public void TheHint_CoversOnlyTheMembersItNames()
    {
        Assert.Equal(typeof(DateTime), OptionalShipment.Parse<UnannotatedOrder>("Invoice.ShippedAt").Type);
        Assert.Equal(typeof(DateTime), OptionalShipment.Parse<UnannotatedOrder>("PlacedAt").Type);
    }

    [Fact]
    public void TheHint_IsKeptByTheOtherRules_AndJoinedByAnd()
    {
        var invoice = SelectorPolicy.All.MayBeNull((type, property) => property.Name == nameof(UnannotatedOrder.Invoice));
        var both = OptionalShipment.Hide<UnannotatedOrder>(o => o.Id).And(invoice);

        Assert.Equal(typeof(DateTime?), both.Parse<UnannotatedOrder>("Shipment.ShippedAt").Type);
        Assert.Equal(typeof(DateTime?), both.Parse<UnannotatedOrder>("Invoice.ShippedAt").Type);
        Assert.False(OptionalShipment.IsAll);
    }

    [Fact]
    public void TheHint_DoesntRefuseAnything()
    {
        Assert.Equal(typeof(int), OptionalShipment.Parse<UnannotatedOrder>("Id").Type);
    }
}
