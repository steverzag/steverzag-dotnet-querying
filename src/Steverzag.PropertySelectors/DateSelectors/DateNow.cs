using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors.DateSelectors;

internal static class DateNow
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([], ResultTypes.Fixed(typeof(DateTime)), _ => target => target.CreateDateTimeStaticAccess("Now")),
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.DateNow, Table,
		new() { Piped = PipedForm.Rejected, Category = FunctionCategory.Date });
}
