using Steverzag.PropertySelectors.ArithmeticSelectors;
using Steverzag.PropertySelectors.ValueSelectors;
using System.Linq.Expressions;

namespace Steverzag.PropertySelectors.ConditionSelectors
{
	internal static class Implementations
	{
		public static Expression CreateConditionExpression(Expression? target, IConditionSelector condition)
		{
			var leftSelector = condition.LeftExpression;
			var rightSelector = condition.RightExpression;

			if (condition.Operator == ConditionOperator.Not)
			{
				var operand = SelectorExpressions.CreateMemberAccess(target, leftSelector);
				Require(condition, operand.Type, null);
				return Expression.Not(operand);
			}

			if (condition.Operator is ConditionOperator.And or ConditionOperator.Or)
			{
				var leftLogical = SelectorExpressions.CreateMemberAccess(target, leftSelector);
				var rightLogical = SelectorExpressions.CreateMemberAccess(target, rightSelector!);
				Require(condition, leftLogical.Type, rightLogical.Type);
				return condition.Operator == ConditionOperator.And
					? Expression.AndAlso(leftLogical, rightLogical)
					: Expression.OrElse(leftLogical, rightLogical);
			}

			if (leftSelector is INullLiteralSelector || rightSelector is INullLiteralSelector)
				return CompareWithNull(target, condition);

			var left = SelectorExpressions.CreateMemberAccess(target, leftSelector);
			var right = SelectorExpressions.CreateMemberAccess(target, rightSelector!);
			Require(condition, left.Type, right.Type);

			return BuildComparison(condition.Operator, leftSelector, left, rightSelector!, right);
		}

		internal static Expression BuildComparison(ConditionOperator op, PropertySelector leftSelector, Expression left, PropertySelector rightSelector, Expression right)
		{
			if (ConditionUtils.EnumNameOperand(leftSelector, left.Type, rightSelector, right.Type) is { } named)
			{
				ConditionUtils.TryParseEnumName(named.EnumType, named.Name, out var value);
				var enumSide = named.LiteralOnLeft ? right : left;
				Expression parameter = ParameterValue.Create(value, named.EnumType);
				if (parameter.Type != enumSide.Type)
					parameter = Expression.Convert(parameter, enumSide.Type);

				if (named.LiteralOnLeft)
					left = parameter;
				else
					right = parameter;
			}

			(left, right) = Unify(left, right, ConditionUtils.IsEquality(op));
			return Compare(op, left, right);
		}

		private static Expression CompareWithNull(Expression? target, IConditionSelector condition)
		{
			var leftIsNull = condition.LeftExpression is INullLiteralSelector;
			var otherSelector = leftIsNull ? condition.RightExpression! : condition.LeftExpression;

			if (leftIsNull && otherSelector is INullLiteralSelector)
				Require(condition, null, null);

			var other = SelectorExpressions.CreateMemberAccess(target, otherSelector);
			Require(condition, leftIsNull ? null : other.Type, leftIsNull ? other.Type : null);

			var nullConstant = Expression.Constant(null, other.Type);
			return leftIsNull ? Compare(condition.Operator, nullConstant, other) : Compare(condition.Operator, other, nullConstant);
		}

		private static (Expression Left, Expression Right) Unify(Expression left, Expression right, bool equality)
		{
			var leftUnderlying = Nullable.GetUnderlyingType(left.Type) ?? left.Type;
			var rightUnderlying = Nullable.GetUnderlyingType(right.Type) ?? right.Type;

			if (leftUnderlying != rightUnderlying && ArithmeticUtils.IsNumericType(leftUnderlying) && ArithmeticUtils.IsNumericType(rightUnderlying))
			{
				var wider = ArithmeticUtils.GetWiderNumericType(left.Type, right.Type);
				return (ConvertTo(left, wider), ConvertTo(right, wider));
			}

			var anyNullable = left.Type != leftUnderlying || right.Type != rightUnderlying;
			var common = anyNullable && leftUnderlying.IsValueType ? typeof(Nullable<>).MakeGenericType(leftUnderlying) : left.Type;
			left = ConvertTo(left, common);
			right = ConvertTo(right, common);

			if (leftUnderlying.IsEnum && !equality)
			{
				var integral = Enum.GetUnderlyingType(leftUnderlying);
				var target = anyNullable ? typeof(Nullable<>).MakeGenericType(integral) : integral;
				return (Expression.Convert(left, target), Expression.Convert(right, target));
			}

			return (left, right);
		}

		private static Expression ConvertTo(Expression expression, Type type)
			=> expression.Type == type ? expression : Expression.Convert(expression, type);

		private static Expression Compare(ConditionOperator op, Expression left, Expression right) => op switch
		{
			ConditionOperator.Equal => Expression.Equal(left, right),
			ConditionOperator.NotEqual => Expression.NotEqual(left, right),
			ConditionOperator.Less => Expression.LessThan(left, right),
			ConditionOperator.Greater => Expression.GreaterThan(left, right),
			ConditionOperator.LessOrEqual => Expression.LessThanOrEqual(left, right),
			ConditionOperator.GreaterOrEqual => Expression.GreaterThanOrEqual(left, right),
			_ => throw new NotSupportedException($"Operator {op}")
		};

		private static void Require(IConditionSelector condition, Type? leftType, Type? rightType)
		{
			if (ConditionUtils.Check(condition.Operator, condition.LeftExpression, leftType, condition.RightExpression, rightType) is not { } detail)
				return;

			throw new SelectorParseException(
				detail,
				ConditionFormatter.Format(condition),
				ConditionFormatter.OperatorPosition(condition),
				ConditionUtils.Symbol(condition.Operator));
		}
	}
}
