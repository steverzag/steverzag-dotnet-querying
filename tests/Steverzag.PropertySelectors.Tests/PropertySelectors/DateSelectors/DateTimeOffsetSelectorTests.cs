using Steverzag.PropertySelectors;
using System.Linq.Expressions;

namespace Steverzag.PropertySelectors.Tests.DateSelectors;

public class DateTimeOffsetSelectorTests
{
    public class Booking
    {
        public DateTimeOffset StartsAt { get; set; }
        public DateTimeOffset? EndsAt { get; set; }
        public List<Booking> Children { get; set; } = [];
    }

    private static readonly TimeSpan Plus2 = TimeSpan.FromHours(2);
    private static readonly DateTimeOffset Start = new(2024, 3, 15, 10, 30, 45, 500, Plus2);

    private static PropertySelector Parse(string text, bool generic)
        => generic ? (PropertySelector<Booking>)text : (PropertySelector)text;

    private static object? Evaluate(PropertySelector selector, Booking? booking, out Type built)
    {
        var parameter = Expression.Parameter(typeof(Booking), "x");
        var body = SelectorExpressions.CreateMemberAccess(parameter, selector);
        built = body.Type;
        return Expression.Lambda<Func<Booking, object?>>(Expression.Convert(body, typeof(object)), parameter)
            .Compile()(booking ?? new Booking { StartsAt = Start });
    }

    private static object? Evaluate(string text, bool generic, Booking? booking, Type expectedType)
    {
        var selector = Parse(text, generic);
        var value = Evaluate(selector, booking, out var built);

        Assert.Equal(expectedType, built);
        if (generic)
            Assert.Equal(expectedType, selector.Type);
        return value;
    }

    // ── The literal ─────────────────────────────────────────────────────────

    [Theory]
    [InlineData("DateTimeOffset(\"2024-03-15T10:30:45.5+02:00\")", 120, true)]
    [InlineData("DateTimeOffset(\"2024-03-15T10:30:45.5+02:00\")", 120, false)]
    [InlineData("DateTimeOffset(\"2024-03-15T08:30:45.5Z\")", 0, true)]
    [InlineData("DateTimeOffset(\"2024-03-15T08:30:45.5Z\")", 0, false)]
    [InlineData("DateTimeOffset(\"2024-03-15T03:30:45.5-05:00\")", -300, true)]
    public void TheLiteral_IsAConstant_ThatKeepsItsOffset(string text, int offsetMinutes, bool generic)
    {
        var value = (DateTimeOffset)Evaluate(text, generic, null, typeof(DateTimeOffset))!;

        Assert.Equal(Start, value);
        Assert.Equal(TimeSpan.FromMinutes(offsetMinutes), value.Offset);
        Assert.IsAssignableFrom<ConstantExpression>(Parse(text, generic).PropertyAccess(null!));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheLiteral_WithoutAnOffset_IsRejectedWhenParsed(bool generic)
    {
        var exception = Assert.Throws<SelectorParseException>(() => Parse("DateTimeOffset(\"2024-03-15T10:30:00\")", generic));

        Assert.Equal(
            "Invalid DateTimeOffset literal \"2024-03-15T10:30:00\": It needs Z or an offset: 2026-11-27T14:30:00Z, 2026-11-27T14:30:00+02:00.",
            exception.Detail);
    }

    [Theory]
    [InlineData("DateTimeOffset(\"2024-13-01T00:00:00Z\")")]
    [InlineData("DateTimeOffset(\"not a date\")")]
    [InlineData("DateTimeOffset(StartsAt)")]
    [InlineData("DateTimeOffset()")]
    [InlineData("StartsAt|DateTimeOffset(\"2024-03-15T10:30:00Z\")")]
    public void AnInvalidLiteral_IsRejectedWhenParsed_InBothForms(string text)
    {
        Assert.ThrowsAny<ArgumentException>(() => Parse(text, generic: true));
        Assert.ThrowsAny<ArgumentException>(() => Parse(text, generic: false));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(120)]
    [InlineData(-570)]
    public void SelectorLiteral_Format_ReadsBackToTheSameValueAndOffset(int offsetMinutes)
    {
        var value = new DateTimeOffset(2024, 3, 15, 10, 30, 45, TimeSpan.FromMinutes(offsetMinutes)).AddTicks(1234567);
        var text = SelectorLiteral.Format(value);

        foreach (var generic in new[] { true, false })
        {
            var read = (DateTimeOffset)Evaluate(text, generic, null, typeof(DateTimeOffset))!;
            Assert.Equal(value, read);
            Assert.Equal(value.Offset, read.Offset);
        }

        Assert.Equal(text, SelectorLiteral.Format((object)value));
    }

    [Fact]
    public void SelectorLiteral_Format_WritesTheRoundTripForm()
    {
        Assert.Equal("DateTimeOffset(\"2024-03-15T10:30:45.5000000+02:00\")", SelectorLiteral.Format(Start));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ToString_ReparsesToTheSameValue(bool generic)
    {
        var selector = Parse("EndsAt|Coalesce(DateTimeOffset(\"2024-03-15T10:30:45.5+02:00\"))", generic);

        var reparsed = Parse(selector.ToString(), generic);

        Assert.Equal("EndsAt|Coalesce(DateTimeOffset(\"2024-03-15T10:30:45.5+02:00\"))", selector.ToString());
        Assert.Equal(Start, Evaluate(reparsed, new Booking(), out _));
    }

    // ── Parts through member access ─────────────────────────────────────────

    public static TheoryData<string, Type, object, bool> Parts()
    {
        var data = new TheoryData<string, Type, object, bool>();
        foreach (var generic in new[] { true, false })
        {
            data.Add("StartsAt.Year", typeof(int), 2024, generic);
            data.Add("StartsAt.Month", typeof(int), 3, generic);
            data.Add("StartsAt.Day", typeof(int), 15, generic);
            data.Add("StartsAt.Hour", typeof(int), 10, generic);
            data.Add("StartsAt.Minute", typeof(int), 30, generic);
            data.Add("StartsAt.DayOfYear", typeof(int), 75, generic);
            data.Add("StartsAt.Offset", typeof(TimeSpan), Plus2, generic);
            data.Add("StartsAt.UtcDateTime", typeof(DateTime), new DateTime(2024, 3, 15, 8, 30, 45, 500, DateTimeKind.Utc), generic);
            data.Add("StartsAt.Date", typeof(DateTime), new DateTime(2024, 3, 15), generic);
            data.Add("StartsAt|Year", typeof(int), 2024, generic);
            data.Add("StartsAt|AddHours(15)|Day", typeof(int), 16, generic);
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(Parts))]
    public void APart_IsAPropertyPath_InBothForms(string text, Type type, object expected, bool generic)
    {
        Assert.Equal(expected, Evaluate(text, generic, null, type));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void APart_OfANullableValue_IsLifted(bool generic)
    {
        Assert.Equal(2024, Evaluate("EndsAt.Year", generic, new Booking { EndsAt = Start }, typeof(int?)));
        Assert.Null(Evaluate("EndsAt.Year", generic, new Booking(), typeof(int?)));
    }

    // ── Add functions ───────────────────────────────────────────────────────

    public static TheoryData<string, DateTimeOffset, bool> Adds()
    {
        var data = new TheoryData<string, DateTimeOffset, bool>();
        foreach (var generic in new[] { true, false })
        {
            data.Add("StartsAt|AddYears(1)", Start.AddYears(1), generic);
            data.Add("StartsAt|AddMonths(-2)", Start.AddMonths(-2), generic);
            data.Add("StartsAt|AddDays(1.5)", Start.AddDays(1.5), generic);
            data.Add("AddDays(StartsAt, 3)", Start.AddDays(3), generic);
            data.Add("StartsAt|AddHours(20)", Start.AddHours(20), generic);
            data.Add("StartsAt|AddMinutes(90)", Start.AddMinutes(90), generic);
            data.Add("StartsAt|AddSeconds(30)", Start.AddSeconds(30), generic);
            data.Add("StartsAt|AddMilliseconds(250)", Start.AddMilliseconds(250), generic);
            data.Add("DateTimeOffset(\"2024-03-15T10:30:45.5+02:00\")|AddDays(1)", Start.AddDays(1), generic);
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(Adds))]
    public void AnAdd_GivesADateTimeOffset_AndKeepsTheOffset(string text, DateTimeOffset expected, bool generic)
    {
        var value = (DateTimeOffset)Evaluate(text, generic, null, typeof(DateTimeOffset))!;

        Assert.Equal(expected, value);
        Assert.Equal(Plus2, value.Offset);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnAdd_OnANullableValue_PropagatesNull(bool generic)
    {
        Assert.Equal(Start.AddDays(1), Evaluate("EndsAt|AddDays(1)", generic, new Booking { EndsAt = Start }, typeof(DateTimeOffset?)));
        Assert.Null(Evaluate("EndsAt|AddDays(1)", generic, new Booking(), typeof(DateTimeOffset?)));
    }

    // ── Aggregates, Coalesce, conditions ────────────────────────────────────

    private static Booking WithChildren() => new()
    {
        StartsAt = Start,
        Children =
        [
            new() { StartsAt = Start.AddDays(2), EndsAt = Start.AddDays(3) },
            new() { StartsAt = Start.AddDays(-1) },
            new() { StartsAt = Start.AddDays(1), EndsAt = Start.AddDays(5) },
        ],
    };

    [Theory]
    [InlineData("Children.StartsAt|Min()", -1, typeof(DateTimeOffset?), true)]
    [InlineData("Children.StartsAt|Min()", -1, typeof(DateTimeOffset?), false)]
    [InlineData("Children.StartsAt|Max()", 2, typeof(DateTimeOffset?), true)]
    [InlineData("Children.StartsAt|Max()", 2, typeof(DateTimeOffset?), false)]
    [InlineData("Children|Max(EndsAt)", 5, typeof(DateTimeOffset?), true)]
    [InlineData("Children|Max(EndsAt)", 5, typeof(DateTimeOffset?), false)]
    public void MinAndMax_GiveTheEarliestAndLatest_AsANullable(string text, int days, Type type, bool generic)
    {
        Assert.Equal(Start.AddDays(days), Evaluate(text, generic, WithChildren(), type));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Coalesce_FallsBackToAnotherValueOrALiteral(bool generic)
    {
        Assert.Equal(Start, Evaluate("EndsAt|Coalesce(StartsAt)", generic, new Booking { StartsAt = Start }, typeof(DateTimeOffset)));
        Assert.Equal(Start, Evaluate("EndsAt|Coalesce(DateTimeOffset(\"2024-03-15T08:30:45.5Z\"))", generic, new Booking(), typeof(DateTimeOffset)));
    }

    [Theory]
    [InlineData("StartsAt > DateTimeOffset(\"2024-03-15T08:00:00Z\")", true)]
    [InlineData("StartsAt < DateTimeOffset(\"2024-03-15T08:00:00Z\")", false)]
    [InlineData("StartsAt == DateTimeOffset(\"2024-03-15T03:30:45.5-05:00\")", true)]
    [InlineData("StartsAt != DateTimeOffset(\"2024-03-15T08:30:45.5Z\")", false)]
    [InlineData("EndsAt == null", true)]
    [InlineData("EndsAt > StartsAt", false)]
    [InlineData("StartsAt|AddDays(1) >= DateTimeOffset(\"2024-03-16T08:30:45.5Z\")", true)]
    public void AComparison_ComparesInstants_InBothForms(string text, bool expected)
    {
        Assert.Equal(expected, Evaluate(text, generic: true, null, typeof(bool)));
        Assert.Equal(expected, Evaluate(text, generic: false, null, typeof(bool)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void If_CanGiveADateTimeOffset(bool generic)
    {
        var text = "If(EndsAt == null, StartsAt, DateTimeOffset(\"2025-01-01T00:00:00Z\"))";

        Assert.Equal(Start, Evaluate(text, generic, null, typeof(DateTimeOffset)));
    }
}
