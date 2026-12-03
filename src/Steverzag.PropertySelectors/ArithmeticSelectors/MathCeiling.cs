using Steverzag.PropertySelectors.Registration;
using Steverzag.PropertySelectors.SelectorImplementations;

namespace Steverzag.PropertySelectors.ArithmeticSelectors;

internal static class MathCeiling
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([ArgumentConstraint.Numeric], (_, a) => Implementations.MathResultType(MethodInfos.MathCeilingMethodInfo, a),
			p => target => target.CreateUnaryMathFunction(MethodInfos.MathCeilingMethodInfo, p[0], matchOperandType: true)),
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.MathCeiling, Table,
		new() { Piped = PipedForm.FirstArgument, Category = FunctionCategory.Math });
}
