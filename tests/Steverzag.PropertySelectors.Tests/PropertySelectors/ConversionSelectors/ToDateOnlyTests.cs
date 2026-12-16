using System.Linq.Expressions;
using Steverzag.PropertySelectors.Metadata;
using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors.Tests.ConversionSelectors;

/// <summary><c>ToDateOnly()</c>: a <see cref="DateTime"/>'s date. The only date conversion offered, as the one every provider translates.</summary>
public class ToDateOnlyTests
{
    public class Visit
    {
        public DateTime At { get; set; } = new(2026, 3, 15, 18, 45, 30, 250);
        public DateTime? LeftAt { get; set; }
        public DateTimeOffset AtOffset { get; set; }
        public DateOnly Day { get; set; } = new(2026, 3, 15);
        public TimeOnly Time { get; set; }
        public string Text { get; set; } = "2026-03-15";
        public List<Visit> Earlier { get; set; } = [];
    }

    private static PropertySelector Parse(string text, bool generic)
        => generic ? (PropertySelector<Visit>)text : (PropertySelector)text;

    private static object? Evaluate(string text, bool generic, Type type, Visit? visit = null)
    {
        var selector = Parse(text, generic);
        var parameter = Expression.Parameter(typeof(Visit), "v");
        var body = SelectorExpressions.CreateMemberAccess(parameter, selector);

        Assert.Equal(type, body.Type);
        if (generic)
            Assert.Equal(type, selector.Type);
        return Expression.Lambda(body, parameter).Compile().DynamicInvoke(visit ?? new Visit());
    }

    public static TheoryData<string, object?, Type, bool> Values()
    {
        var data = new TheoryData<string, object?, Type, bool>();
        foreach (var generic in new[] { true, false })
        {
            data.Add("At|ToDateOnly()", new DateOnly(2026, 3, 15), typeof(DateOnly), generic);
            data.Add("At|AddHours(6)|ToDateOnly()", new DateOnly(2026, 3, 16), typeof(DateOnly), generic);
            data.Add("At|ToDateOnly()|Year", 2026, typeof(int), generic);
            data.Add("At|ToDateOnly()|AddDays(1)", new DateOnly(2026, 3, 16), typeof(DateOnly), generic);
            data.Add("LeftAt|ToDateOnly()", null, typeof(DateOnly?), generic);
            data.Add("LeftAt|Coalesce(At)|ToDateOnly()", new DateOnly(2026, 3, 15), typeof(DateOnly), generic);
            data.Add("DateTime(\"2026-12-31T23:59:00\")|ToDateOnly()", new DateOnly(2026, 12, 31), typeof(DateOnly), generic);
            data.Add("Now()|ToDateOnly()", DateOnly.FromDateTime(DateTime.Now), typeof(DateOnly), generic);
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void ToDateOnly_GivesTheDate_InBothForms(string text, object? expected, Type type, bool generic)
    {
        Assert.Equal(expected, Evaluate(text, generic, type));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ANullableValue_ConvertsWhenSet(bool generic)
    {
        var visit = new Visit { LeftAt = new DateTime(2026, 4, 1, 7, 5, 0) };

        Assert.Equal(new DateOnly(2026, 4, 1), Evaluate("LeftAt|ToDateOnly()", generic, typeof(DateOnly?), visit));
    }

    [Theory]
    [InlineData("At|ToDateOnly() == Day", true)]
    [InlineData("At|ToDateOnly() > DateOnly(\"2026-03-14\")", true)]
    [InlineData("LeftAt|ToDateOnly() == null", true)]
    public void ToDateOnly_ComparesWithADateOnly(string text, bool expected)
    {
        Assert.Equal(expected, Evaluate(text, generic: true, typeof(bool)));
        Assert.Equal(expected, Evaluate(text, generic: false, typeof(bool)));
    }

    [Fact]
    public void ToDateOnly_WorksOnEachElement()
    {
        var visit = new Visit { Earlier = [new() { At = new DateTime(2026, 1, 5, 9, 0, 0) }, new() { At = new DateTime(2026, 2, 7, 23, 0, 0) }] };

        Assert.Equal(new DateOnly(2026, 2, 7), Evaluate("Earlier|Max(At|ToDateOnly())", generic: true, typeof(DateOnly?), visit));
    }

    [Theory]
    [InlineData("AtOffset|ToDateOnly()")]
    [InlineData("Day|ToDateOnly()")]
    [InlineData("Time|ToDateOnly()")]
    [InlineData("Text|ToDateOnly()")]
    public void AnUnsupportedSource_IsAParseError(string text)
    {
        var exception = Assert.Throws<SelectorParseException>(() => Parse(text, generic: true));

        Assert.Contains("a DateTime", exception.Detail);
        Assert.ThrowsAny<Exception>(() => Evaluate(text, generic: false, typeof(object)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ADateTimeOffset_IsToldToTakeItsDate(bool generic)
    {
        var ex = Assert.ThrowsAny<Exception>(() => Evaluate("AtOffset|ToDateOnly()", generic, typeof(DateOnly)));
        Assert.Contains("For the date at the value's own offset, write '.Date|ToDateOnly()'.", ex.Message);
        Assert.DoesNotContain(".Date|", Assert.ThrowsAny<Exception>(() => Evaluate("Day|ToDateOnly()", generic, typeof(DateOnly))).Message);

        Assert.IsType<DateOnly>(Evaluate("AtOffset.Date|ToDateOnly()", generic, typeof(DateOnly)));
    }

    [Theory]
    [InlineData("ToDateOnly(At)")]
    [InlineData("ToDateOnly()")]
    public void ToDateOnly_TakesOnlyAPipedValue(string text)
    {
        Assert.ThrowsAny<ArgumentException>(() => Parse(text, generic: true));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ToString_ReparsesToTheSameSelector(bool generic)
    {
        var selector = Parse("LeftAt|Coalesce(At)|ToDateOnly()", generic);

        Assert.Equal("LeftAt|Coalesce(At)|ToDateOnly()", selector.ToString());
        Assert.Equal(selector.ToString(), Parse(selector.ToString(), generic).ToString());
    }

    [Fact]
    public void ToDateOnly_IsInTheCatalog_AfterADateTimeOnly()
    {
        Assert.Equal(FunctionCategory.Conversion, FunctionCatalog.Find("ToDateOnly")!.Category);
        Assert.Contains("ToDateOnly", FunctionCatalog.After(typeof(DateTime)).Select(f => f.Function.Name));
        Assert.DoesNotContain("ToDateOnly", FunctionCatalog.After(typeof(DateTimeOffset)).Select(f => f.Function.Name));
        Assert.DoesNotContain("ToDateOnly", FunctionCatalog.After(typeof(DateOnly)).Select(f => f.Function.Name));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ToTimeOnly_IsNotOffered(bool generic)
    {
        // Pinned until functions get a per-provider guard: SQLite doesn't translate TimeOnly.FromDateTime (roadmap).
        var exception = Assert.Throws<SelectorParseException>(() => Parse("At|ToTimeOnly()", generic));

        Assert.StartsWith("Unknown function 'ToTimeOnly'.", exception.Detail);
        Assert.Null(FunctionCatalog.Find("ToTimeOnly"));
    }
}
