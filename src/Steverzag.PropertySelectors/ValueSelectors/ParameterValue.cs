using System.Linq.Expressions;

namespace Steverzag.PropertySelectors.ValueSelectors
{
	internal interface IParameterValue
	{
		object? Boxed { get; }
	}

	internal sealed class ParameterValue<T>(T value) : IParameterValue
	{
		public T Value { get; } = value;

		object? IParameterValue.Boxed => Value;
	}

	internal static class ParameterValue
	{
		[ThreadStatic]
		private static IReadOnlySet<Type>? _inlined;

		internal static IReadOnlySet<Type>? Inlined => _inlined;

		internal static T Using<T>(IReadOnlySet<Type>? inlined, Func<T> action)
		{
			if (inlined == _inlined)
				return action();

			var previous = _inlined;
			_inlined = inlined;
			try
			{
				return action();
			}
			finally
			{
				_inlined = previous;
			}
		}

		private static bool IsInlined(Type type) => _inlined is { } inlined && inlined.Contains(Nullable.GetUnderlyingType(type) ?? type);

		internal static Expression Create(object? value, Type type)
		{
			if (IsInlined(type))
				return Expression.Constant(value, type);

			var holder = Activator.CreateInstance(typeof(ParameterValue<>).MakeGenericType(type), [value])!;
			return Expression.Property(Expression.Constant(holder), nameof(ParameterValue<object>.Value));
		}

		internal static Expression ConvertTo(Expression expression, Type type)
		{
			if (expression.Type == type)
				return expression;
			if (IsInlined(type) && (Nullable.GetUnderlyingType(type) ?? type) == typeof(decimal)
				&& expression is MemberExpression { Expression: ConstantExpression { Value: IParameterValue holder } }
				&& Decimal(holder.Boxed) is var (fits, value) && fits)
			{
				return Expression.Constant(value, type);
			}
			return Expression.Convert(expression, type);
		}

		private static (bool Fits, decimal? Value) Decimal(object? value)
		{
			try
			{
				return (true, value is null ? null : Convert.ToDecimal(value, System.Globalization.CultureInfo.InvariantCulture));
			}
			catch (OverflowException)
			{
				return (false, null);
			}
		}
	}
}
