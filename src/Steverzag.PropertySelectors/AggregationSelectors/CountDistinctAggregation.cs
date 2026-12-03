using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors.AggregationSelectors;

internal static class CountDistinctAggregation
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([], ResultTypes.Fixed(typeof(int)),
			_ => target => target!.CreateAggregateCountDistinctFunction())
		{ Target = ArgumentConstraint.Collection },
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.CountDistinctAggregateFunction, Table,
		new() { Category = FunctionCategory.Aggregation });
}
