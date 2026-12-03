using Steverzag.PropertySelectors.Registration;
using Steverzag.PropertySelectors.SelectorImplementations;

namespace Steverzag.PropertySelectors.StringSelectors;

internal static class StringTrimStart
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([], ResultTypes.Fixed(typeof(string)),
			p => target => target.CreateStringInstanceFunction(MethodInfos.StringTrimStartMethodInfo))
		{ Target = ArgumentConstraint.String },
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.StringTrimStart, Table,
		new() { Category = FunctionCategory.String });
}
