using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors.ArithmeticSelectors;

internal static class MathMin
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([ArgumentConstraint.Numeric, ArgumentConstraint.Numeric], (_, a) => Implementations.MaxMinResultType(SelectorDefaults.MathMin, a),
			p => target => target.CreateMaxOrMin(p[0], p[1], max: false))
		{ AdaptLiterals = ArithmeticUtils.LiteralsTakeTheValuesType(SelectorDefaults.MathMin, _ => [0, 1]) },
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.MathMin, Table,
		new() { Piped = PipedForm.FirstArgument, Category = FunctionCategory.Math, HandlesNull = true });
}
