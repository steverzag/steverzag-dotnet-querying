using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors.AggregationSelectors;

internal static class MinAggregation
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([], (t, _) => Implementations.LiftedAggregateType(nameof(Enumerable.Min), ResultTypes.ElementOf(t)),
			_ => target => target!.CreateAggregateMinFunction())
		{ Target = ArgumentConstraint.Collection },
		new([ArgumentConstraint.Any], (_, a) => Implementations.LiftedAggregateType(nameof(Enumerable.Min), a[0]),
			p => target => target!.CreateAggregateMinFunction(p[0]))
		{ Target = ArgumentConstraint.Collection },
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.MinAggregateFunction, Table,
		new() { Arguments = ArgumentScope.TargetElement, Category = FunctionCategory.Aggregation });
}
