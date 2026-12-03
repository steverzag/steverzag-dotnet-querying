using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors.AggregationSelectors;

internal static class SumAggregation
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([], (t, _) => ResultTypes.ElementOf(t),
			_ => target => target!.CreateAggregateSumFunction())
		{ Target = ArgumentConstraint.NumericCollection },
		new([Implementations.SummableValue], (_, a) => a[0],
			p => target => target!.CreateAggregateSumFunction(p[0]))
		{ Target = ArgumentConstraint.Collection },
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.SumAggregateFunction, Table,
		new() { Arguments = ArgumentScope.TargetElement, Category = FunctionCategory.Aggregation });
}
