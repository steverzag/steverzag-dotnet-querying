using Steverzag.PropertySelectors.Registration;
using Steverzag.PropertySelectors.SelectorImplementations;

namespace Steverzag.PropertySelectors.StringSelectors;

internal static class StringReplace
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([ArgumentConstraint.String, ArgumentConstraint.String], ResultTypes.Fixed(typeof(string)),
			p => target => target.CreateStringInstanceFunction(MethodInfos.StringReplaceMethodInfo, p[0], p[1]))
		{ Target = ArgumentConstraint.String },
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.StringReplace, Table,
		new() { Category = FunctionCategory.String });
}
