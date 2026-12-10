using System.Linq.Expressions;
using Steverzag.PropertySelectors.ArithmeticSelectors;
using Steverzag.PropertySelectors.ConditionSelectors;
using Steverzag.PropertySelectors.Metadata;
using Steverzag.PropertySelectors.ValueSelectors;

namespace Steverzag.PropertySelectors.ConditionalSelectors
{
	internal static class Implementations
	{
		private readonly record struct Value(string Role, PropertySelector? Selector, Type? Type);

		public static Type? IfResultType(IReadOnlyList<Type?> types) => TryUnify(IfValues(null, types), HasIfElse(types.Count));

		public static Type? SwitchResultType(IReadOnlyList<Type?> types) => TryUnify(SwitchValues(null, types), HasSwitchElse(types.Count));

		public static Func<Expression?, Expression> BindIf(IReadOnlyList<PropertySelector> arguments)
		{
			ValidateIf(arguments, [.. arguments.Select(a => a.Type)]);

			return target => Building(SelectorDefaults.If, arguments, () =>
			{
				var built = arguments.Select(a => SelectorExpressions.ResolveArgument(target, a)).ToList();
				var resultType = ValidateIf(arguments, [.. built.Select(b => b.Type)])!;

				var pairs = built.Count / 2;
				var result = HasIfElse(built.Count) ? ConvertIfNeeded(built[^1], resultType) : Expression.Constant(null, resultType);
				for (var i = pairs - 1; i >= 0; i--)
					result = Expression.Condition(built[2 * i], ConvertIfNeeded(built[2 * i + 1], resultType), result);

				return result;
			});
		}

		public static Func<Expression?, Expression> BindSwitch(IReadOnlyList<PropertySelector> arguments)
		{
			ValidateSwitch(arguments, [.. arguments.Select(a => a.Type)]);

			return target => Building(SelectorDefaults.Switch, arguments, () =>
			{
				var built = new Expression[arguments.Count];
				for (var i = 0; i < arguments.Count; i++)
					built[i] = IsSwitchMatch(i, arguments.Count) && arguments[i] is ILiteralSelector { Value: var value } && arguments[i].ChildSelector is null
						? ParameterValue.Create(value, value.GetType())
						: SelectorExpressions.ResolveArgument(target, arguments[i]);

				var resultType = ValidateSwitch(arguments, [.. built.Select(b => b.Type)])!;

				var subject = built[0];
				var pairs = (arguments.Count - 1) / 2;
				var result = HasSwitchElse(arguments.Count) ? ConvertIfNeeded(built[^1], resultType) : Expression.Constant(null, resultType);
				for (var i = pairs - 1; i >= 0; i--)
				{
					var match = 2 * i + 1;
					var test = ConditionSelectors.Implementations.BuildComparison(ConditionOperator.Equal, arguments[0], subject, arguments[match], built[match]);
					result = Expression.Condition(test, ConvertIfNeeded(built[match + 1], resultType), result);
				}

				return result;
			});
		}

		private static Type? ValidateIf(IReadOnlyList<PropertySelector> arguments, IReadOnlyList<Type?> types)
		{
			for (var i = 0; i < types.Count / 2; i++)
				CheckCondition(i, arguments[2 * i], types[2 * i]);

			return Unify(SelectorDefaults.If, IfValues(arguments, types), HasIfElse(types.Count));
		}

		private static Type? ValidateSwitch(IReadOnlyList<PropertySelector> arguments, IReadOnlyList<Type?> types)
		{
			var subject = arguments[0] is PipedValueSelector piped ? (PropertySelector)piped.PipedText : arguments[0];
			for (var i = 0; i < (types.Count - 1) / 2; i++)
			{
				var match = 2 * i + 1;
				if (ConditionUtils.Check(ConditionOperator.Equal, subject, types[0], arguments[match], types[match]) is { } detail)
					throw new InvalidOperationException($"{SelectorDefaults.Switch}: match {i + 1} ('{Text(arguments[match])}') doesn't fit. {detail}");
			}

			return Unify(SelectorDefaults.Switch, SwitchValues(arguments, types), HasSwitchElse(types.Count));
		}

		private static Expression Building(string function, IReadOnlyList<PropertySelector> arguments, Func<Expression> build)
		{
			try
			{
				return build();
			}
			catch (InvalidOperationException e)
			{
				throw SignatureResolver.BuildError(function, arguments, e);
			}
		}

		internal static IEnumerable<int> IfValueIndexes(int count)
			=> Enumerable.Range(0, count / 2).Select(i => 2 * i + 1).Concat(HasIfElse(count) ? [count - 1] : []);

		internal static IEnumerable<int> SwitchValueIndexes(int count)
			=> Enumerable.Range(0, (count - 1) / 2).Select(i => 2 * i + 2).Concat(HasSwitchElse(count) ? [count - 1] : []);

		private static bool HasIfElse(int count) => count % 2 == 1;

		private static bool HasSwitchElse(int count) => (count - 1) % 2 == 1;

		private static bool IsSwitchMatch(int index, int count) => index % 2 == 1 && !(HasSwitchElse(count) && index == count - 1);

		private static List<Value> IfValues(IReadOnlyList<PropertySelector>? arguments, IReadOnlyList<Type?> types)
		{
			var values = new List<Value>();
			for (var i = 0; i < types.Count / 2; i++)
				values.Add(new($"the value for condition {i + 1}", arguments?[2 * i + 1], types[2 * i + 1]));
			if (HasIfElse(types.Count))
				values.Add(new("the else value", arguments?[^1], types[^1]));
			return values;
		}

		private static List<Value> SwitchValues(IReadOnlyList<PropertySelector>? arguments, IReadOnlyList<Type?> types)
		{
			var values = new List<Value>();
			for (var i = 0; i < (types.Count - 1) / 2; i++)
				values.Add(new($"the value for match {i + 1}", arguments?[2 * i + 2], types[2 * i + 2]));
			if (HasSwitchElse(types.Count))
				values.Add(new("the else value", arguments?[^1], types[^1]));
			return values;
		}

		private static void CheckCondition(int index, PropertySelector argument, Type? type)
		{
			if (type is null || type == typeof(bool))
				return;

			var role = $"condition {index + 1} ('{Text(argument)}')";
			if (type == typeof(bool?))
				throw new InvalidOperationException(
					$"{SelectorDefaults.If}: {role} is bool?, and a condition must be bool. Write '{Text(argument)} == true' (null counts as false) or '{Text(argument)} != false' (null counts as true).");

			throw new InvalidOperationException($"{SelectorDefaults.If}: {role} must be a bool, not {TypeNames.WithArticle(type)}.");
		}

		private static Type? TryUnify(List<Value> values, bool hasElse)
		{
			try
			{
				return Unify(string.Empty, values, hasElse);
			}
			catch (InvalidOperationException)
			{
				return null;
			}
		}

		private static Type? Unify(string function, List<Value> values, bool hasElse)
		{
			foreach (var value in values)
			{
				if (value.Type is not null && NullPropagation.IsCollection(value.Type))
					throw new InvalidOperationException(
						$"{function}: {Describe(value)} is a {TypeDisplay.Name(value.Type)}; a collection can't be a result.");
			}

			if (values.Any(v => v.Type is null))
				return null;

			var underlying = values.Select(v => Nullable.GetUnderlyingType(v.Type!) ?? v.Type!).ToList();

			Type unified;
			if (underlying.All(t => !t.IsEnum && ArithmeticUtils.IsNumericType(t)))
			{
				unified = ArithmeticUtils.CommonNumericType(underlying, (a, b) => ArithmeticUtils.PairDetail(function, Describe(values[a]), underlying[a], Describe(values[b]), underlying[b]));
			}
			else
			{
				unified = underlying[0];
				var mismatch = underlying.FindIndex(t => t != unified);
				if (mismatch >= 0)
					throw new InvalidOperationException(
						$"{function}: {Describe(values[mismatch])} is {TypeNames.WithArticle(underlying[mismatch])}, which doesn't match {Describe(values[0])}, {TypeNames.WithArticle(unified)}. The values must all have one type, or all be numbers.");
			}

			var nullable = !hasElse || values.Any(v => Nullable.GetUnderlyingType(v.Type!) is not null);
			return unified.IsValueType && nullable ? typeof(Nullable<>).MakeGenericType(unified) : unified;
		}

		private static string Describe(Value value) => value.Selector is null ? value.Role : $"{value.Role} ('{Text(value.Selector)}')";

		private static string Text(PropertySelector selector) => selector is PipedValueSelector piped ? piped.PipedText : selector.ToString();

		private static Expression ConvertIfNeeded(Expression expression, Type type)
			=> expression.Type == type ? expression : Expression.Convert(expression, type);
	}
}
