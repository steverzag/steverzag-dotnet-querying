using System.Linq.Expressions;
using System.Reflection;
using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors.ConversionSelectors;

internal static class Casts
{
	private static readonly ArgumentConstraint IntegerOrDecimalOrBool = ArgumentConstraint.Family("an integer, a decimal or a boolean",
		type => type == typeof(decimal) || type == typeof(bool) || ArgumentConstraint.Integer.Accepts(type));

	private static readonly MethodInfo TruncateDouble = typeof(Math).GetMethod(nameof(Math.Truncate), [typeof(double)])!;
	private static readonly MethodInfo TruncateDecimal = typeof(Math).GetMethod(nameof(Math.Truncate), [typeof(decimal)])!;

	internal static readonly BuiltInFunction ToInt = Number(SelectorDefaults.ToInt, typeof(int), ArgumentConstraint.Numeric, Whole);
	internal static readonly BuiltInFunction ToLong = Number(SelectorDefaults.ToLong, typeof(long), ArgumentConstraint.Numeric, Whole);
	internal static readonly BuiltInFunction ToDouble = Number(SelectorDefaults.ToDouble, typeof(double), ArgumentConstraint.Numeric, Widen);
	internal static readonly BuiltInFunction ToDecimal = Number(SelectorDefaults.ToDecimal, typeof(decimal), ArgumentConstraint.Integer, Widen);

	internal static readonly BuiltInFunction ToText = new(SelectorDefaults.ToText,
	[
		new([], (_, _) => typeof(string), _ => target => Text(Piped(target, SelectorDefaults.ToText))) { Target = IntegerOrDecimalOrBool },
	], new() { Category = FunctionCategory.Conversion });

	private static readonly ArgumentConstraint DateTimeOnly = ArgumentConstraint.Family("a DateTime", type => type == typeof(DateTime));

	private static readonly MethodInfo DateOnlyFromDateTime = typeof(DateOnly).GetMethod(nameof(DateOnly.FromDateTime), [typeof(DateTime)])!;

	internal static readonly BuiltInFunction ToDateOnly = new(SelectorDefaults.ToDateOnly,
	[
		new([], (piped, _) => piped is null ? null : NullPropagation.LiftIfAnyNullable(typeof(DateOnly), [piped]),
			_ => value => Expression.Call(DateOnlyFromDateTime, Piped(value, SelectorDefaults.ToDateOnly))) { Target = DateTimeOnly },
	], new() { Category = FunctionCategory.Conversion });

	private static BuiltInFunction Number(string name, Type result, ArgumentConstraint target, Func<Expression, Type, Expression> build) => new(name,
	[
		new([], (piped, _) => piped is null ? null : NullPropagation.LiftIfAnyNullable(result, [piped]), _ => value => build(Piped(value, name), result)) { Target = target },
	], new() { Category = FunctionCategory.Conversion });

	private static Expression Piped(Expression? target, string name)
	{
		if (target is null)
		{
			throw new InvalidOperationException($"{name}() converts the value piped to it, as in 'Quantity|{name}()'.");
		}
		return NullPropagation.IsNullableValue(target.Type) ? Expression.Property(target, nameof(Nullable<int>.Value)) : target;
	}

	private static Expression Whole(Expression value, Type result)
	{
		if (value.Type == typeof(float))
		{
			value = Expression.Convert(value, typeof(double));
		}
		if (value.Type == typeof(double))
		{
			value = Expression.Call(TruncateDouble, value);
		}
		else if (value.Type == typeof(decimal))
		{
			value = Expression.Call(TruncateDecimal, value);
		}
		return value.Type == result ? value : Expression.ConvertChecked(value, result);
	}

	private static Expression Widen(Expression value, Type result) => value.Type == result ? value : Expression.Convert(value, result);

	private static Expression Text(Expression value) => Expression.Call(value, value.Type.GetMethod(nameof(ToString), Type.EmptyTypes)!);
}
