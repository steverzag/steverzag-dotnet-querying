using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors.ArithmeticSelectors;

internal static class MathMax
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([ArgumentConstraint.Numeric, ArgumentConstraint.Numeric], (_, a) => Implementations.MaxMinResultType(SelectorDefaults.MathMax, a),
			p => target => target.CreateMaxOrMin(p[0], p[1], max: true))
		{ AdaptLiterals = ArithmeticUtils.LiteralsTakeTheValuesType(SelectorDefaults.MathMax, _ => [0, 1]) },
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.MathMax, Table,
		new() { Piped = PipedForm.FirstArgument, Category = FunctionCategory.Math, HandlesNull = true });
}
