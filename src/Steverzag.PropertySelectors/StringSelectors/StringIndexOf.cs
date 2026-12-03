using Steverzag.PropertySelectors.Registration;
using Steverzag.PropertySelectors.SelectorImplementations;

namespace Steverzag.PropertySelectors.StringSelectors;

internal static class StringIndexOf
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([ArgumentConstraint.String], ResultTypes.Fixed(typeof(int)),
			p => target => target.CreateStringInstanceFunction(MethodInfos.StringIndexOfMethodInfo, p[0]))
		{ Target = ArgumentConstraint.String },
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.StringIndexOf, Table,
		new() { Category = FunctionCategory.String });
}
