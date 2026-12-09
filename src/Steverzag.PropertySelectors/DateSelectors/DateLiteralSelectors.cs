using Steverzag.PropertySelectors.Registration;
using Steverzag.PropertySelectors.ValueSelectors;
using System.Globalization;
using System.Linq.Expressions;

namespace Steverzag.PropertySelectors.DateSelectors;

internal static class DateTimeLiteral
{
	internal static readonly IReadOnlyList<FunctionSignature> Table = [DateLiterals.Signature(SelectorDefaults.DateTimeLiteral, DateLiterals.ParseDateTime)];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.DateTimeLiteral, Table,
		new() { Piped = PipedForm.Rejected, Category = FunctionCategory.Date });
}

internal static class DateTimeOffsetLiteral
{
	internal static readonly IReadOnlyList<FunctionSignature> Table = [DateLiterals.Signature(SelectorDefaults.DateTimeOffsetLiteral, DateLiterals.ParseDateTimeOffset)];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.DateTimeOffsetLiteral, Table,
		new() { Piped = PipedForm.Rejected, Category = FunctionCategory.Date });
}

internal static class DateOnlyLiteral
{
	internal static readonly IReadOnlyList<FunctionSignature> Table = [DateLiterals.Signature(SelectorDefaults.DateOnlyLiteral, DateLiterals.ParseDateOnly)];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.DateOnlyLiteral, Table,
		new() { Piped = PipedForm.Rejected, Category = FunctionCategory.Date });
}

internal static class TimeOnlyLiteral
{
	internal static readonly IReadOnlyList<FunctionSignature> Table = [DateLiterals.Signature(SelectorDefaults.TimeOnlyLiteral, DateLiterals.ParseTimeOnly)];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.TimeOnlyLiteral, Table,
		new() { Piped = PipedForm.Rejected, Category = FunctionCategory.Date });
}

internal static class DateLiterals
{
	internal static DateTime ParseDateTime(string text) => DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
	internal static DateTimeOffset ParseDateTimeOffset(string text)
	{
		if (DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind).Kind == DateTimeKind.Unspecified)
			throw new FormatException("It needs Z or an offset: 2026-11-27T14:30:00Z, 2026-11-27T14:30:00+02:00.");

		return DateTimeOffset.Parse(text, CultureInfo.InvariantCulture);
	}

	internal static DateOnly ParseDateOnly(string text) => DateOnly.Parse(text, CultureInfo.InvariantCulture);
	internal static TimeOnly ParseTimeOnly(string text) => TimeOnly.Parse(text, CultureInfo.InvariantCulture);

	internal static FunctionSignature Signature<TValue>(string token, Func<string, TValue> parse) =>
		new([ArgumentConstraint.StringLiteral], ResultTypes.Fixed(typeof(TValue)), parameters =>
		{
			var text = (string)((ILiteralSelector)parameters[0]).Value;

			TValue value;
			try
			{
				value = parse(text);
			}
			catch (FormatException e)
			{
				throw new ArgumentException($"Invalid {token} literal \"{text}\": {e.Message}", e);
			}

			return _ => Expression.Constant(value, typeof(TValue));
		});
}
