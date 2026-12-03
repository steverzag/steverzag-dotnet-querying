using Steverzag.PropertySelectors.Registration;
using Steverzag.PropertySelectors.SelectorImplementations;

namespace Steverzag.PropertySelectors.ArithmeticSelectors;

internal static class MathPow
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([ArgumentConstraint.Numeric, ArgumentConstraint.Numeric], ResultTypes.FixedLiftedByArguments(typeof(double)),
			p => target => target.CreateBinaryMathFunction(MethodInfos.MathPowerMethodInfo, p[0], p[1])),
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.MathPower, Table,
		new() { Piped = PipedForm.FirstArgument, Category = FunctionCategory.Math });
}
