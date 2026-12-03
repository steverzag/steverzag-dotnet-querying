using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors.DateSelectors;

internal static class DateAddMinutes
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([Implementations.DateWith("AddMinutes"), ArgumentConstraint.Numeric], Implementations.DateAddResultType,
			p => target => target.CreateDateAddFunction("AddMinutes", p[0], p[1])),
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.DateAddMinutes, Table,
		new() { Piped = PipedForm.FirstArgument, Category = FunctionCategory.Date });
}
