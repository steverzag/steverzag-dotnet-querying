using System.Linq.Expressions;

namespace Steverzag.PropertySelectors.Tests.DateSelectors;

// Shapely Shop finding 6: DT_DIFFDAYS, DIFFHOURS, DIFFMINUTES, DIFFSECONDS, and a DateTimeOffset "now".
public class DateDifferenceSelectorTests
{
    public class Item
    {
        public DateTime Start { get; set; } = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        public DateTime End { get; set; } = new(2026, 1, 4, 12, 0, 0, DateTimeKind.Utc);
        public DateTime? MaybeEnd { get; set; }
        public DateTimeOffset StartOffset { get; set; } = new(2026, 1, 1, 5, 0, 0, TimeSpan.FromHours(5));
        public DateTimeOffset EndOffset { get; set; } = new(2026, 1, 4, 8, 30, 0, TimeSpan.FromHours(-3.5));
        public DateTimeOffset? MaybeEndOffset { get; set; }
        public DateOnly StartDay { get; set; } = new(2024, 2, 27);
        public DateOnly EndDay { get; set; } = new(2024, 3, 2);
        public DateOnly? MaybeEndDay { get; set; }
        public TimeOnly Time { get; set; } = new(8, 30);
        public Line? Line { get; set; } = new();
    }

    public class Line
    {
        public DateTime ShippedAt { get; set; } = new(2026, 1, 2, 6, 0, 0, DateTimeKind.Utc);
    }

    private static PropertySelector Parse(string text, bool generic) => generic ? (PropertySelector<Item>)text : (PropertySelector)text;

    private static Expression Build(PropertySelector selector) =>
        SelectorExpressions.CreateMemberAccess(Expression.Parameter(typeof(Item), "x"), selector);

    private static object? Evaluate(string text, bool generic, Item? item = null)
    {
        var parameter = Expression.Parameter(typeof(Item), "x");
        var body = Expression.Convert(SelectorExpressions.CreateMemberAccess(parameter, Parse(text, generic)), typeof(object));
        return Expression.Lambda<Func<Item, object?>>(body, parameter).Compile()(item ?? new Item());
    }

    public static TheoryData<string, bool, double> Values()
    {
        var data = new TheoryData<string, bool, double>();
        foreach (var generic in new[] { true, false })
        {
            // 3.5 days.
            data.Add("End|DiffDays(Start)", generic, 3.5);
            data.Add("End|DiffHours(Start)", generic, 84);
            data.Add("End|DiffMinutes(Start)", generic, 5_040);
            data.Add("End|DiffSeconds(Start)", generic, 302_400);
            data.Add("DiffDays(End, Start)", generic, 3.5);
            data.Add("Start|DiffDays(End)", generic, -3.5);
            // The same instants, written in other offsets: 2026-01-01T00:00Z and 2026-01-04T12:00Z.
            data.Add("EndOffset|DiffDays(StartOffset)", generic, 3.5);
            data.Add("EndOffset|DiffHours(StartOffset)", generic, 84);
            // Across a leap day: 4 whole days.
            data.Add("EndDay|DiffDays(StartDay)", generic, 4);
            data.Add("EndDay|DiffHours(StartDay)", generic, 96);
            data.Add("EndDay|DiffMinutes(StartDay)", generic, 5_760);
            data.Add("EndDay|DiffSeconds(StartDay)", generic, 345_600);
            // An argument through a navigation, and a group.
            data.Add("Line.ShippedAt|DiffHours(Start)", generic, 30);
            data.Add("(End|DiffDays(Start)) * 2", generic, 7);
            data.Add("End|AddDays(1)|DiffDays(Start)", generic, 4.5);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Value_IsTheTimeElapsedFromStartToEnd(string text, bool generic, double expected)
    {
        Assert.Equal(expected, (double)Evaluate(text, generic)!, 9);
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void DeclaredType_IsTheBuiltType_InTheGenericForm(string text, bool generic, double _)
    {
        var selector = Parse(text, generic);
        // Line is a nullable navigation, so a value read through it is nullable (Shapely Shop findings N4, N6).
        var expected = text.StartsWith("Line.") ? typeof(double?) : typeof(double);

        Assert.Equal(generic ? expected : null, selector.Type);
        Assert.Equal(expected, Build(selector).Type);
    }

    [Theory]
    [InlineData("MaybeEnd|DiffDays(Start)", true)]
    [InlineData("MaybeEnd|DiffDays(Start)", false)]
    [InlineData("Start|DiffDays(MaybeEnd)", true)]
    [InlineData("MaybeEndOffset|DiffMinutes(StartOffset)", true)]
    [InlineData("MaybeEndDay|DiffHours(StartDay)", false)]
    [InlineData("DiffDays(MaybeEnd, MaybeEnd)", true)]
    public void ANullableSide_GivesANullableResult_NullWhenItIsNull(string text, bool generic)
    {
        var selector = Parse(text, generic);

        Assert.Equal(generic ? typeof(double?) : null, selector.Type);
        Assert.Equal(typeof(double?), Build(selector).Type);
        Assert.Null(Evaluate(text, generic));
    }

    [Fact]
    public void ANullableSide_WithAValue_GivesTheDifference()
    {
        var item = new Item { MaybeEnd = new(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc), MaybeEndDay = new(2024, 3, 1) };

        Assert.Equal(1.0, Evaluate("MaybeEnd|DiffDays(Start)", true, item));
        Assert.Equal(72.0, Evaluate("MaybeEndDay|DiffHours(StartDay)", false, item));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PipedAndStaticForms_BuildTheSameExpression(bool generic)
    {
        var piped = Build(Parse("End|DiffMinutes(Start)", generic));
        var @static = Build(Parse("DiffMinutes(End, Start)", generic));

        Assert.Equal(@static.ToString(), piped.ToString());
        Assert.Equal("(x.End - x.Start).TotalMinutes", piped.ToString());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DateOnly_IsBuiltThroughDayNumber(bool generic)
    {
        Assert.Equal("Convert((x.EndDay.DayNumber - x.StartDay.DayNumber), Double)", Build(Parse("EndDay|DiffDays(StartDay)", generic)).ToString());
        Assert.Equal("(Convert((x.EndDay.DayNumber - x.StartDay.DayNumber), Double) * 24)", Build(Parse("EndDay|DiffHours(StartDay)", generic)).ToString());
    }

    private const string Overloads = "It takes (a DateTime, a DateTime) or (a DateTimeOffset, a DateTimeOffset) or (a DateOnly, a DateOnly).";

    [Theory]
    [InlineData("End|DiffDays(StartOffset)", true, "DiffDays has no overload for (DateTime, DateTimeOffset): 'End|DiffDays(StartOffset)'. " + Overloads, 4)]
    [InlineData("End|DiffDays(StartOffset)", false, "DiffDays has no overload for (DateTime, DateTimeOffset): 'End|DiffDays(StartOffset)'. " + Overloads, 4)]
    [InlineData("DiffHours(EndDay, Start)", true, "DiffHours has no overload for (DateOnly, DateTime): 'DiffHours(EndDay, Start)'. " + Overloads, 0)]
    [InlineData("Time|DiffDays(Time)", true, "DiffDays has no overload for (TimeOnly, TimeOnly): 'Time|DiffDays(Time)'. " + Overloads, 5)]
    [InlineData("End|DiffDays(3)", true, "DiffDays has no overload for (DateTime, int): 'End|DiffDays(3)'. " + Overloads, 4)]
    public void OtherTypes_AreRejected_WhenParsedOrBuilt(string text, bool generic, string message, int position)
    {
        var e = Assert.Throws<SelectorParseException>(() => Build(Parse(text, generic)));

        Assert.Equal($"{message} Position {position} in '{text}'.", e.Message);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void APipedDifference_NeedsTheStart(bool generic)
    {
        var e = Assert.Throws<SelectorParseException>(() => Parse("End|DiffDays()", generic));

        Assert.StartsWith("DiffDays can't be called with no arguments besides the piped value", e.Message);
    }

    [Theory]
    [InlineData("End - Start", true, "'-' needs numeric operands: 'End' is DateTime. For the time between two dates, use 'DiffDays(End, Start)' (or DT_DIFFHOURS, DT_DIFFMINUTES, DT_DIFFSECONDS).", 4)]
    [InlineData("End - Start", false, "'-' needs numeric operands: 'End' is DateTime. For the time between two dates, use 'DiffDays(End, Start)' (or DT_DIFFHOURS, DT_DIFFMINUTES, DT_DIFFSECONDS).", 4)]
    [InlineData("MaybeEnd - Start", true, "'-' needs numeric operands: 'MaybeEnd' is DateTime?. For the time between two dates, use 'DiffDays(MaybeEnd, Start)' (or DT_DIFFHOURS, DT_DIFFMINUTES, DT_DIFFSECONDS).", 9)]
    [InlineData("EndDay - StartDay", false, "'-' needs numeric operands: 'EndDay' is DateOnly. For the time between two dates, use 'DiffDays(EndDay, StartDay)' (or DT_DIFFHOURS, DT_DIFFMINUTES, DT_DIFFSECONDS).", 7)]
    [InlineData("End - 3", true, "'-' needs numeric operands: 'End' is DateTime.", 4)]
    [InlineData("End + Start", true, "'+' needs numeric operands: 'End' is DateTime.", 4)]
    [InlineData("Time - Time", true, "'-' needs numeric operands: 'Time' is TimeOnly.", 5)]
    public void SubtractingTwoDates_PointsToTheDifferenceFunctions(string text, bool generic, string message, int position)
    {
        var e = Assert.Throws<SelectorParseException>(() => Build(Parse(text, generic)));

        Assert.Equal($"{message} Position {position} in '{text}'.", e.Message);
    }

    [Theory]
    [InlineData("UtcNowOffset()", true)]
    [InlineData("UtcNowOffset()", false)]
    [InlineData("NowOffset()", true)]
    [InlineData("NowOffset()", false)]
    public void NowOffset_IsADateTimeOffset(string text, bool generic)
    {
        var selector = Parse(text, generic);
        var before = DateTimeOffset.UtcNow;

        var value = (DateTimeOffset)Evaluate(text, generic)!;

        Assert.Equal(typeof(DateTimeOffset), selector.Type);
        Assert.InRange(value, before, DateTimeOffset.UtcNow);
    }

    [Fact]
    public void UtcNowOffset_HasNoOffset()
    {
        Assert.Equal(TimeSpan.Zero, ((DateTimeOffset)Evaluate("UtcNowOffset()", true)!).Offset);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SinceNowOffset_IsTheAgeOfAnOffsetColumn(bool generic)
    {
        var item = new Item { StartOffset = DateTimeOffset.UtcNow.AddDays(-2).ToOffset(TimeSpan.FromHours(9)) };

        var days = (double)Evaluate("UtcNowOffset()|DiffDays(StartOffset)", generic, item)!;

        Assert.InRange(days, 2, 2.001);
    }

    [Theory]
    [InlineData("End|NowOffset()")]
    [InlineData("End|UtcNowOffset()")]
    public void NowOffset_TakesNoPipedValue(string text)
    {
        var e = Assert.Throws<SelectorParseException>(() => Parse(text, true));

        Assert.Contains("takes no piped value", e.Message);
    }

    [Theory]
    [InlineData(nameof(SelectorDefaults.DateDiffDays), "DiffDays")]
    [InlineData(nameof(SelectorDefaults.DateDiffHours), "DiffHours")]
    [InlineData(nameof(SelectorDefaults.DateDiffMinutes), "DiffMinutes")]
    [InlineData(nameof(SelectorDefaults.DateDiffSeconds), "DiffSeconds")]
    [InlineData(nameof(SelectorDefaults.DateDiffWeeks), "DiffWeeks")]
    [InlineData(nameof(SelectorDefaults.DateDiffMonths), "DiffMonths")]
    [InlineData(nameof(SelectorDefaults.DateDiffYears), "DiffYears")]
    [InlineData(nameof(SelectorDefaults.DateNowOffset), "NowOffset")]
    [InlineData(nameof(SelectorDefaults.DateUtcNowOffset), "UtcNowOffset")]
    public void Tokens(string field, string token)
    {
        Assert.Equal(token, typeof(SelectorDefaults).GetField(field)!.GetValue(null));
    }

    // ── Weeks, months and years (decision 066) ──────────────────────────────

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Weeks_AreDaysOverSeven(bool generic)
    {
        Assert.Equal(0.5, (double)Evaluate("End|DiffWeeks(Start)", generic)!, 9);
        Assert.Equal(4 / 7.0, (double)Evaluate("EndDay|DiffWeeks(StartDay)", generic)!, 9);
        Assert.Equal(0.5, (double)Evaluate("EndOffset|DiffWeeks(StartOffset)", generic)!, 9);
    }

    public class Dates
    {
        public DateTime From { get; set; }
        public DateTime To { get; set; }
        public DateOnly FromDay { get; set; }
        public DateOnly ToDay { get; set; }
        public DateTimeOffset FromOffset { get; set; }
        public DateTimeOffset ToOffset { get; set; }
        public DateTime? MaybeTo { get; set; }
    }

    private static int? Complete(string unit, string from, string to, bool generic = true, string end = "To", string start = "From")
    {
        var dates = new Dates
        {
            From = DateTime.Parse(from, null, System.Globalization.DateTimeStyles.RoundtripKind),
            To = DateTime.Parse(to, null, System.Globalization.DateTimeStyles.RoundtripKind),
        };
        dates.FromDay = DateOnly.FromDateTime(dates.From);
        dates.ToDay = DateOnly.FromDateTime(dates.To);
        var parameter = Expression.Parameter(typeof(Dates), "d");
        var text = $"{end}|{unit}({start})";
        PropertySelector selector = generic ? (PropertySelector<Dates>)text : (PropertySelector)text;
        var body = Expression.Convert(SelectorExpressions.CreateMemberAccess(parameter, selector), typeof(int?));
        return Expression.Lambda<Func<Dates, int?>>(body, parameter).Compile()(dates);
    }

    [Theory]
    [InlineData("2025-01-15T10:00", "2025-03-15T10:00", 2)]
    [InlineData("2025-01-15T10:00", "2025-03-15T09:59", 1)]   // an hour short of the start's time of day
    [InlineData("2025-01-15T10:00", "2025-03-14T23:00", 1)]
    [InlineData("2025-01-31T00:00", "2025-02-28T00:00", 0)]   // Feb 28 hasn't reached day 31
    [InlineData("2025-01-31T00:00", "2025-03-01T00:00", 1)]
    [InlineData("2025-01-01T00:00", "2025-01-31T23:59", 0)]
    [InlineData("1900-01-01T00:00", "2099-12-31T23:59", 2399)]
    [InlineData("2025-03-15T10:00", "2025-01-15T10:00", -2)]  // negative: counted toward zero
    [InlineData("2025-03-15T10:00", "2025-01-15T10:01", -1)]
    [InlineData("2025-03-15T10:00", "2025-03-15T10:00", 0)]
    public void Months_AreComplete(string from, string to, int expected)
    {
        Assert.Equal(expected, Complete(SelectorDefaults.DateDiffMonths, from, to));
        Assert.Equal(expected, Complete(SelectorDefaults.DateDiffMonths, from, to, generic: false));
    }

    [Theory]
    [InlineData("2000-06-10", "2026-06-09", 25)]   // the day before the birthday
    [InlineData("2000-06-10", "2026-06-10", 26)]
    [InlineData("2024-02-29", "2025-02-28", 0)]    // a Feb 29 start counts its year on Mar 1, as PostgreSQL's age() does
    [InlineData("2024-02-29", "2025-03-01", 1)]
    [InlineData("2024-02-29", "2028-02-29", 4)]
    [InlineData("2026-06-10", "2000-06-11", -25)]
    public void Years_AreCompleteMonthsOverTwelve(string from, string to, int expected)
    {
        Assert.Equal(expected, Complete(SelectorDefaults.DateDiffYears, from, to));
        Assert.Equal(expected, Complete(SelectorDefaults.DateDiffYears, from, to, end: "ToDay", start: "FromDay"));
    }

    [Theory]
    [InlineData("2025-01-15T10:00", "2025-03-15T09:00", 1, 2)]
    [InlineData("2025-01-31T00:00", "2025-02-28T00:00", 0, 0)]
    public void DateOnly_IgnoresTheTimeOfDay(string from, string to, int dateTimeMonths, int dateOnlyMonths)
    {
        Assert.Equal(dateTimeMonths, Complete(SelectorDefaults.DateDiffMonths, from, to));
        Assert.Equal(dateOnlyMonths, Complete(SelectorDefaults.DateDiffMonths, from, to, end: "ToDay", start: "FromDay"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Offsets_AreComparedInUtc(bool generic)
    {
        // Jan 31 23:00 at -05:00 is Feb 1 04:00 UTC; Mar 1 00:30 at +02:00 is Feb 28 22:30 UTC. In UTC that's not yet a month.
        var dates = new Dates
        {
            FromOffset = new(2025, 1, 31, 23, 0, 0, TimeSpan.FromHours(-5)),
            ToOffset = new(2025, 3, 1, 0, 30, 0, TimeSpan.FromHours(2)),
        };
        var parameter = Expression.Parameter(typeof(Dates), "d");
        const string text = "ToOffset|DiffMonths(FromOffset)";
        PropertySelector selector = generic ? (PropertySelector<Dates>)text : (PropertySelector)text;
        var body = SelectorExpressions.CreateMemberAccess(parameter, selector);

        Assert.Equal(0, Expression.Lambda<Func<Dates, int>>(body, parameter).Compile()(dates));
    }

    [Theory]
    [InlineData("End|DiffMonths(Start)", typeof(int))]
    [InlineData("DiffYears(EndDay, StartDay)", typeof(int))]
    [InlineData("EndOffset|DiffYears(StartOffset)", typeof(int))]
    [InlineData("MaybeEnd|DiffMonths(Start)", typeof(int?))]
    [InlineData("Start|DiffYears(MaybeEnd)", typeof(int?))]
    [InlineData("End|DiffWeeks(Start)", typeof(double))]
    [InlineData("MaybeEndDay|DiffWeeks(StartDay)", typeof(double?))]
    public void CalendarDifferences_AreIntegers_DeclaredAsBuilt(string text, Type expected)
    {
        var selector = Parse(text, generic: true);

        Assert.Equal(expected, selector.Type);
        Assert.Equal(expected, Build(selector).Type);
        Assert.Equal(expected, Build(Parse(text, generic: false)).Type);
    }

    [Fact]
    public void ANullableSide_GivesNullMonths()
    {
        Assert.Null(Evaluate("MaybeEnd|DiffMonths(Start)", true));
        Assert.Equal(2, Evaluate("MaybeEnd|DiffMonths(Start)", true, new Item { MaybeEnd = new(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc) }));
    }

    [Theory]
    [InlineData("Time|DiffMonths(Time)", "DiffMonths has no overload for (TimeOnly, TimeOnly)")]
    [InlineData("End|DiffYears(StartDay)", "DiffYears has no overload for (DateTime, DateOnly)")]
    public void CalendarDifferences_RejectOtherTypes(string text, string message)
    {
        Assert.StartsWith(message, Assert.Throws<SelectorParseException>(() => Parse(text, generic: true)).Message);
    }
}
