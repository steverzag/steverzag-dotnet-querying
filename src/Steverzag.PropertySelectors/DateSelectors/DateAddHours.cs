using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors.DateSelectors;

internal static class DateAddHours
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([Implementations.DateWith("AddHours"), ArgumentConstraint.Numeric], Implementations.DateAddResultType,
			p => target => target.CreateDateAddFunction("AddHours", p[0], p[1])),
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.DateAddHours, Table,
		new() { Piped = PipedForm.FirstArgument, Category = FunctionCategory.Date });
}
