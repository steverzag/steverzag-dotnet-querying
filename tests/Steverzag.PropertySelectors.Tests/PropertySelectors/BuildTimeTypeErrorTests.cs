using System.Linq.Expressions;

namespace Steverzag.PropertySelectors.Tests;

public class BuildTimeTypeErrorTests
{
    public class Line
    {
        public int Id { get; set; }
    }

    public class Item
    {
        public int Age { get; set; } = 30;
        public string Name { get; set; } = "Ann";
        public DateTime Created { get; set; }
        public List<Line> Lines { get; set; } = [new()];
        public List<string> Tags { get; set; } = ["a"];
    }

    private static void Build(PropertySelector selector)
        => SelectorExpressions.CreateMemberAccess(Expression.Parameter(typeof(Item), "x"), selector);

    public static TheoryData<string> Mismatches =>
    [
        "true|Trim()",
        "Age|Trim()",
        "Created|ToUpper()",
        "Count()",
        "Age|Sum()",
        "Tags|Sum()",
        "Tags|Average()",
        "Age|First()",
        "Name|Sqrt()",
        "Lines|Round()",
        "Greatest(Name, 1)",
        "Age|Pow(Name)",
        "Name|AddDays(1)",
        "Created|AddDays(Name)",
        "Name|Concat(Age)",
        "Age|Coalesce(Name)",
        "Lines|OrderBy(Id)|Trim()",
    ];

    [Theory]
    [MemberData(nameof(Mismatches))]
    public void ATypeMismatch_IsASelectorParseException_WithTheSameDetailInBothForms(string text)
    {
        var generic = Assert.Throws<SelectorParseException>(() => (PropertySelector<Item>)text);

        PropertySelector nonGeneric = text;
        var whenBuilt = Assert.Throws<SelectorParseException>(() => Build(nonGeneric));

        Assert.Equal(generic.Detail, whenBuilt.Detail);
    }

    [Theory]
    [InlineData("true|Trim()", "Trim()", 0, "Trim()")]
    [InlineData("Name|Sqrt()", "Name|Sqrt()", 5, "Sqrt()")]
    [InlineData("Greatest(Name, 1)", "Greatest(Name, 1)", 0, "Greatest(Name, 1)")]
    [InlineData("Created|AddDays(Name)", "Created|AddDays(Name)", 8, "AddDays(Name)")]
    public void WhenBuilt_TheErrorPointsAtTheFunction_InItsOwnText(string text, string selector, int position, string token)
    {
        PropertySelector nonGeneric = text;
        var exception = Assert.Throws<SelectorParseException>(() => Build(nonGeneric));

        Assert.Equal(selector, exception.Selector);
        Assert.Equal(position, exception.Position);
        Assert.Equal(token, exception.Token);
    }

    [Theory]
    [InlineData("Lines|Count()")]
    [InlineData("Name|Length")]
    [InlineData("Age|Sqrt()")]
    [InlineData("Created|AddDays(Age)")]
    [InlineData("DateOnly(\"2024-01-31\")")]
    [InlineData("Now()|Year")]
    public void AWellTypedNonGenericSelector_StillBuilds(string text)
    {
        PropertySelector nonGeneric = text;

        Build(nonGeneric);
    }
}
