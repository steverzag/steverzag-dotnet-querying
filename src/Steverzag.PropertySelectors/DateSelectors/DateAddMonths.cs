using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors.DateSelectors;

internal static class DateAddMonths
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([Implementations.DateWith("AddMonths"), ArgumentConstraint.Numeric], Implementations.DateAddResultType,
			p => target => target.CreateDateAddFunction("AddMonths", p[0], p[1])),
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.DateAddMonths, Table,
		new() { Piped = PipedForm.FirstArgument, Category = FunctionCategory.Date });
}
