using System.Linq.Expressions;

namespace Steverzag.PropertySelectors.ValueSelectors
{
	internal sealed class ParameterValue<T>(T value)
	{
		public T Value { get; } = value;
	}

	internal static class ParameterValue
	{
		internal static Expression Create(object? value, Type type)
		{
			var holder = Activator.CreateInstance(typeof(ParameterValue<>).MakeGenericType(type), [value])!;
			return Expression.Property(Expression.Constant(holder), nameof(ParameterValue<object>.Value));
		}
	}
}
