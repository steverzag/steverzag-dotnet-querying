using System.Globalization;
using System.Linq.Expressions;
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
			BindToDigits),
	];

	private const int MaxDecimalDigits = 28;
	private const int MaxDoubleDigits = 15;

	private static Func<Expression?, Expression> BindToDigits(IReadOnlyList<PropertySelector> arguments)
	{
		if (arguments[0].Type is { } known && DigitsError(arguments, known) is { } error)
			throw new InvalidOperationException(error);

		return target =>
		{
			var value = SelectorExpressions.ResolveArgument(target, arguments[0]);
			if (DigitsError(arguments, value.Type) is { } late)
				throw SignatureResolver.BuildError(SelectorDefaults.MathRound, arguments, new InvalidOperationException(late));
			return NullPropagation.GuardAll([value, SelectorExpressions.ResolveArgument(target, arguments[1])],
				operands => Implementations.CreateBinaryMath(MethodInfos.MathRound_2_MethodInfo, operands[0], operands[1], matchOperandType: true));
		};
	}

	private static string? DigitsError(IReadOnlyList<PropertySelector> arguments, Type valueType)
	{
		if (ArithmeticUtils.NumericLiteral(arguments[1]) is not { } digits)
			return null;

		var isDecimal = NullPropagation.Unwrap(valueType) == typeof(decimal);
		var max = isDecimal ? MaxDecimalDigits : MaxDoubleDigits;
		return Convert.ToInt64(digits.Value, CultureInfo.InvariantCulture) is var count && count >= 0 && count <= max
			? null
			: $"{SelectorDefaults.MathRound}: the digits ('{arguments[1]}') must be from 0 to {max} for a {(isDecimal ? "decimal" : "double")}: '{SignatureResolver.Written(SelectorDefaults.MathRound, arguments)}'.";
	}

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.MathRound, Table,
		new() { Piped = PipedForm.FirstArgument, Category = FunctionCategory.Math });
}
