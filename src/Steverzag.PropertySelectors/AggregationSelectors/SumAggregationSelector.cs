using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors.AggregationSelectors;

[SelectorToken(SelectorDefaults.SumAggregateFunction, Arguments = ArgumentScope.TargetElement, Category = FunctionCategory.Aggregation)]
internal record SumAggregationSelector<T> : FunctionPropertySelector<T>, IFunctionSignatures
{
	public SumAggregationSelector() : base(SelectorDefaults.SumAggregateFunction) { }
	public SumAggregationSelector(List<PropertySelector> parameters) : base(SelectorDefaults.SumAggregateFunction, parameters) { }
	public static IReadOnlyList<FunctionSignature> Signatures => SumAggregationSelector.Table;
}

[SelectorToken(SelectorDefaults.SumAggregateFunction, Arguments = ArgumentScope.TargetElement, Category = FunctionCategory.Aggregation)]
internal record SumAggregationSelector : FunctionPropertySelector, IFunctionSignatures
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

	public SumAggregationSelector() : base(SelectorDefaults.SumAggregateFunction) { }
	public SumAggregationSelector(List<PropertySelector> parameters) : base(SelectorDefaults.SumAggregateFunction, parameters) { }
	public static IReadOnlyList<FunctionSignature> Signatures => Table;
}
