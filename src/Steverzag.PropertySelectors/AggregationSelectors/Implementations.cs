using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;
using Steverzag.PropertySelectors.SelectorImplementations;

namespace Steverzag.PropertySelectors.AggregationSelectors
{
	internal static class Implementations
	{

		internal static MethodCallExpression CreateAggregateCountFunction(this Expression target)
		{ 
			if(!SelectorExpressions.TryGetEnumerableElementType(target.Type, out var elementTypeFromEnumerable))
			{
				throw new InvalidOperationException("Target is not an enumerable type.");
			}

			var countMethod = MethodInfos.CountMethodInfo
				.MakeGenericMethod(elementTypeFromEnumerable!);

			var result = Expression.Call(countMethod, target);
			return result;
		}

		internal static MethodCallExpression CreateAggregateLongCountFunction(this Expression target)
		{ 
			if(!SelectorExpressions.TryGetEnumerableElementType(target.Type, out var elementTypeFromEnumerable))
			{
				throw new InvalidOperationException("Target is not an enumerable type.");
			}

			var countMethod = MethodInfos.LongCountMethodInfo
				.MakeGenericMethod(elementTypeFromEnumerable!);

			var result = Expression.Call(countMethod, target);
			return result;
		}

		internal static MethodCallExpression CreateAggregateCountDistinctFunction(this Expression target)
		{
			if (!SelectorExpressions.TryGetEnumerableElementType(target.Type, out var elementType) || elementType is null)
			{
				throw new InvalidOperationException("Target is not an enumerable type.");
			}

			if (!elementType.IsValueType || Nullable.GetUnderlyingType(elementType) is not null)
			{
				var item = Expression.Parameter(elementType, "x");
				var notNull = Expression.Lambda(Expression.NotEqual(item, Expression.Constant(null, elementType)), item);
				target = Expression.Call(MethodInfos.WhereMethodInfo.MakeGenericMethod(elementType), target, notNull);
			}

			var distinct = Expression.Call(MethodInfos.DistinctMethodInfo.MakeGenericMethod(elementType), target);
			return Expression.Call(MethodInfos.CountMethodInfo.MakeGenericMethod(elementType), distinct);
		}

		internal static MethodCallExpression CreateAggregateSumFunction(this Expression target)
			=> CallAggregate(target, nameof(Enumerable.Sum));

		internal static MethodCallExpression CreateAggregateSumFunction(this Expression target, PropertySelector value)
			=> CallAggregate(target, nameof(Enumerable.Sum), value: value);

		internal static MethodCallExpression CreateAggregateMinFunction(this Expression target)
			=> CallAggregate(target, nameof(Enumerable.Min), liftToNullable: true);

		internal static MethodCallExpression CreateAggregateMinFunction(this Expression target, PropertySelector value)
			=> CallAggregate(target, nameof(Enumerable.Min), liftToNullable: true, value: value);

		internal static MethodCallExpression CreateAggregateMaxFunction(this Expression target)
			=> CallAggregate(target, nameof(Enumerable.Max), liftToNullable: true);

		internal static MethodCallExpression CreateAggregateMaxFunction(this Expression target, PropertySelector value)
			=> CallAggregate(target, nameof(Enumerable.Max), liftToNullable: true, value: value);

		internal static MethodCallExpression CreateAggregateAvgFunction(this Expression target)
			=> CallAggregate(target, nameof(Enumerable.Average), liftToNullable: true);

		internal static MethodCallExpression CreateAggregateAvgFunction(this Expression target, PropertySelector value)
			=> CallAggregate(target, nameof(Enumerable.Average), liftToNullable: true, value: value);

		internal static ArgumentConstraint SummableValue { get; } = ArgumentConstraint.Family(
			"an int, long, float, double or decimal",
			type => type == typeof(int) || type == typeof(long) || type == typeof(float) || type == typeof(double) || type == typeof(decimal));

		private static MethodCallExpression CallAggregate(Expression target, string methodName, bool liftToNullable = false, PropertySelector? value = null)
		{
			if (!SelectorExpressions.TryGetEnumerableElementType(target.Type, out var elementType) || elementType is null)
			{
				throw new InvalidOperationException("Target is not an enumerable type.");
			}

			var item = Expression.Parameter(elementType, "x");
			Expression body = value is null ? item : SelectorExpressions.CreateMemberAccess(item, value);
			var valueType = body.Type;
			var lifted = liftToNullable ? LiftedElementType(valueType) : valueType;

			if (value is not null || lifted != elementType)
			{
				if (lifted != valueType)
				{
					body = Expression.Convert(body, lifted);
				}
				target = Expression.Call(MethodInfos.SelectMethodInfo.MakeGenericMethod(elementType, lifted), target, Expression.Lambda(body, item));
			}

			return Expression.Call(GetAggregateMethod(methodName, lifted, valueType), target);
		}

		internal static Type LiftedElementType(Type elementType)
			=> elementType.IsValueType && Nullable.GetUnderlyingType(elementType) is null
				? typeof(Nullable<>).MakeGenericType(elementType)
				: elementType;

		internal static Type? LiftedAggregateType(string methodName, Type? elementType)
			=> elementType is null ? null : GetAggregateMethod(methodName, LiftedElementType(elementType), elementType).ReturnType;

		private static readonly ConcurrentDictionary<(string Name, Type ElementType), MethodInfo?> _aggregateMethods = new();

		internal static MethodInfo GetAggregateMethod(string methodName, Type elementType, Type? writtenElementType = null)
			=> FindAggregateMethod(methodName, elementType)
				?? throw new InvalidOperationException($"{methodName} is not supported for elements of type {TypeNames.Describe(writtenElementType ?? elementType)}.");

		private static MethodInfo? FindAggregateMethod(string methodName, Type elementType)
			=> _aggregateMethods.GetOrAdd((methodName, elementType), static key =>
			{
				var (name, element) = key;
				var sequenceType = typeof(IEnumerable<>).MakeGenericType(element);
				var methods = typeof(Enumerable).GetMethods().Where(m => m.Name == name && m.GetParameters().Length == 1).ToList();

				var exact = methods.FirstOrDefault(m => !m.IsGenericMethodDefinition && m.GetParameters()[0].ParameterType == sequenceType);
				if (exact is not null)
				{
					return exact;
				}

				if (name is nameof(Enumerable.Min) or nameof(Enumerable.Max))
				{
					var generic = methods.FirstOrDefault(m => m.IsGenericMethodDefinition && m.GetGenericArguments().Length == 1);
					if (generic is not null)
					{
						return generic.MakeGenericMethod(element);
					}
				}

				return null;
			});
	}
}
