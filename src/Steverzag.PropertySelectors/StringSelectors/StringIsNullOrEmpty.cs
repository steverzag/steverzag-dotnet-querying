using Steverzag.PropertySelectors.Registration;
using Steverzag.PropertySelectors.SelectorImplementations;

namespace Steverzag.PropertySelectors.StringSelectors;

internal static class StringIsNullOrEmpty
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([ArgumentConstraint.String], ResultTypes.Fixed(typeof(bool)),
			p => target => target.CreateStringStaticFunction(MethodInfos.StringIsNullOrEmptyMethodInfo, p[0])),
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.StringIsNullOrEmpty, Table,
		new() { Piped = PipedForm.FirstArgument, Category = FunctionCategory.String, HandlesNull = true });
}
