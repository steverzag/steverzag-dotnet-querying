using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors.DateSelectors;

internal static class DateDiffDays
{
	internal static readonly IReadOnlyList<FunctionSignature> Table = Implementations.DateDifferenceTable(nameof(TimeSpan.TotalDays), 1);

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.DateDiffDays, Table,
		new() { Piped = PipedForm.FirstArgument, Category = FunctionCategory.Date, HandlesNull = true });
}

internal static class DateDiffHours
{
	internal static readonly IReadOnlyList<FunctionSignature> Table = Implementations.DateDifferenceTable(nameof(TimeSpan.TotalHours), 24);

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.DateDiffHours, Table,
		new() { Piped = PipedForm.FirstArgument, Category = FunctionCategory.Date, HandlesNull = true });
}

internal static class DateDiffMinutes
{
	internal static readonly IReadOnlyList<FunctionSignature> Table = Implementations.DateDifferenceTable(nameof(TimeSpan.TotalMinutes), 24 * 60);

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.DateDiffMinutes, Table,
		new() { Piped = PipedForm.FirstArgument, Category = FunctionCategory.Date, HandlesNull = true });
}

internal static class DateDiffSeconds
{
	internal static readonly IReadOnlyList<FunctionSignature> Table = Implementations.DateDifferenceTable(nameof(TimeSpan.TotalSeconds), 24 * 60 * 60);

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.DateDiffSeconds, Table,
		new() { Piped = PipedForm.FirstArgument, Category = FunctionCategory.Date, HandlesNull = true });
}

internal static class DateDiffWeeks
{
	internal static readonly IReadOnlyList<FunctionSignature> Table = Implementations.DateDifferenceTable(nameof(TimeSpan.TotalDays), 1, divisor: 7);

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.DateDiffWeeks, Table,
		new() { Piped = PipedForm.FirstArgument, Category = FunctionCategory.Date, HandlesNull = true });
}

internal static class DateDiffMonths
{
	internal static readonly IReadOnlyList<FunctionSignature> Table = Implementations.CalendarDifferenceTable(1);

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.DateDiffMonths, Table,
		new() { Piped = PipedForm.FirstArgument, Category = FunctionCategory.Date, HandlesNull = true });
}

internal static class DateDiffYears
{
	internal static readonly IReadOnlyList<FunctionSignature> Table = Implementations.CalendarDifferenceTable(12);

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.DateDiffYears, Table,
		new() { Piped = PipedForm.FirstArgument, Category = FunctionCategory.Date, HandlesNull = true });
}

internal static class DateNowOffset
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([], ResultTypes.Fixed(typeof(DateTimeOffset)), _ => target => target.CreateDateTimeOffsetStaticAccess(nameof(DateTimeOffset.Now))),
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.DateNowOffset, Table,
		new() { Piped = PipedForm.Rejected, Category = FunctionCategory.Date });
}

internal static class DateUtcNowOffset
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([], ResultTypes.Fixed(typeof(DateTimeOffset)), _ => target => target.CreateDateTimeOffsetStaticAccess(nameof(DateTimeOffset.UtcNow))),
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.DateUtcNowOffset, Table,
		new() { Piped = PipedForm.Rejected, Category = FunctionCategory.Date });
}
