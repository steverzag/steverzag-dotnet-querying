using System.Collections.Concurrent;
using System.Reflection;

namespace Steverzag.PropertySelectors
{
	internal static class TypeLookups
	{
		private static readonly ConcurrentDictionary<Type, Type?> Underlying = new();
		private static readonly ConcurrentDictionary<Type, Type> NullableTypes = new();
		private static readonly ConcurrentDictionary<Type, Type> EnumerableTypes = new();
		private static readonly ConcurrentDictionary<Type, Dictionary<string, PropertyInfo>> Properties = new();

		internal static Type? NullableUnderlying(Type type) =>
			type.IsValueType && type.IsGenericType ? Underlying.GetOrAdd(type, static t => Nullable.GetUnderlyingType(t)) : null;

		internal static Type NullableOf(Type valueType) =>
			NullableTypes.GetOrAdd(valueType, static t => typeof(Nullable<>).MakeGenericType(t));

		internal static Type EnumerableOf(Type elementType) =>
			EnumerableTypes.GetOrAdd(elementType, static t => typeof(IEnumerable<>).MakeGenericType(t));

		internal static PropertyInfo? Property(Type type, string name, Func<Type, IEnumerable<Type>> hierarchy) =>
			Properties.GetOrAdd(type, static (t, hierarchy) =>
			{
				var byName = new Dictionary<string, PropertyInfo>(StringComparer.Ordinal);
				foreach (var declaring in hierarchy(t))
				{
					foreach (var property in declaring.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
					{
						if (property.GetIndexParameters().Length == 0)
							byName.TryAdd(property.Name, property);
					}
				}
				return byName;
			}, hierarchy).GetValueOrDefault(name);
	}
}
