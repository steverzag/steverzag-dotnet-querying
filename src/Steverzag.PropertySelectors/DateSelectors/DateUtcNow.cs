using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors.DateSelectors;

internal static class DateUtcNow
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([], ResultTypes.Fixed(typeof(DateTime)), _ => target => target.CreateDateTimeStaticAccess("UtcNow")),
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.DateUtcNow, Table,
		new() { Piped = PipedForm.Rejected, Category = FunctionCategory.Date });
}
