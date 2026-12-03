using Steverzag.PropertySelectors.Registration;
using Steverzag.PropertySelectors.SelectorImplementations;

namespace Steverzag.PropertySelectors.ArithmeticSelectors;

internal static class MathExp
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([ArgumentConstraint.Numeric], ResultTypes.FixedLiftedByArguments(typeof(double)),
			p => target => target.CreateUnaryMathFunction(MethodInfos.MathExpMethodInfo, p[0])),
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.MathExp, Table,
		new() { Piped = PipedForm.FirstArgument, Category = FunctionCategory.Math });
}
