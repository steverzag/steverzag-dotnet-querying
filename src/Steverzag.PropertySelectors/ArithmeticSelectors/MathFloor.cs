using Steverzag.PropertySelectors.Registration;
using Steverzag.PropertySelectors.SelectorImplementations;

namespace Steverzag.PropertySelectors.ArithmeticSelectors;

internal static class MathFloor
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([ArgumentConstraint.Numeric], (_, a) => Implementations.MathResultType(MethodInfos.MathFloorMethodInfo, a),
			p => target => target.CreateUnaryMathFunction(MethodInfos.MathFloorMethodInfo, p[0], matchOperandType: true)),
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.MathFloor, Table,
		new() { Piped = PipedForm.FirstArgument, Category = FunctionCategory.Math });
}
