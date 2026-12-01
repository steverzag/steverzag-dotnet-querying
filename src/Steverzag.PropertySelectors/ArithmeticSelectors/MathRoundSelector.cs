using Steverzag.PropertySelectors.Registration;
using Steverzag.PropertySelectors.SelectorImplementations;

namespace Steverzag.PropertySelectors.ArithmeticSelectors;

[SelectorToken(SelectorDefaults.MathRound, Piped = PipedForm.FirstArgument, Category = FunctionCategory.Math)]
internal record MathRoundSelector<T> : FunctionPropertySelector<T>, IFunctionSignatures
{
	public MathRoundSelector() : base(SelectorDefaults.MathRound) { }
	public MathRoundSelector(List<PropertySelector> parameters) : base(SelectorDefaults.MathRound, parameters) { }
	public static IReadOnlyList<FunctionSignature> Signatures => MathRoundSelector.Table;
}

[SelectorToken(SelectorDefaults.MathRound, Piped = PipedForm.FirstArgument, Category = FunctionCategory.Math)]
internal record MathRoundSelector : FunctionPropertySelector, IFunctionSignatures
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([ArgumentConstraint.Numeric], (_, a) => Implementations.MathResultType(MethodInfos.MathRoundMethodInfo, a),
			p => target => target.CreateUnaryMathFunction(MethodInfos.MathRoundMethodInfo, p[0], matchOperandType: true)),
		new([ArgumentConstraint.Numeric, ArgumentConstraint.Integer], (_, a) => NullPropagation.LiftIfAnyNullable(Implementations.MathResultType(MethodInfos.MathRound_2_MethodInfo, a.Take(1)), a),
			p => target => target.CreateBinaryMathFunction(MethodInfos.MathRound_2_MethodInfo, p[0], p[1], matchOperandType: true)),
	];

	public MathRoundSelector() : base(SelectorDefaults.MathRound) { }
	public MathRoundSelector(List<PropertySelector> parameters) : base(SelectorDefaults.MathRound, parameters) { }
	public static IReadOnlyList<FunctionSignature> Signatures => Table;
}
