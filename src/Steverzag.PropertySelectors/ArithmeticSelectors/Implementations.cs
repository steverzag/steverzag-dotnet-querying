using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;
using Steverzag.PropertySelectors.SelectorImplementations;

namespace Steverzag.PropertySelectors.ArithmeticSelectors
{
	internal static class Implementations
	{

		public static Expression CreateArithmeticOperationExpression<T>(this Expression? target, ArithmeticOperationSelector<T> selector)
			=> CreateArithmetic(target, selector);

		public static Expression CreateArithmeticOperationExpression(this Expression? target, ArithmeticOperationSelector selector)
			=> CreateArithmetic(target, selector);

		private static Expression CreateArithmetic(Expression? target, IArithmeticOperationSelector selector)
		{
			if (selector.Operator == ArithmeticOperator.Negation)
			{
				var operand = SelectorExpressions.CreateMemberAccess(target, selector.LeftExpression);
				ArithmeticUtils.RequireNumericOperands(selector, operand, null);
				var negated = ArithmeticUtils.NegationType(operand.Type) ?? throw BuildError(selector,
					$"'-' can't negate a ulong: '{selector.LeftExpression}' is {Metadata.TypeDisplay.Name(operand.Type)}. Cast it: '{selector.LeftExpression}|{SelectorDefaults.ToLong}()'.");
				return Expression.Negate(operand.Type == negated ? operand : Expression.Convert(operand, negated));
			}

			var left = SelectorExpressions.CreateMemberAccess(target, selector.LeftExpression);
			var right = SelectorExpressions.CreateMemberAccess(target, selector.RightExpression!);
			ArithmeticUtils.RequireNumericOperands(selector, left, right);

			left = AdaptLiteral(target, selector.LeftExpression, left, right.Type);
			right = AdaptLiteral(target, selector.RightExpression!, right, left.Type);

			var common = ArithmeticUtils.CommonNumericType([left.Type, right.Type], promoteAlike: true, refused: (_, _) => throw BuildError(selector,
				ArithmeticUtils.RefusedDetail($"'{ArithmeticOperationFormatter.Symbol(selector.Operator)}'", selector.LeftExpression.ToString(), left.Type, selector.RightExpression!.ToString(), right.Type)));
			left = left.Type == common ? left : Expression.Convert(left, common);
			right = right.Type == common ? right : Expression.Convert(right, common);

			return selector.Operator switch
			{
				ArithmeticOperator.Addition => Expression.Add(left, right),
				ArithmeticOperator.Subtraction => Expression.Subtract(left, right),
				ArithmeticOperator.Multiplication => Expression.Multiply(left, right),
				ArithmeticOperator.Division => ArithmeticUtils.GuardsDivision(selector.RightExpression!) ? DivideOrNull(left, right) : Expression.Divide(left, right),
				_ => throw new NotSupportedException($"Operator {selector.Operator}")
			};
		}

		private static Expression DivideOrNull(Expression left, Expression right)
		{
			var result = SelectorExpressions.LiftToNullable(left.Type);
			var zero = Expression.Constant(Convert.ChangeType(0, NullPropagation.Unwrap(right.Type), System.Globalization.CultureInfo.InvariantCulture), right.Type);
			return Expression.Condition(Expression.Equal(right, zero), Expression.Constant(null, result), Expression.Convert(Expression.Divide(left, right), result));
		}

		private static Expression AdaptLiteral(Expression? target, PropertySelector operand, Expression built, Type otherType)
		{
			if (ArithmeticUtils.NumericLiteral(operand) is not { } literal || !ArithmeticUtils.IsNumericType(otherType)
				|| ArithmeticUtils.TargetForLiteral(literal.Value.GetType(), otherType) is not { } type
				|| ArithmeticUtils.Fit(literal.Value, type) is not { } value)
				return built;
			return SelectorExpressions.CreateMemberAccess(target, literal.WithValue(value));
		}

		private static SelectorParseException BuildError(IArithmeticOperationSelector selector, string detail)
			=> new(detail, ArithmeticOperationFormatter.Format(selector), ArithmeticOperationFormatter.OperatorPosition(selector),
				selector.Operator == ArithmeticOperator.Negation ? "-" : ArithmeticOperationFormatter.Symbol(selector.Operator).ToString());

		private static readonly ConcurrentDictionary<(MethodInfo DoubleOverload, Type OperandType), MethodInfo> TypedMathMethods = new();

		private static readonly HashSet<MethodInfo> ExactDecimalOverloads =
		[
			MethodInfos.MathRoundMethodInfo,
			MethodInfos.MathRound_2_MethodInfo,
			MethodInfos.MathCeilingMethodInfo,
			MethodInfos.MathFloorMethodInfo,
			MethodInfos.MathTruncateMethodInfo,
		];

		public static MethodInfo ForOperandType(this MethodInfo doubleOverload, Type? operandType)
		{
			var underlying = operandType is null ? null : Nullable.GetUnderlyingType(operandType) ?? operandType;
			if (underlying is null || underlying == typeof(double)
				|| (underlying == typeof(decimal) && !ExactDecimalOverloads.Contains(doubleOverload)))
				return doubleOverload;

			return TypedMathMethods.GetOrAdd((doubleOverload, underlying), static key =>
			{
				var parameterTypes = key.DoubleOverload.GetParameters()
					.Select(p => p.ParameterType == typeof(double) ? key.OperandType : p.ParameterType)
					.ToArray();

				return typeof(Math).GetMethods().FirstOrDefault(m => m.Name == key.DoubleOverload.Name
						&& m.GetParameters().Select(p => p.ParameterType).SequenceEqual(parameterTypes))
					?? key.DoubleOverload;
			});
		}

		public static Type? MathResultType(MethodInfo doubleOverload, IEnumerable<Type?> operandTypes)
		{
			var types = operandTypes.ToList();

			return types.Count == 0 || types.Any(t => t is null)
				? null
				: NullPropagation.LiftIfAnyNullable(doubleOverload.ForOperandType(ArithmeticUtils.GetWiderNumericType(types)).ReturnType, types);
		}

		public static Type? MaxMinResultType(string function, IEnumerable<Type?> operandTypes)
		{
			var types = operandTypes.ToList();
			if (types.Count == 0 || types.Any(t => t is null))
				return null;

			var wider = MaxMinCommon(function, types!);
			var common = Nullable.GetUnderlyingType(wider) ?? wider;

			return types.All(t => Nullable.GetUnderlyingType(t!) is not null)
				? typeof(Nullable<>).MakeGenericType(common)
				: common;
		}

		private static Type MaxMinCommon(string function, IReadOnlyList<Type?> types)
			=> ArithmeticUtils.CommonNumericType([.. types.Select(t => t!)], (a, b) => ArithmeticUtils.PairDetail(function, a == 0 ? "the first value" : "the second value", types[a]!, b == 0 ? "the first value" : "the second value", types[b]!));

		public static Expression CreateMaxOrMin(this Expression? target, PropertySelector param1, PropertySelector param2, bool max)
		{
			var a = SelectorExpressions.ResolveArgument(target, param1);
			var b = SelectorExpressions.ResolveArgument(target, param2);

			if (!ArithmeticUtils.IsNumericType(a.Type) || !ArithmeticUtils.IsNumericType(b.Type))
				throw new InvalidOperationException($"Both parameters must be of numeric types for {(max ? "Max" : "Min")} arithmetic function.");

			var wider = MaxMinCommon(max ? SelectorDefaults.MathMax : SelectorDefaults.MathMin, [a.Type, b.Type]);
			var common = Nullable.GetUnderlyingType(wider) ?? wider;
			var nullableCommon = typeof(Nullable<>).MakeGenericType(common);

			var aNullable = Nullable.GetUnderlyingType(a.Type) is not null;
			var bNullable = Nullable.GetUnderlyingType(b.Type) is not null;

			a = ConvertTo(a, aNullable ? nullableCommon : common);
			b = ConvertTo(b, bNullable ? nullableCommon : common);

			var aValue = ConvertTo(a, common);
			var bValue = ConvertTo(b, common);

			var pick = Expression.Condition(
				max ? Expression.GreaterThanOrEqual(aValue, bValue) : Expression.LessThanOrEqual(aValue, bValue),
				aValue,
				bValue);

			return (aNullable, bNullable) switch
			{
				(true, true) => Expression.Condition(IsNull(a), b,
					Expression.Condition(IsNull(b), a, Expression.Convert(pick, nullableCommon))),
				(true, false) => Expression.Condition(IsNull(a), bValue, pick),
				(false, true) => Expression.Condition(IsNull(b), aValue, pick),
				_ => pick,
			};

			static Expression ConvertTo(Expression expression, Type type)
				=> expression.Type == type ? expression : Expression.Convert(expression, type);

			static Expression IsNull(Expression expression)
				=> Expression.Equal(expression, Expression.Constant(null, expression.Type));
		}

		public static Expression CreateUnaryMathFunction(this Expression? target, MethodInfo methodInfo, PropertySelector parameter, bool matchOperandType = false)
			=> NullPropagation.GuardAll([SelectorExpressions.ResolveArgument(target, parameter)], operands => CreateUnaryMath(methodInfo, operands[0], matchOperandType));

		internal static Expression CreateUnaryMath(MethodInfo methodInfo, Expression parameterExpr, bool matchOperandType)
		{

			if (!ArithmeticUtils.IsNumericType(parameterExpr.Type))
			{
				throw new InvalidOperationException($"Parameters must be of numeric type for {methodInfo.Name} arithmetic function.");
			}

			if (matchOperandType)
				methodInfo = methodInfo.ForOperandType(parameterExpr.Type);

			var parameters = methodInfo.GetParameters();

			if (parameters.Length != 1)
			{
				throw new InvalidOperationException($"Method {methodInfo.Name} must have exactly one parameters.");
			}

			var parameter1Type = parameters[0].ParameterType;

			if (parameterExpr.Type != parameter1Type)
			{
				parameterExpr = Expression.Convert(parameterExpr, parameter1Type);
			}

			return Expression.Call(methodInfo, parameterExpr);
		}

		public static Expression CreateBinaryMathFunction(this Expression? target, MethodInfo methodInfo, PropertySelector param1, PropertySelector param2, bool matchOperandType = false)
			=> NullPropagation.GuardAll(
				[SelectorExpressions.ResolveArgument(target, param1), SelectorExpressions.ResolveArgument(target, param2)],
				operands => CreateBinaryMath(methodInfo, operands[0], operands[1], matchOperandType));

		internal static Expression CreateBinaryMath(MethodInfo methodInfo, Expression paramExpr1, Expression paramExpr2, bool matchOperandType)
		{

			if (!ArithmeticUtils.IsNumericType(paramExpr1.Type) || !ArithmeticUtils.IsNumericType(paramExpr2.Type))
			{
				throw new InvalidOperationException($"Both parameters must be of numeric types for {methodInfo.Name} arithmetic function.");
			}

			if (matchOperandType)
			{
				var operandTypes = methodInfo.GetParameters()
					.Zip([paramExpr1.Type, paramExpr2.Type])
					.Where(pair => pair.First.ParameterType == typeof(double))
					.Select(pair => (Type?)pair.Second)
					.ToList();

				methodInfo = methodInfo.ForOperandType(ArithmeticUtils.GetWiderNumericType(operandTypes));
			}

			var parameters = methodInfo.GetParameters();

			if(parameters.Length != 2)
			{
				throw new InvalidOperationException($"Method {methodInfo.Name} must have exactly two parameters.");
			}

			var parameter1Type = parameters[0].ParameterType;
			var parameter2Type = parameters[1].ParameterType;

			if (paramExpr1.Type != parameter1Type)
			{
				paramExpr1 = Expression.Convert(paramExpr1, parameter1Type);
			}

			if (paramExpr2.Type != parameter2Type)
			{
				paramExpr2 = Expression.Convert(paramExpr2, parameter2Type);
			}

			return Expression.Call(methodInfo, paramExpr1, paramExpr2);
		}
	}
}
