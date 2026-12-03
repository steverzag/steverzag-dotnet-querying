using Steverzag.PropertySelectors.Registration;
using Steverzag.PropertySelectors.SelectorImplementations;

namespace Steverzag.PropertySelectors.ArithmeticSelectors;

internal static class MathMax
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([ArgumentConstraint.Numeric, ArgumentConstraint.Numeric], (_, a) => Implementations.MaxMinResultType(a),
			p => target => target.CreateMaxOrMin(p[0], p[1], max: true)),
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.MathMax, Table,
		new() { Piped = PipedForm.FirstArgument, Category = FunctionCategory.Math, HandlesNull = true });
}
