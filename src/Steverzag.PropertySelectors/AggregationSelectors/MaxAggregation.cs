using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors.AggregationSelectors;

internal static class MaxAggregation
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([], (t, _) => Implementations.LiftedAggregateType(nameof(Enumerable.Max), ResultTypes.ElementOf(t)),
			_ => target => target!.CreateAggregateMaxFunction())
		{ Target = ArgumentConstraint.Collection },
		new([ArgumentConstraint.Any], (_, a) => Implementations.LiftedAggregateType(nameof(Enumerable.Max), a[0]),
			p => target => target!.CreateAggregateMaxFunction(p[0]))
		{ Target = ArgumentConstraint.Collection },
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.MaxAggregateFunction, Table,
		new() { Arguments = ArgumentScope.TargetElement, Category = FunctionCategory.Aggregation });
}
