using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace Steverzag.PropertySelectors.Metadata
{
	/// <summary>
	/// Lists what a selector path can reach from <typeparamref name="T"/>, as a tree a UI can offer as a field picker.
	/// </summary>
	/// <remarks>
	/// The tree follows the parser's rules: under a collection it lists the element's properties, under a nullable value
	/// the underlying type's, and it leaves out indexers and fields. A type already on the way down from the root ends as a
	/// leaf. For the functions that can follow a node, see <see cref="FunctionCatalog.After(Type, SelectorPolicy)"/>; for one step at a time from any
	/// selector text, see <see cref="SelectorPolicy.Complete{T}(string)"/>.
	/// </remarks>
	/// <typeparam name="T">The root type.</typeparam>
	[RequiresUnreferencedCode(TrimmingMessages.Unreferenced), RequiresDynamicCode(TrimmingMessages.Dynamic)]
	public sealed class MemberExplorer<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicFields)] T> where T : class
	{
		private readonly Type _rootType = typeof(T);
		private readonly HashSet<Type> _visitedTypes = [typeof(T)];

		/// <summary>Builds the tree of what a selector path can reach from <typeparamref name="T"/>.</summary>
		/// <param name="maxDepth">How many levels of properties to list below the root.</param>
		/// <param name="policy">
		/// Leaves out the members it hides, and everything behind them. <see cref="SelectorPolicy.All"/> by default.
		/// </param>
		/// <returns>The root node, whose <see cref="MemberTree.Path"/> is empty. Each call returns a new tree.</returns>
		public MemberTree Explore(int maxDepth = 20, SelectorPolicy? policy = null)
		{
			var root = new MemberTree(_rootType, "Root");
			policy ??= SelectorPolicy.All;
			SelectorMembers.Using(policy.Members, () =>
			{
				ExploreProperties(_rootType, root, maxDepth, policy, null, 0);
				return root;
			});
			return root;
		}

		private void ExploreProperties(Type t, MemberTree result, int depth, SelectorPolicy policy, (PropertyInfo Property, Type Type)? source, int memberDepth)
		{
			if (depth == 0 || IsSimpleType(t))
				return;

			foreach (var property in t.GetProperties(BindingFlags.Public | BindingFlags.Instance).Concat(policy.Members?.Of(t) ?? []))
			{
				if (property.GetIndexParameters().Length > 0 || !policy.Allows(new MemberContext(t, property, source?.Property, source?.Type)))
					continue;

				var childMemberDepth = property is SelectorMemberProperty ? memberDepth + 1 : memberDepth;
				if (childMemberDepth > policy.Members?.MaxDepth)
					continue;

				var path = result.Path.Length == 0 ? Segment(property.Name) : $"{result.Path}.{Segment(property.Name)}";
				SelectorMembers.Depth = 0;
				if (property is SelectorMemberProperty { Unavailable: not null })
				{
					result.Members.Add(new MemberTree(property.PropertyType, property.Name)
					{
						Path = path,
						ElementType = SelectorExpressions.TryGetEnumerableElementType(property.PropertyType, out var unavailableElement) ? unavailableElement : null,
					});
					continue;
				}
				var selectorType = _rootType.GetPropertyType((PropertySelector)path);
				var child = new MemberTree(selectorType, property.Name)
				{
					Path = path,
					ElementType = SelectorExpressions.TryGetEnumerableElementType(selectorType, out var element) ? element : null,
				};
				result.Members.Add(child);

				var membersType = MembersType(property.PropertyType);
				if (_visitedTypes.Contains(membersType))
					continue;

				_visitedTypes.Add(membersType);
				ExploreProperties(membersType, child, depth - 1, policy, (property, t), childMemberDepth);
				_visitedTypes.Remove(membersType);
			}
		}

		private static Type MembersType(Type type)
		{
			if (SelectorExpressions.TryGetEnumerableElementType(type, out var element) && element is not null)
				type = element;

			return Nullable.GetUnderlyingType(type) ?? type;
		}

		private static bool IsSimpleType(Type t) =>
			t.IsPrimitive || t.IsEnum || t == typeof(string) || t == typeof(decimal) || t == typeof(Guid);

		private static string Segment(string name) =>
			bool.TryParse(name, out _) ? $"{SelectorDefaults.PropertyNameEscape}{name}" : name;
	}
}
