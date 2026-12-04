using Steverzag.PropertySelectors.Metadata;
using Steverzag.PropertySelectors.ArithmeticSelectors;
using System.Linq.Expressions;

namespace Steverzag.PropertySelectors.DateSelectors
{
	internal static class Implementations
	{
		private static readonly Type[] SupportedDateTypes = [typeof(DateTime), typeof(DateTimeOffset), typeof(DateOnly), typeof(TimeOnly)];

		public static Expression CreateDateComponentAccess(this Expression? target, string componentName, PropertySelector parameter)
		{
			var instanceExpr = target.CreateDateInstanceExpression(parameter, componentName);

			var property = instanceExpr.Type.GetProperty(componentName)
				?? throw new InvalidOperationException($"{TypeDisplay.Name(instanceExpr.Type)} does not expose the {componentName} component.");

			return Expression.Property(instanceExpr, property);
		}

		public static Expression CreateDateAddFunction(this Expression? target, string methodName, PropertySelector instanceParameter, PropertySelector amountParameter)
			=> NullPropagation.GuardAll(
				[SelectorExpressions.ResolveArgument(target, instanceParameter), SelectorExpressions.ResolveArgument(target, amountParameter)],
				operands => CreateDateAdd(methodName, operands[0], operands[1]));

		private static Expression CreateDateAdd(string methodName, Expression instance, Expression amountExpr)
		{
			var instanceExpr = CheckDateInstance(instance, methodName);

			var method = FindAddMethod(instanceExpr.Type, methodName)
				?? throw new InvalidOperationException($"{TypeDisplay.Name(instanceExpr.Type)} does not support the {methodName} function.");

			if (!ArithmeticUtils.IsNumericType(amountExpr.Type))
			{
				throw new InvalidOperationException($"The amount parameter must be of numeric type for {methodName} function.");
			}

			var expectedType = method.GetParameters()[0].ParameterType;
			if (amountExpr.Type != expectedType)
			{
				amountExpr = Expression.Convert(amountExpr, expectedType);
			}

			return Expression.Call(instanceExpr, method, amountExpr);
		}

		internal static ArgumentConstraint DateWith(string methodName)
		{
			var types = SupportedDateTypes.Where(type => FindAddMethod(type, methodName) is not null).ToArray();
			var names = types.Select(TypeDisplay.Name).ToArray();
			var description = names.Length == 1 ? $"a {names[0]}" : $"a {string.Join(", ", names[..^1])} or {names[^1]}";
			return ArgumentConstraint.Family(description, types.Contains);
		}

		private static System.Reflection.MethodInfo? FindAddMethod(Type type, string methodName) =>
			type.GetMethods().FirstOrDefault(m => m.Name == methodName
				&& m.GetParameters().Length == 1
				&& ArithmeticUtils.IsNumericType(m.GetParameters()[0].ParameterType));

		public static Type? DateAddResultType(Type? target, IReadOnlyList<Type?> arguments) =>
			arguments[0] is { } subject ? NullPropagation.LiftIfAnyNullable(Nullable.GetUnderlyingType(subject) ?? subject, arguments) : null;

		public static Expression CreateDateTimeStaticAccess(this Expression? target, string propertyName) =>
			Expression.Property(null, typeof(DateTime).GetProperty(propertyName)!);

		public static Expression CreateDateTimeOffsetStaticAccess(this Expression? target, string propertyName) =>
			Expression.Property(null, typeof(DateTimeOffset).GetProperty(propertyName)!);

		private static readonly Type[] DifferenceTypes = [typeof(DateTime), typeof(DateTimeOffset), typeof(DateOnly)];

		internal static IReadOnlyList<FunctionSignature> DateDifferenceTable(string totalMember, double unitsPerDay, double divisor = 1) =>
			DifferenceTable(typeof(double), (end, start) => ElapsedDifference(end, start, totalMember, unitsPerDay, divisor));

		internal static IReadOnlyList<FunctionSignature> CalendarDifferenceTable(int monthsPerUnit) =>
			DifferenceTable(typeof(int), (end, start) => CompleteMonths(end, start, monthsPerUnit));

		private static IReadOnlyList<FunctionSignature> DifferenceTable(Type resultType, Func<Expression, Expression, Expression> build) =>
			[.. DifferenceTypes.Select(type => new FunctionSignature(
				[ArgumentConstraint.Of(type), ArgumentConstraint.Of(type)],
				(_, arguments) => DifferenceResultType(arguments, resultType),
				p => target => target.CreateDateDifference(p[0], p[1], resultType, build)))];

		private static Type? DifferenceResultType(IReadOnlyList<Type?> arguments, Type resultType)
		{
			if (arguments.Any(a => a is null))
				return null;

			return arguments.Any(a => Nullable.GetUnderlyingType(a!) is not null) ? typeof(Nullable<>).MakeGenericType(resultType) : resultType;
		}

		private static Expression CreateDateDifference(this Expression? target, PropertySelector endParameter, PropertySelector startParameter, Type resultType, Func<Expression, Expression, Expression> build)
		{
			var end = SelectorExpressions.ResolveArgument(target, endParameter);
			var start = SelectorExpressions.ResolveArgument(target, startParameter);
			var endNullable = Nullable.GetUnderlyingType(end.Type) is not null;
			var startNullable = Nullable.GetUnderlyingType(start.Type) is not null;
			var endValue = endNullable ? Expression.Property(end, "Value") : end;
			var startValue = startNullable ? Expression.Property(start, "Value") : start;

			if (endValue.Type != startValue.Type || !DifferenceTypes.Contains(endValue.Type))
				throw new InvalidOperationException($"A date difference needs two dates of the same type, not {TypeDisplay.Name(end.Type)} and {TypeDisplay.Name(start.Type)}.");

			var difference = build(endValue, startValue);

			if (!endNullable && !startNullable)
				return difference;

			Expression? isNull = null;
			if (endNullable)
				isNull = Expression.Equal(end, Expression.Constant(null, end.Type));
			if (startNullable)
			{
				var startIsNull = Expression.Equal(start, Expression.Constant(null, start.Type));
				isNull = isNull is null ? startIsNull : Expression.OrElse(isNull, startIsNull);
			}

			var nullableType = typeof(Nullable<>).MakeGenericType(resultType);
			return Expression.Condition(isNull!, Expression.Constant(null, nullableType), Expression.Convert(difference, nullableType));
		}

		private static Expression ElapsedDifference(Expression end, Expression start, string totalMember, double unitsPerDay, double divisor)
		{
			Expression difference;
			if (end.Type == typeof(DateOnly))
			{
				// DateOnly has no subtraction operator; whole days through DayNumber.
				var days = Expression.Convert(Expression.Subtract(
					Expression.Property(end, nameof(DateOnly.DayNumber)),
					Expression.Property(start, nameof(DateOnly.DayNumber))), typeof(double));
				difference = unitsPerDay == 1 ? days : Expression.Multiply(days, Expression.Constant(unitsPerDay));
			}
			else
			{
				difference = Expression.Property(Expression.Subtract(end, start), totalMember);
			}

			return divisor == 1 ? difference : Expression.Divide(difference, Expression.Constant(divisor));
		}

		// Decision 066: calendar months between the two, less one while the end's day and time haven't reached the start's.
		private static Expression CompleteMonths(Expression end, Expression start, int monthsPerUnit)
		{
			if (end.Type == typeof(DateTimeOffset))
			{
				end = Expression.Property(end, nameof(DateTimeOffset.UtcDateTime));
				start = Expression.Property(start, nameof(DateTimeOffset.UtcDateTime));
			}

			Expression Part(Expression date, string name) => Expression.Property(date, name);

			var months = Expression.Add(
				Expression.Multiply(Expression.Subtract(Part(end, "Year"), Part(start, "Year")), Expression.Constant(12)),
				Expression.Subtract(Part(end, "Month"), Part(start, "Month")));

			Expression Before(Expression a, Expression b) => end.Type == typeof(DateOnly)
				? Expression.LessThan(Part(a, "Day"), Part(b, "Day"))
				: Expression.OrElse(
					Expression.LessThan(Part(a, "Day"), Part(b, "Day")),
					Expression.AndAlso(
						Expression.Equal(Part(a, "Day"), Part(b, "Day")),
						Expression.LessThan(Part(a, nameof(DateTime.TimeOfDay)), Part(b, nameof(DateTime.TimeOfDay)))));

			var zero = Expression.Constant(0);
			var one = Expression.Constant(1);
			var complete = Expression.Condition(
				Expression.AndAlso(Expression.GreaterThan(months, zero), Before(end, start)),
				Expression.Subtract(months, one),
				Expression.Condition(
					Expression.AndAlso(Expression.LessThan(months, zero), Before(start, end)),
					Expression.Add(months, one),
					months));

			return monthsPerUnit == 1 ? complete : Expression.Divide(complete, Expression.Constant(monthsPerUnit));
		}

		private static Expression CreateDateInstanceExpression(this Expression? target, PropertySelector parameter, string functionName)
			=> CheckDateInstance(SelectorExpressions.ResolveArgument(target, parameter), functionName);

		private static Expression CheckDateInstance(Expression instanceExpr, string functionName)
		{
			if (Nullable.GetUnderlyingType(instanceExpr.Type) is not null)
			{
				instanceExpr = Expression.Property(instanceExpr, "Value");
			}

			if (!SupportedDateTypes.Contains(instanceExpr.Type))
			{
				throw new InvalidOperationException($"The first parameter must be a date or time type for {functionName} function.");
			}

			return instanceExpr;
		}
	}
}
