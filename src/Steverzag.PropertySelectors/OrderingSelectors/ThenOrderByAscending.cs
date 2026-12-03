using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors.OrderingSelectors;

internal static class ThenOrderByAscending
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([], (t, _) => Implementations.OrderedType(t), _ => target => target!.CreateThenOrderByAscendingFunction())
		{ Target = Implementations.OrderedCollection },
		new([ArgumentConstraint.Any], (t, _) => Implementations.OrderedType(t), p => target => target!.CreateThenOrderByAscendingFunction(p[0]))
		{ Target = Implementations.OrderedCollection },
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.ThenOrderByAscending, Table,
		new() { Arguments = ArgumentScope.TargetElement, Category = FunctionCategory.Ordering });
}
