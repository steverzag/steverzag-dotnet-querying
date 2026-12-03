using Steverzag.PropertySelectors.Registration;
using Steverzag.PropertySelectors.SelectorImplementations;

namespace Steverzag.PropertySelectors.ArithmeticSelectors;

internal static class MathSqrt
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([ArgumentConstraint.Numeric], ResultTypes.FixedLiftedByArguments(typeof(double)),
			p => target => target.CreateUnaryMathFunction(MethodInfos.MathSqrtMethodInfo, p[0])),
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.MathSqrt, Table,
		new() { Piped = PipedForm.FirstArgument, Category = FunctionCategory.Math });
}
