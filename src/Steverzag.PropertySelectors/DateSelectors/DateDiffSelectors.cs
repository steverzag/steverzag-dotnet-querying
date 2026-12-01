using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors.DateSelectors;

[SelectorToken(SelectorDefaults.DateDiffDays, Piped = PipedForm.FirstArgument, Category = FunctionCategory.Date, HandlesNull = true)]
internal record DateDiffDaysSelector<T> : FunctionPropertySelector<T>, IFunctionSignatures
{
	public DateDiffDaysSelector() : base(SelectorDefaults.DateDiffDays) { }
	public DateDiffDaysSelector(List<PropertySelector> parameters) : base(SelectorDefaults.DateDiffDays, parameters) { }
	public static IReadOnlyList<FunctionSignature> Signatures => DateDiffDaysSelector.Table;
}

[SelectorToken(SelectorDefaults.DateDiffDays, Piped = PipedForm.FirstArgument, Category = FunctionCategory.Date, HandlesNull = true)]
internal record DateDiffDaysSelector : FunctionPropertySelector, IFunctionSignatures
{
	internal static readonly IReadOnlyList<FunctionSignature> Table = Implementations.DateDifferenceTable(nameof(TimeSpan.TotalDays), 1);

	public DateDiffDaysSelector() : base(SelectorDefaults.DateDiffDays) { }
	public DateDiffDaysSelector(List<PropertySelector> parameters) : base(SelectorDefaults.DateDiffDays, parameters) { }
	public static IReadOnlyList<FunctionSignature> Signatures => Table;
}

[SelectorToken(SelectorDefaults.DateDiffHours, Piped = PipedForm.FirstArgument, Category = FunctionCategory.Date, HandlesNull = true)]
internal record DateDiffHoursSelector<T> : FunctionPropertySelector<T>, IFunctionSignatures
{
	public DateDiffHoursSelector() : base(SelectorDefaults.DateDiffHours) { }
	public DateDiffHoursSelector(List<PropertySelector> parameters) : base(SelectorDefaults.DateDiffHours, parameters) { }
	public static IReadOnlyList<FunctionSignature> Signatures => DateDiffHoursSelector.Table;
}

[SelectorToken(SelectorDefaults.DateDiffHours, Piped = PipedForm.FirstArgument, Category = FunctionCategory.Date, HandlesNull = true)]
internal record DateDiffHoursSelector : FunctionPropertySelector, IFunctionSignatures
{
	internal static readonly IReadOnlyList<FunctionSignature> Table = Implementations.DateDifferenceTable(nameof(TimeSpan.TotalHours), 24);

	public DateDiffHoursSelector() : base(SelectorDefaults.DateDiffHours) { }
	public DateDiffHoursSelector(List<PropertySelector> parameters) : base(SelectorDefaults.DateDiffHours, parameters) { }
	public static IReadOnlyList<FunctionSignature> Signatures => Table;
}

[SelectorToken(SelectorDefaults.DateDiffMinutes, Piped = PipedForm.FirstArgument, Category = FunctionCategory.Date, HandlesNull = true)]
internal record DateDiffMinutesSelector<T> : FunctionPropertySelector<T>, IFunctionSignatures
{
	public DateDiffMinutesSelector() : base(SelectorDefaults.DateDiffMinutes) { }
	public DateDiffMinutesSelector(List<PropertySelector> parameters) : base(SelectorDefaults.DateDiffMinutes, parameters) { }
	public static IReadOnlyList<FunctionSignature> Signatures => DateDiffMinutesSelector.Table;
}

[SelectorToken(SelectorDefaults.DateDiffMinutes, Piped = PipedForm.FirstArgument, Category = FunctionCategory.Date, HandlesNull = true)]
internal record DateDiffMinutesSelector : FunctionPropertySelector, IFunctionSignatures
{
	internal static readonly IReadOnlyList<FunctionSignature> Table = Implementations.DateDifferenceTable(nameof(TimeSpan.TotalMinutes), 24 * 60);

	public DateDiffMinutesSelector() : base(SelectorDefaults.DateDiffMinutes) { }
	public DateDiffMinutesSelector(List<PropertySelector> parameters) : base(SelectorDefaults.DateDiffMinutes, parameters) { }
	public static IReadOnlyList<FunctionSignature> Signatures => Table;
}

[SelectorToken(SelectorDefaults.DateDiffSeconds, Piped = PipedForm.FirstArgument, Category = FunctionCategory.Date, HandlesNull = true)]
internal record DateDiffSecondsSelector<T> : FunctionPropertySelector<T>, IFunctionSignatures
{
	public DateDiffSecondsSelector() : base(SelectorDefaults.DateDiffSeconds) { }
	public DateDiffSecondsSelector(List<PropertySelector> parameters) : base(SelectorDefaults.DateDiffSeconds, parameters) { }
	public static IReadOnlyList<FunctionSignature> Signatures => DateDiffSecondsSelector.Table;
}

[SelectorToken(SelectorDefaults.DateDiffSeconds, Piped = PipedForm.FirstArgument, Category = FunctionCategory.Date, HandlesNull = true)]
internal record DateDiffSecondsSelector : FunctionPropertySelector, IFunctionSignatures
{
	internal static readonly IReadOnlyList<FunctionSignature> Table = Implementations.DateDifferenceTable(nameof(TimeSpan.TotalSeconds), 24 * 60 * 60);

	public DateDiffSecondsSelector() : base(SelectorDefaults.DateDiffSeconds) { }
	public DateDiffSecondsSelector(List<PropertySelector> parameters) : base(SelectorDefaults.DateDiffSeconds, parameters) { }
	public static IReadOnlyList<FunctionSignature> Signatures => Table;
}

[SelectorToken(SelectorDefaults.DateDiffWeeks, Piped = PipedForm.FirstArgument, Category = FunctionCategory.Date, HandlesNull = true)]
internal record DateDiffWeeksSelector<T> : FunctionPropertySelector<T>, IFunctionSignatures
{
	public DateDiffWeeksSelector() : base(SelectorDefaults.DateDiffWeeks) { }
	public DateDiffWeeksSelector(List<PropertySelector> parameters) : base(SelectorDefaults.DateDiffWeeks, parameters) { }
	public static IReadOnlyList<FunctionSignature> Signatures => DateDiffWeeksSelector.Table;
}

[SelectorToken(SelectorDefaults.DateDiffWeeks, Piped = PipedForm.FirstArgument, Category = FunctionCategory.Date, HandlesNull = true)]
internal record DateDiffWeeksSelector : FunctionPropertySelector, IFunctionSignatures
{
	internal static readonly IReadOnlyList<FunctionSignature> Table = Implementations.DateDifferenceTable(nameof(TimeSpan.TotalDays), 1, divisor: 7);

	public DateDiffWeeksSelector() : base(SelectorDefaults.DateDiffWeeks) { }
	public DateDiffWeeksSelector(List<PropertySelector> parameters) : base(SelectorDefaults.DateDiffWeeks, parameters) { }
	public static IReadOnlyList<FunctionSignature> Signatures => Table;
}

[SelectorToken(SelectorDefaults.DateDiffMonths, Piped = PipedForm.FirstArgument, Category = FunctionCategory.Date, HandlesNull = true)]
internal record DateDiffMonthsSelector<T> : FunctionPropertySelector<T>, IFunctionSignatures
{
	public DateDiffMonthsSelector() : base(SelectorDefaults.DateDiffMonths) { }
	public DateDiffMonthsSelector(List<PropertySelector> parameters) : base(SelectorDefaults.DateDiffMonths, parameters) { }
	public static IReadOnlyList<FunctionSignature> Signatures => DateDiffMonthsSelector.Table;
}

[SelectorToken(SelectorDefaults.DateDiffMonths, Piped = PipedForm.FirstArgument, Category = FunctionCategory.Date, HandlesNull = true)]
internal record DateDiffMonthsSelector : FunctionPropertySelector, IFunctionSignatures
{
	internal static readonly IReadOnlyList<FunctionSignature> Table = Implementations.CalendarDifferenceTable(1);

	public DateDiffMonthsSelector() : base(SelectorDefaults.DateDiffMonths) { }
	public DateDiffMonthsSelector(List<PropertySelector> parameters) : base(SelectorDefaults.DateDiffMonths, parameters) { }
	public static IReadOnlyList<FunctionSignature> Signatures => Table;
}

[SelectorToken(SelectorDefaults.DateDiffYears, Piped = PipedForm.FirstArgument, Category = FunctionCategory.Date, HandlesNull = true)]
internal record DateDiffYearsSelector<T> : FunctionPropertySelector<T>, IFunctionSignatures
{
	public DateDiffYearsSelector() : base(SelectorDefaults.DateDiffYears) { }
	public DateDiffYearsSelector(List<PropertySelector> parameters) : base(SelectorDefaults.DateDiffYears, parameters) { }
	public static IReadOnlyList<FunctionSignature> Signatures => DateDiffYearsSelector.Table;
}

[SelectorToken(SelectorDefaults.DateDiffYears, Piped = PipedForm.FirstArgument, Category = FunctionCategory.Date, HandlesNull = true)]
internal record DateDiffYearsSelector : FunctionPropertySelector, IFunctionSignatures
{
	internal static readonly IReadOnlyList<FunctionSignature> Table = Implementations.CalendarDifferenceTable(12);

	public DateDiffYearsSelector() : base(SelectorDefaults.DateDiffYears) { }
	public DateDiffYearsSelector(List<PropertySelector> parameters) : base(SelectorDefaults.DateDiffYears, parameters) { }
	public static IReadOnlyList<FunctionSignature> Signatures => Table;
}

[SelectorToken(SelectorDefaults.DateNowOffset, Piped = PipedForm.Rejected, Category = FunctionCategory.Date)]
internal record DateNowOffsetSelector<T> : FunctionPropertySelector<T>, IFunctionSignatures
{
	public DateNowOffsetSelector() : base(SelectorDefaults.DateNowOffset) { }
	public DateNowOffsetSelector(List<PropertySelector> parameters) : base(SelectorDefaults.DateNowOffset, parameters) { }
	public static IReadOnlyList<FunctionSignature> Signatures => DateNowOffsetSelector.Table;
}

[SelectorToken(SelectorDefaults.DateNowOffset, Piped = PipedForm.Rejected, Category = FunctionCategory.Date)]
internal record DateNowOffsetSelector : FunctionPropertySelector, IFunctionSignatures
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([], ResultTypes.Fixed(typeof(DateTimeOffset)), _ => target => target.CreateDateTimeOffsetStaticAccess(nameof(DateTimeOffset.Now))),
	];

	public DateNowOffsetSelector() : base(SelectorDefaults.DateNowOffset) { }
	public DateNowOffsetSelector(List<PropertySelector> parameters) : base(SelectorDefaults.DateNowOffset, parameters) { }
	public static IReadOnlyList<FunctionSignature> Signatures => Table;
}

[SelectorToken(SelectorDefaults.DateUtcNowOffset, Piped = PipedForm.Rejected, Category = FunctionCategory.Date)]
internal record DateUtcNowOffsetSelector<T> : FunctionPropertySelector<T>, IFunctionSignatures
{
	public DateUtcNowOffsetSelector() : base(SelectorDefaults.DateUtcNowOffset) { }
	public DateUtcNowOffsetSelector(List<PropertySelector> parameters) : base(SelectorDefaults.DateUtcNowOffset, parameters) { }
	public static IReadOnlyList<FunctionSignature> Signatures => DateUtcNowOffsetSelector.Table;
}

[SelectorToken(SelectorDefaults.DateUtcNowOffset, Piped = PipedForm.Rejected, Category = FunctionCategory.Date)]
internal record DateUtcNowOffsetSelector : FunctionPropertySelector, IFunctionSignatures
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([], ResultTypes.Fixed(typeof(DateTimeOffset)), _ => target => target.CreateDateTimeOffsetStaticAccess(nameof(DateTimeOffset.UtcNow))),
	];

	public DateUtcNowOffsetSelector() : base(SelectorDefaults.DateUtcNowOffset) { }
	public DateUtcNowOffsetSelector(List<PropertySelector> parameters) : base(SelectorDefaults.DateUtcNowOffset, parameters) { }
	public static IReadOnlyList<FunctionSignature> Signatures => Table;
}
