using Steverzag.PropertySelectors.Registration;
using Steverzag.PropertySelectors.SelectorImplementations;

namespace Steverzag.PropertySelectors.ArithmeticSelectors;

internal static class MathTruncate
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([ArgumentConstraint.Numeric], (_, a) => Implementations.MathResultType(MethodInfos.MathTruncateMethodInfo, a),
			p => target => target.CreateUnaryMathFunction(MethodInfos.MathTruncateMethodInfo, p[0], matchOperandType: true)),
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.MathTruncate, Table,
		new() { Piped = PipedForm.FirstArgument, Category = FunctionCategory.Math });
}
