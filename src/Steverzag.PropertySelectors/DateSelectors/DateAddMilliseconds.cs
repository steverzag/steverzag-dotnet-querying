using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors.DateSelectors;

internal static class DateAddMilliseconds
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([Implementations.DateWith("AddMilliseconds"), ArgumentConstraint.Numeric], Implementations.DateAddResultType,
			p => target => target.CreateDateAddFunction("AddMilliseconds", p[0], p[1])),
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.DateAddMilliseconds, Table,
		new() { Piped = PipedForm.FirstArgument, Category = FunctionCategory.Date });
}
