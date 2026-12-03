using Steverzag.PropertySelectors.Registration;
using Steverzag.PropertySelectors.SelectorImplementations;

namespace Steverzag.PropertySelectors.StringSelectors;

internal static class StringToLower
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([], ResultTypes.Fixed(typeof(string)),
			p => target => target.CreateStringInstanceFunction(MethodInfos.StringToLowerMethodInfo))
		{ Target = ArgumentConstraint.String },
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.StringToLower, Table,
		new() { Category = FunctionCategory.String });
}
