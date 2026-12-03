using Steverzag.PropertySelectors.Registration;
using Steverzag.PropertySelectors.SelectorImplementations;

namespace Steverzag.PropertySelectors.StringSelectors;

internal static class StringConcat
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([ArgumentConstraint.String, ArgumentConstraint.String], ResultTypes.Fixed(typeof(string)),
			p => target => target.CreateStringStaticFunction(MethodInfos.StringConcat_2_MethodInfo, p[0], p[1])),
		new([ArgumentConstraint.String, ArgumentConstraint.String, ArgumentConstraint.String], ResultTypes.Fixed(typeof(string)),
			p => target => target.CreateStringStaticFunction(MethodInfos.StringConcat_3_MethodInfo, p[0], p[1], p[2])),
		new([ArgumentConstraint.String, ArgumentConstraint.String, ArgumentConstraint.String, ArgumentConstraint.String], ResultTypes.Fixed(typeof(string)),
			p => target => target.CreateStringStaticFunction(MethodInfos.StringConcat_4_MethodInfo, p[0], p[1], p[2], p[3])),
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.StringConcat, Table,
		new() { Piped = PipedForm.FirstArgument, Category = FunctionCategory.String, HandlesNull = true });
}
