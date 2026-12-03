using Steverzag.PropertySelectors.Registration;
using Steverzag.PropertySelectors.SelectorImplementations;

namespace Steverzag.PropertySelectors.StringSelectors;

internal static class StringCompare
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([ArgumentConstraint.String, ArgumentConstraint.String], ResultTypes.Fixed(typeof(int)),
			p => target => target.CreateStringStaticFunction(MethodInfos.StringCompareMethodInfo, p[0], p[1])),
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.StringCompare, Table,
		new() { Piped = PipedForm.FirstArgument, Category = FunctionCategory.String, HandlesNull = true });
}
