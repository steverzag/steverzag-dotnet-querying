using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors.DateSelectors;

internal static class DateToday
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([], ResultTypes.Fixed(typeof(DateTime)), _ => target => target.CreateDateTimeStaticAccess("Today")),
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.DateToday, Table,
		new() { Piped = PipedForm.Rejected, Category = FunctionCategory.Date });
}
