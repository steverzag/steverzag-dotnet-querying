using Steverzag.PropertySelectors.Registration;
using Steverzag.PropertySelectors.SelectorImplementations;

namespace Steverzag.PropertySelectors.ArithmeticSelectors;

internal static class MathAtan2
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([ArgumentConstraint.Numeric, ArgumentConstraint.Numeric], ResultTypes.FixedLiftedByArguments(typeof(double)),
			p => target => target.CreateBinaryMathFunction(MethodInfos.MathAtan2MethodInfo, p[0], p[1])),
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.MathAtan2, Table,
		new() { Piped = PipedForm.FirstArgument, Category = FunctionCategory.Math });
}
