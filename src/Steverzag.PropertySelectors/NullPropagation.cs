using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;

namespace Steverzag.PropertySelectors
{
	internal static class NullPropagation
	{
		private static readonly ConcurrentDictionary<PropertyInfo, bool> AnnotatedNullable = new();

		[ThreadStatic]
		private static Func<Type, PropertyInfo, bool>? _hint;

		internal static Func<Type, PropertyInfo, bool>? Hint => _hint;

		internal static T UsingHint<T>(Func<Type, PropertyInfo, bool>? hint, Func<T> action)
		{
			var previous = _hint;
			_hint = hint;
			try
			{
				return action();
			}
			finally
			{
				_hint = previous;
			}
		}

		private static readonly HashSet<string> ElementMethods =
		[
			nameof(Enumerable.FirstOrDefault), nameof(Enumerable.LastOrDefault), nameof(Enumerable.ElementAtOrDefault),
		];

		internal static bool IsNullableValue(Type type) => TypeLookups.NullableUnderlying(type) is not null;

		internal static Type Unwrap(Type type) => TypeLookups.NullableUnderlying(type) ?? type;

		internal static bool IsCollection(Type type)
			=> type != typeof(string) && SelectorExpressions.TryGetEnumerableElementType(type, out var element) && element is not null;

		internal static bool IsAnnotatedNullable(PropertyInfo property, Type? owner)
			=> IsAnnotatedNullable(property)
				|| (owner is not null && _hint is { } hint && !property.PropertyType.IsValueType && !IsCollection(property.PropertyType) && hint(owner, property));

		internal static bool IsAnnotatedNullable(PropertyInfo property)
			=> property is SelectorMemberProperty member ? member.MayBeNull
				: !property.PropertyType.IsValueType
				&& AnnotatedNullable.GetOrAdd(property, static p => new NullabilityInfoContext().Create(p).ReadState == NullabilityState.Nullable);

		internal static bool Propagates(Type type, bool mayBeNull)
			=> !IsCollection(type) && (IsNullableValue(type) || (mayBeNull && !type.IsValueType));

		internal static bool CanBeNull(Expression expression)
		{
			if (expression.Type.IsValueType)
				return IsNullableValue(expression.Type);

			return expression switch
			{
				ConstantExpression constant => constant.Value is null,
				ConditionalExpression conditional => IsNullConstant(conditional.IfTrue) || IsNullConstant(conditional.IfFalse),
				MemberExpression { Member: PropertyInfo property } member => IsAnnotatedNullable(property, member.Expression?.Type),
				MethodCallExpression call => ElementMethods.Contains(call.Method.Name),
				_ => false,
			};
		}

		internal static Expression Guard(Expression input, Func<Expression, Expression> build)
		{
			var inner = build(IsNullableValue(input.Type) ? Expression.Property(input, nameof(Nullable<int>.Value)) : input);
			if (IsCollection(inner.Type))
				return inner;

			var lifted = SelectorExpressions.LiftToNullable(inner.Type);
			return Expression.Condition(
				Expression.Equal(input, Expression.Constant(null, input.Type)),
				Expression.Constant(null, lifted),
				inner.Type == lifted ? inner : Expression.Convert(inner, lifted));
		}

		internal static Expression GuardAll(IReadOnlyList<Expression> inputs, Func<IReadOnlyList<Expression>, Expression> build)
		{
			var nullable = inputs.Where(input => IsNullableValue(input.Type)).ToList();
			if (nullable.Count == 0)
				return build(inputs);

			var inner = build([.. inputs.Select(input => IsNullableValue(input.Type) ? Expression.Property(input, nameof(Nullable<int>.Value)) : input)]);
			var lifted = SelectorExpressions.LiftToNullable(inner.Type);
			var anyNull = nullable.Select(input => (Expression)Expression.Equal(input, Expression.Constant(null, input.Type))).Aggregate(Expression.OrElse);

			return Expression.Condition(anyNull, Expression.Constant(null, lifted), inner.Type == lifted ? inner : Expression.Convert(inner, lifted));
		}

		internal static Type? LiftIfAnyNullable(Type? result, IEnumerable<Type?> inputs)
			=> result is { IsValueType: true } && inputs.Any(input => input is not null && IsNullableValue(input))
				? SelectorExpressions.LiftToNullable(result)
				: result;

		private static bool IsNullConstant(Expression expression) => expression is ConstantExpression { Value: null };
	}
}
