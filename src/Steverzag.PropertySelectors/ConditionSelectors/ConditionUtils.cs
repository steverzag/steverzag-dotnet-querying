using Steverzag.PropertySelectors.ArithmeticSelectors;
using Steverzag.PropertySelectors.MetaData;
using Steverzag.PropertySelectors.ValueSelectors;

namespace Steverzag.PropertySelectors.ConditionSelectors
{
	internal static class ConditionUtils
	{
		internal const string NullKeyword = "null";
		internal const string NullOutsideEqualityDetail = "'null' can only be compared with '==' or '!='.";
		internal const string ChainedComparisonDetail = "Comparisons can't be chained: join them with '&&', as in 'a < b && b < c', or group one in parentheses.";

		private static readonly HashSet<Type> OrderedTypes = [typeof(DateTime), typeof(DateOnly), typeof(TimeOnly), typeof(DateTimeOffset), typeof(TimeSpan)];
		private static readonly HashSet<Type> EqualityOnlyTypes = [typeof(string), typeof(bool), typeof(Guid)];

		internal static (bool Equality, bool Ordering) ComparisonsOn(Type type)
		{
			if (NullPropagation.IsCollection(type))
				return (false, false);

			var underlying = Nullable.GetUnderlyingType(type) ?? type;
			if (underlying.IsEnum || OrderedTypes.Contains(underlying) || ArithmeticUtils.IsNumericType(underlying))
				return (true, true);

			return (EqualityOnlyTypes.Contains(underlying) || !underlying.IsValueType, false);
		}

		internal static bool IsComparison(ConditionOperator op) => op <= ConditionOperator.GreaterOrEqual;

		internal static bool IsEquality(ConditionOperator op) => op is ConditionOperator.Equal or ConditionOperator.NotEqual;

		internal static string Symbol(ConditionOperator op) => op switch
		{
			ConditionOperator.Equal => "==",
			ConditionOperator.NotEqual => "!=",
			ConditionOperator.Less => "<",
			ConditionOperator.Greater => ">",
			ConditionOperator.LessOrEqual => "<=",
			ConditionOperator.GreaterOrEqual => ">=",
			ConditionOperator.And => "&&",
			ConditionOperator.Or => "||",
			ConditionOperator.Not => "!",
			_ => throw new NotSupportedException($"Operator {op}")
		};

		internal static string? Check(ConditionOperator op, PropertySelector left, Type? leftType, PropertySelector? right, Type? rightType)
		{
			if (op == ConditionOperator.Not)
				return CheckLogical(op, left, leftType);

			if (op is ConditionOperator.And or ConditionOperator.Or)
				return CheckLogical(op, left, leftType) ?? CheckLogical(op, right!, rightType);

			return CheckComparison(op, left, leftType, right!, rightType);
		}

		internal static string? CheckArithmeticOperand(PropertySelector operand)
			=> operand is INullLiteralSelector ? NullOutsideEqualityDetail : null;

		private static string? CheckLogical(ConditionOperator op, PropertySelector operand, Type? type)
		{
			if (operand is INullLiteralSelector)
				return NullOutsideEqualityDetail;

			if (type is null || type == typeof(bool))
				return null;

			var text = OperandText(operand);
			var needs = op == ConditionOperator.Not ? "a bool operand" : "bool operands";

			if (type == typeof(bool?))
				return $"'{Symbol(op)}' needs {needs}, and '{text}' is bool?. Write '{text} == true' (null counts as false) or '{text} != false' (null counts as true).";

			return $"'{Symbol(op)}' needs {needs}: '{text}' is {TypeDisplay.Name(type)}.";
		}

		private static string? CheckComparison(ConditionOperator op, PropertySelector left, Type? leftType, PropertySelector right, Type? rightType)
		{
			var leftIsNull = left is INullLiteralSelector;
			var rightIsNull = right is INullLiteralSelector;

			if (leftIsNull || rightIsNull)
			{
				if (!IsEquality(op))
					return NullOutsideEqualityDetail;
				if (leftIsNull && rightIsNull)
					return "'null' is compared with 'null': one side must be a value.";

				var (other, otherType) = leftIsNull ? (right, rightType) : (left, leftType);
				return otherType is { IsValueType: true } && Nullable.GetUnderlyingType(otherType) is null
					? $"'{OperandText(other)}' is {TypeDisplay.Name(otherType)}, which is never null."
					: null;
			}

			if (EnumNameOperand(left, leftType, right, rightType) is { } named)
				return TryParseEnumName(named.EnumType, named.Name, out _)
					? null
					: $"'{named.Name}' is not a member of {TypeDisplay.Name(named.EnumType)}. Member names are case-sensitive.";

			if (leftType is null || rightType is null)
				return null;

			var symbol = Symbol(op);
			var leftUnderlying = Nullable.GetUnderlyingType(leftType) ?? leftType;
			var rightUnderlying = Nullable.GetUnderlyingType(rightType) ?? rightType;

			if (!leftUnderlying.IsEnum && !rightUnderlying.IsEnum
				&& ArithmeticUtils.IsNumericType(leftUnderlying) && ArithmeticUtils.IsNumericType(rightUnderlying))
				return null;

			if (leftUnderlying == rightUnderlying)
			{
				if (OrderedTypes.Contains(leftUnderlying) || leftUnderlying.IsEnum || IsEquality(op) && EqualityOnlyTypes.Contains(leftUnderlying))
					return null;

				if (leftUnderlying == typeof(string))
					return $"'{symbol}' doesn't order strings: write '{SelectorDefaults.StringCompare}({OperandText(left)}, {OperandText(right)}) {symbol} 0'.";

				if (EqualityOnlyTypes.Contains(leftUnderlying))
					return $"'{symbol}' doesn't apply to {TypeDisplay.Name(leftUnderlying)}: only '==' and '!=' do.";

				return $"'{symbol}' can't compare {TypeDisplay.Name(leftUnderlying)} values: '{OperandText(left)}' and '{OperandText(right)}'.";
			}

			return $"'{symbol}' can't compare '{OperandText(left)}' ({TypeDisplay.Name(leftType)}) with '{OperandText(right)}' ({TypeDisplay.Name(rightType)}).";
		}

		internal static (Type EnumType, string Name, bool LiteralOnLeft)? EnumNameOperand(PropertySelector left, Type? leftType, PropertySelector right, Type? rightType)
		{
			if (EnumType(leftType) is { } leftEnum && StringLiteral(right) is { } rightName)
				return (leftEnum, rightName, false);

			if (EnumType(rightType) is { } rightEnum && StringLiteral(left) is { } leftName)
				return (rightEnum, leftName, true);

			return null;
		}

		private static Type? EnumType(Type? type)
			=> type is null ? null : (Nullable.GetUnderlyingType(type) ?? type) is { IsEnum: true } underlying ? underlying : null;

		private static string? StringLiteral(PropertySelector selector)
			=> selector is ILiteralSelector { Value: string text } && selector.ChildSelector is null ? text : null;

		internal static bool TryParseEnumName(Type enumType, string text, out object value)
		{
			value = null!;
			var names = text.Split(',', StringSplitOptions.TrimEntries);
			if (names.Length > 1 && !enumType.IsDefined(typeof(FlagsAttribute), inherit: false))
				return false;

			var declared = Enum.GetNames(enumType);
			if (!names.All(name => declared.Contains(name, StringComparer.Ordinal)))
				return false;

			value = Enum.Parse(enumType, text, ignoreCase: false);
			return true;
		}

		internal static string OperandText(PropertySelector operand)
			=> OperatorPrecedence.Of(operand) is not null ? $"({operand})" : operand.ToString();
	}

	internal static class OperatorPrecedence
	{
		internal const int Unary = 7;
		internal const int Relational = 4;

		internal static int? Of(PropertySelector selector) => selector.ChildSelector is not null ? null : selector switch
		{
			IConditionSelector condition => Of(condition.Operator),
			IArithmeticOperationSelector arithmetic => Of(arithmetic.Operator),
			_ => null
		};

		internal static int Of(ConditionOperator op) => op switch
		{
			ConditionOperator.Or => 1,
			ConditionOperator.And => 2,
			ConditionOperator.Equal or ConditionOperator.NotEqual => 3,
			ConditionOperator.Not => Unary,
			_ => Relational
		};

		internal static int Of(ArithmeticOperator op) => op switch
		{
			ArithmeticOperator.Addition or ArithmeticOperator.Subtraction => 5,
			ArithmeticOperator.Multiplication or ArithmeticOperator.Division => 6,
			_ => Unary
		};
	}

	internal static class ConditionFormatter
	{
		internal static string FormatSegment(IConditionSelector condition, PropertySelector? child)
			=> child is null ? Format(condition) : $"({Format(condition)})";

		internal static string Format(IConditionSelector condition)
		{
			var precedence = OperatorPrecedence.Of(condition.Operator);

			if (condition.Operator == ConditionOperator.Not)
				return "!" + FormatOperand(condition.LeftExpression, inner => inner < OperatorPrecedence.Unary);

			return $"{FormatLeft(condition)} {ConditionUtils.Symbol(condition.Operator)} {FormatOperand(condition.RightExpression!, Wrap(condition.Operator, precedence, isRight: true))}";
		}

		internal static int OperatorPosition(IConditionSelector condition)
			=> condition.Operator == ConditionOperator.Not ? 0 : FormatLeft(condition).Length + 1;

		private static string FormatLeft(IConditionSelector condition)
			=> FormatOperand(condition.LeftExpression, Wrap(condition.Operator, OperatorPrecedence.Of(condition.Operator), isRight: false));

		private static Func<int, bool> Wrap(ConditionOperator op, int precedence, bool isRight)
			=> ConditionUtils.IsComparison(op)
				? inner => inner <= OperatorPrecedence.Relational
				: inner => inner < precedence || (isRight && inner == precedence);

		private static string FormatOperand(PropertySelector operand, Func<int, bool> wrap)
		{
			var text = operand.ToString();
			return OperatorPrecedence.Of(operand) is { } inner && wrap(inner) ? $"({text})" : text;
		}
	}
}
