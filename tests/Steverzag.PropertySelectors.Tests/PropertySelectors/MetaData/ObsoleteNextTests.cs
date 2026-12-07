#pragma warning disable CS0618 // Next is obsolete (decision 086) and still tested until it's removed before 1.0.
using Steverzag.PropertySelectors.Metadata;

namespace Steverzag.PropertySelectors.Tests.MetaData;

[Collection(WholeRegistryCollection.Name)]
public class ObsoleteNextTests
{
    public class Product
    {
        public string Name { get; set; } = "";
        public decimal Price { get; set; }
        public List<Product> Related { get; set; } = [];
    }

    private static List<string> Names(SelectorContinuations next) => [.. next.Members.Select(m => m.Name)];

    [Theory]
    [InlineData("")]
    [InlineData("Related|First()|")]
    [InlineData("Price")]
    public void Next_ForwardsToComplete(string prefix)
    {
        var filter = MemberFilter.All;

        Assert.Equal(Names(filter.Complete<Product>(prefix)), Names(filter.Next<Product>(prefix)));
        Assert.Equal(filter.Complete<Product>(prefix).Functions.Count, filter.Next<Product>(prefix).Functions.Count);
        Assert.Equal(Names(filter.Complete(typeof(Product), prefix)), Names(filter.Next(typeof(Product), prefix)));
    }
}
