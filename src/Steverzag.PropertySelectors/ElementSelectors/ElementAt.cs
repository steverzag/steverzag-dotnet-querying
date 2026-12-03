using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors.ElementSelectors;

internal static class ElementAt
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([ArgumentConstraint.IntegerLiteral], (t, _) => ResultTypes.ElementOf(t), p => target => target!.CreateElementAtFunction(p[0]))
		{ Target = ArgumentConstraint.Collection },
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.ElementAtIndex, Table,
		new() { Category = FunctionCategory.Element });
}
