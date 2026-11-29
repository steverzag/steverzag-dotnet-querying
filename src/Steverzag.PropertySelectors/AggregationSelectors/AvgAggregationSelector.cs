using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors.AggregationSelectors;

[SelectorToken(SelectorDefaults.AvgAggregateFunction, Arguments = ArgumentScope.TargetElement, Category = FunctionCategory.Aggregation)]
internal record AvgAggregationSelector<T> : FunctionPropertySelector<T>, IFunctionSignatures
{
	public AvgAggregationSelector() : base(SelectorDefaults.AvgAggregateFunction) { }
	public AvgAggregationSelector(List<PropertySelector> parameters) : base(SelectorDefaults.AvgAggregateFunction, parameters) { }
	public static IReadOnlyList<FunctionSignature> Signatures => AvgAggregationSelector.Table;
}

[SelectorToken(SelectorDefaults.AvgAggregateFunction, Arguments = ArgumentScope.TargetElement, Category = FunctionCategory.Aggregation)]
internal record AvgAggregationSelector : FunctionPropertySelector, IFunctionSignatures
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

	public AvgAggregationSelector() : base(SelectorDefaults.AvgAggregateFunction) { }
	public AvgAggregationSelector(List<PropertySelector> parameters) : base(SelectorDefaults.AvgAggregateFunction, parameters) { }
	public static IReadOnlyList<FunctionSignature> Signatures => Table;
}
