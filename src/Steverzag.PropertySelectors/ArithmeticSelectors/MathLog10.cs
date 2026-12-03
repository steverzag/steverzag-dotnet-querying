using Steverzag.PropertySelectors.Registration;
using Steverzag.PropertySelectors.SelectorImplementations;

namespace Steverzag.PropertySelectors.ArithmeticSelectors;

internal static class MathLog10
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([ArgumentConstraint.Numeric], ResultTypes.FixedLiftedByArguments(typeof(double)),
			p => target => target.CreateUnaryMathFunction(MethodInfos.MathLog10MethodInfo, p[0])),
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.MathLog10, Table,
		new() { Piped = PipedForm.FirstArgument, Category = FunctionCategory.Math });
}
