using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors.AggregationSelectors;

internal static class CountAggregation
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([], ResultTypes.Fixed(typeof(int)),
			_ => target => target!.CreateAggregateCountFunction())
		{ Target = ArgumentConstraint.Collection },
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.CountAggregateFunction, Table,
		new() { Category = FunctionCategory.Aggregation });
}
