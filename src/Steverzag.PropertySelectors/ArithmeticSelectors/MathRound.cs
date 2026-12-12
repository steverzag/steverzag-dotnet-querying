using Steverzag.PropertySelectors.Registration;
using Steverzag.PropertySelectors.SelectorImplementations;

namespace Steverzag.PropertySelectors.ArithmeticSelectors;

internal static class MathRound
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([ArgumentConstraint.Numeric], (_, a) => Implementations.MathResultType(MethodInfos.MathRoundMethodInfo, a),
			p => target => NullPropagation.GuardAll([SelectorExpressions.ResolveArgument(target, p[0])],
				operands => Implementations.CreateUnaryMath(MethodInfos.MathRoundMethodInfo, operands[0], matchOperandType: true))),
		new([ArgumentConstraint.Numeric, ArgumentConstraint.Integer], (_, a) => NullPropagation.LiftIfAnyNullable(Implementations.MathResultType(MethodInfos.MathRound_2_MethodInfo, a.Take(1)), a),
			p => target => NullPropagation.GuardAll([SelectorExpressions.ResolveArgument(target, p[0]), SelectorExpressions.ResolveArgument(target, p[1])],
				operands => Implementations.CreateBinaryMath(MethodInfos.MathRound_2_MethodInfo, operands[0], operands[1], matchOperandType: true))),
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.MathRound, Table,
		new() { Piped = PipedForm.FirstArgument, Category = FunctionCategory.Math });
}
