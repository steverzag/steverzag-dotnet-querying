using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors.DateSelectors;

internal static class DateAddSeconds
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([Implementations.DateWith("AddSeconds"), ArgumentConstraint.Numeric], Implementations.DateAddResultType,
			p => target => target.CreateDateAddFunction("AddSeconds", p[0], p[1])),
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.DateAddSeconds, Table,
		new() { Piped = PipedForm.FirstArgument, Category = FunctionCategory.Date });
}
