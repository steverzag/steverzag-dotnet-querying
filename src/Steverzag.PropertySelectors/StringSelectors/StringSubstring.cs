using Steverzag.PropertySelectors.Registration;
using Steverzag.PropertySelectors.SelectorImplementations;

namespace Steverzag.PropertySelectors.StringSelectors;

internal static class StringSubstring
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([ArgumentConstraint.Integer], ResultTypes.Fixed(typeof(string)),
			p => target => target.CreateStringInstanceFunction(MethodInfos.StringSubstringMethodInfo, p[0]))
		{ Target = ArgumentConstraint.String },
		new([ArgumentConstraint.Integer, ArgumentConstraint.Integer], ResultTypes.Fixed(typeof(string)),
			p => target => target.CreateStringInstanceFunction(MethodInfos.StringSubstring_2_MethodInfo, p[0], p[1]))
		{ Target = ArgumentConstraint.String },
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.StringSubstring, Table,
		new() { Category = FunctionCategory.String });
}
