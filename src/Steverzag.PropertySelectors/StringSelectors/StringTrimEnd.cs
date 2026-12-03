using Steverzag.PropertySelectors.Registration;
using Steverzag.PropertySelectors.SelectorImplementations;

namespace Steverzag.PropertySelectors.StringSelectors;

internal static class StringTrimEnd
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([], ResultTypes.Fixed(typeof(string)),
			p => target => target.CreateStringInstanceFunction(MethodInfos.StringTrimEndMethodInfo))
		{ Target = ArgumentConstraint.String },
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.StringTrimEnd, Table,
		new() { Category = FunctionCategory.String });
}
