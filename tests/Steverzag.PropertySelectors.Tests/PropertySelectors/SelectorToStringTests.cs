using Steverzag.PropertySelectors;
using Steverzag.PropertySelectors.Extensions;
using System.Linq.Expressions;

namespace Steverzag.PropertySelectors.Tests;

public class SelectorToStringTests
{
    private class Inner
    {
        public int Value { get; set; }
    }

    private class TestItem
    {
        public int Quantity { get; set; }
        public long LongValue { get; set; }
        public int? First { get; set; }
        public int? Second { get; set; }
        public int? Third { get; set; }
        public string? Nickname { get; set; }
        public string Name { get; set; } = string.Empty;
        public Inner Inner { get; set; } = new();
        public List<int> Numbers { get; set; } = [];
        public DateTime Created { get; set; }
    }

    private static readonly TestItem Sample = new()
    {
        Created = new DateTime(2024, 3, 15),
        Quantity = 7,
        LongValue = 3,
        First = null,
        Second = 5,
        Third = 9,
        Nickname = null,
        Name = "hello",
        Inner = new Inner { Value = 4 },
        Numbers = [2, 8, 6],
    };

    private static object? Evaluate(PropertySelector selector, TestItem item)
    {
        var parameter = Expression.Parameter(typeof(TestItem), "x");
        var body = Expression.Convert(SelectorExpressions.CreateMemberAccess(parameter, selector), typeof(object));
        return Expression.Lambda<Func<TestItem, object?>>(body, parameter).Compile()(item);
    }

    public static TheoryData<bool> BothForms() => new() { true, false };

    private static PropertySelector Parse(string selector, bool generic)
        => generic ? (PropertySelector<TestItem>)selector : (PropertySelector)selector;

    public static TheoryData<string, bool> Canonical()
    {
        string[] selectors =
        [
            "Name",
            "Inner.Value",
            "Numbers|Max()",
            "Numbers|Max()|Coalesce(0)",
            "First|Coalesce(Second, Third)",
            "First|Coalesce(Numbers|Max())",
            "Nickname|Coalesce(\"n/a\")",
            "Name|Replace(\"l\", \"-\")",
            "Name|Contains(\"a|b\")",
            "Concat(\"(\", Name, \")\")",
            "Quantity + LongValue",
            "Quantity * LongValue + Quantity",
            "(Quantity + LongValue) * Quantity",
            "Quantity - LongValue - Quantity",
            "Quantity - (LongValue - Quantity)",
            "Quantity / (LongValue * Quantity)",
            "-Quantity",
            "-(Quantity + LongValue)",
            "Quantity * -LongValue",
            "Numbers|Max() + Quantity",
            "First|Coalesce(Second) + 1",
            "Quantity * -2",
            "Quantity * 1.5m",
            "Quantity * 1.5",
            "-2.5 * Quantity - 1",
            "Pow(Quantity + LongValue, Quantity)",
            "Greatest(Quantity, 1)",
            "Quantity|Round()",
            "Quantity|Greatest(LongValue)",
            "Inner.Value|Pow(2)",
            "Name|Concat(\"-\", Nickname)",
            "Name|Trim()|Concat(\"!\")",
            "Numbers|Sum()|Sqrt()",
            "Created|AddDays(-1)",
            "Created|AddDays(Quantity)|AddHours(2)",
            "Quantity|Greatest(1) * 2",
            "(Quantity|Greatest(1) + 2) * 3",
            "Quantity|Greatest(First|Coalesce(0))",
            "First|Coalesce(Quantity|Greatest(1))",
        ];

        var data = new TheoryData<string, bool>();
        foreach (var selector in selectors)
        {
            data.Add(selector, true);
            data.Add(selector, false);
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(Canonical))]
    public void CanonicalText_IsReturnedUnchanged(string selector, bool generic)
    {
        Assert.Equal(selector, Parse(selector, generic).ToString());
    }

    [Theory]
    [InlineData("Name|Replace(\"l\",\"-\")", "Name|Replace(\"l\", \"-\")")]
    [InlineData("(Quantity * LongValue) + Quantity", "Quantity * LongValue + Quantity")]
    [InlineData("\"n/a\"", "\"n/a\"")]
    [InlineData("TRUE", "true")]
    [InlineData("2.50", "2.5")]
    [InlineData("5l", "5L")]
    [InlineData("1e3", "1000.0")]
    [InlineData("Quantity * -(2)", "Quantity * -2")]
    [InlineData("Name|Concat(\"-\",Nickname)", "Name|Concat(\"-\", Nickname)")]
    [InlineData("Quantity|Round()", "Quantity|Round()")]
    [InlineData("(Quantity|Greatest(1)) * 2", "Quantity|Greatest(1) * 2")]
    public void EquivalentText_IsNormalized(string selector, string expected)
    {
        Assert.Equal(expected, ((PropertySelector<TestItem>)selector).ToString());
        Assert.Equal(expected, ((PropertySelector)selector).ToString());
    }

    [Theory]
    [InlineData("Numbers|Sum()")]
    [InlineData("Numbers|Max()|Coalesce(0) * 2")]
    [InlineData("First|Coalesce(Second, Third, 0)")]
    [InlineData("Nickname|Coalesce(\"a, (b)|c\")")]
    [InlineData("Pow(2, 3) * 2")]
    [InlineData("Quantity * -2")]
    [InlineData("-(Quantity - 10) / 2")]
    [InlineData("10 - (Quantity - LongValue)")]
    [InlineData("Quantity - -LongValue")]
    [InlineData("-(-Quantity)")]
    [InlineData("Name|IndexOf(\"l\") + Inner.Value")]
    [InlineData("-1.5 * Quantity + 2.5")]
    [InlineData("-(Quantity - 1.5) / 2.0")]
    [InlineData("LongValue * 3L - 1")]
    [InlineData("Nickname|Coalesce(\"say \"\"hi\"\", (a|b)\")")]
    [InlineData("Quantity|Greatest(LongValue) * 2")]
    [InlineData("Numbers|Sum()|Sqrt()")]
    [InlineData("Name|Trim()|Concat(\"!\")")]
    [InlineData("Quantity|Greatest(First|Coalesce(0))")]
    [InlineData("Created|AddDays(-1)")]
    public void ReparsingTheText_GivesTheSameValue(string selector)
    {
        foreach (var generic in new[] { true, false })
        {
            var original = Parse(selector, generic);
            var text = original.ToString();

            foreach (var reparseGeneric in new[] { true, false })
            {
                var reparsed = Parse(text, reparseGeneric);

                Assert.Equal(Evaluate(original, Sample), Evaluate(reparsed, Sample));
                Assert.Equal(text, reparsed.ToString());
            }
        }
    }

    [Theory]
    [InlineData("Inner.Value")]
    [InlineData("Numbers|Max()|Coalesce(0)")]
    [InlineData("First|Coalesce(Second, Third)")]
    [InlineData("(Quantity + LongValue) * Quantity")]
    [InlineData("Quantity|Greatest(LongValue)")]
    [InlineData("Numbers|Sum()|Sqrt()")]
    [InlineData("Created|AddDays(Quantity)")]
    public void ToGeneric_KeepsTheWholeSelector(string selector)
    {
        var generic = ((PropertySelector)selector).ToGeneric<TestItem>();

        Assert.Equal(selector, generic.ToString());
        Assert.Equal(Evaluate((PropertySelector)selector, Sample), Evaluate(generic, Sample));
    }
}
