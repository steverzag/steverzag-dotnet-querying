using Steverzag.PropertySelectors.Registration;
using Steverzag.PropertySelectors.SelectorImplementations;

namespace Steverzag.PropertySelectors.ArithmeticSelectors;

internal static class MathRound
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([ArgumentConstraint.Numeric], (_, a) => Implementations.MathResultType(MethodInfos.MathRoundMethodInfo, a),
			p => target => target.CreateUnaryMathFunction(MethodInfos.MathRoundMethodInfo, p[0], matchOperandType: true)),
		new([ArgumentConstraint.Numeric, ArgumentConstraint.Integer], (_, a) => NullPropagation.LiftIfAnyNullable(Implementations.MathResultType(MethodInfos.MathRound_2_MethodInfo, a.Take(1)), a),
			p => target => target.CreateBinaryMathFunction(MethodInfos.MathRound_2_MethodInfo, p[0], p[1], matchOperandType: true)),
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.MathRound, Table,
		new() { Piped = PipedForm.FirstArgument, Category = FunctionCategory.Math });
}
