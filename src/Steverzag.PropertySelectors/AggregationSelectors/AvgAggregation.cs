using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors.AggregationSelectors;

internal static class AvgAggregation
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([], (t, _) => Implementations.LiftedAggregateType(nameof(Enumerable.Average), ResultTypes.ElementOf(t)),
			_ => target => target!.CreateAggregateAvgFunction())
		{ Target = ArgumentConstraint.NumericCollection },
		new([Implementations.SummableValue], (_, a) => Implementations.LiftedAggregateType(nameof(Enumerable.Average), a[0]),
			p => target => target!.CreateAggregateAvgFunction(p[0]))
		{ Target = ArgumentConstraint.Collection },
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.AvgAggregateFunction, Table,
		new() { Arguments = ArgumentScope.TargetElement, Category = FunctionCategory.Aggregation });
}
