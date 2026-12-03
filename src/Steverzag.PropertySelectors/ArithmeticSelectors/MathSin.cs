using Steverzag.PropertySelectors.Registration;
using Steverzag.PropertySelectors.SelectorImplementations;

namespace Steverzag.PropertySelectors.ArithmeticSelectors;

internal static class MathSin
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([ArgumentConstraint.Numeric], ResultTypes.FixedLiftedByArguments(typeof(double)),
			p => target => target.CreateUnaryMathFunction(MethodInfos.SinMethodInfo, p[0])),
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.MathSin, Table,
		new() { Piped = PipedForm.FirstArgument, Category = FunctionCategory.Math });
}
