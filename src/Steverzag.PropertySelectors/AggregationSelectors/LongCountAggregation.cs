using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors.AggregationSelectors;

internal static class LongCountAggregation
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([], ResultTypes.Fixed(typeof(long)),
			_ => target => target!.CreateAggregateLongCountFunction())
		{ Target = ArgumentConstraint.Collection },
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.LongCountAggregateFunction, Table,
		new() { Category = FunctionCategory.Aggregation });
}
