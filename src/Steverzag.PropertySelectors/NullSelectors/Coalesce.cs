using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors.NullSelectors;

internal static class Coalesce
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([ArgumentConstraint.Any], (t, a) => Implementations.ResolveCoalesceType([t, .. a]),
			p => target => target.CreateCoalesceExpression(p))
		{ Rest = ArgumentConstraint.Any, OfferedAfter = Implementations.CoalesceAppliesTo, AdaptLiterals = ArithmeticSelectors.ArithmeticUtils.LiteralsTakeTheValuesType(SelectorDefaults.Coalesce, count => Enumerable.Range(0, count), targetIsAValue: true) },
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.Coalesce, Table,
		new() { Category = FunctionCategory.Null, HandlesNull = true });
}
