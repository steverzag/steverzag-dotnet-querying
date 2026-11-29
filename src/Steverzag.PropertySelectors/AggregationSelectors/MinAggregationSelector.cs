using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors.AggregationSelectors;

[SelectorToken(SelectorDefaults.MinAggregateFunction, Arguments = ArgumentScope.TargetElement, Category = FunctionCategory.Aggregation)]
internal record MinAggregationSelector<T> : FunctionPropertySelector<T>, IFunctionSignatures
{
	public MinAggregationSelector() : base(SelectorDefaults.MinAggregateFunction) { }
	public MinAggregationSelector(List<PropertySelector> parameters) : base(SelectorDefaults.MinAggregateFunction, parameters) { }
	public static IReadOnlyList<FunctionSignature> Signatures => MinAggregationSelector.Table;
}

[SelectorToken(SelectorDefaults.MinAggregateFunction, Arguments = ArgumentScope.TargetElement, Category = FunctionCategory.Aggregation)]
internal record MinAggregationSelector : FunctionPropertySelector, IFunctionSignatures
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

	public MinAggregationSelector() : base(SelectorDefaults.MinAggregateFunction) { }
	public MinAggregationSelector(List<PropertySelector> parameters) : base(SelectorDefaults.MinAggregateFunction, parameters) { }
	public static IReadOnlyList<FunctionSignature> Signatures => Table;
}
