using System.Collections.Concurrent;
using System.Reflection;

namespace Steverzag.PropertySelectors.Registration
{
	/// <summary>
	/// Functions kept apart from the main registry, for a library that gives them a meaning of its own. They parse only
	/// where a caller turns the set on, by passing it to
	/// <see cref="SelectorPolicy.Parse{T}(string, SelectorNames, FunctionSet[])"/> or
	/// <see cref="SelectorPolicy.CompleteWith{T}(string, FunctionSet[])"/>; <see cref="Metadata.FunctionCatalog"/>,
	/// <see cref="SelectorPolicy.Complete{T}(string)"/> and the default parse never see them.
	/// </summary>
	/// <remarks>
	/// Get a set with <see cref="SelectorRegistry.Set{TKey}"/>. A name in a set can't also be in the main registry. Two
	/// sets may share a name, but not both be turned on in one call.
	/// </remarks>
	public sealed class FunctionSet
	{
		internal FunctionSet(Type key) => Key = key;

		internal Type Key { get; }

		internal ConcurrentDictionary<string, SelectorRegistration> Entries { get; } = new(StringComparer.Ordinal);

		/// <summary>
		/// A sentence added to the error when one of this set's functions is used where the set isn't turned on, after
		/// "'Name' can't be used here.". Say why, and where the function can be used; don't name the set.
		/// </summary>
		public string? Hint { get; set; }

		/// <summary>
		/// Registers the selectors that implement a function in this set, as
		/// <see cref="SelectorRegistry.Register(string, Type?, Type?)"/> does in the main registry.
		/// </summary>
		/// <param name="token">The function's name, an identifier.</param>
		/// <param name="openGenericSelectorType">The generic form, as an open generic type, or <see langword="null"/>.</param>
		/// <param name="nonGenericSelectorType">The non-generic form, or <see langword="null"/>.</param>
		/// <exception cref="ArgumentException">The name isn't an identifier, or a type isn't a selector of the right shape.</exception>
		/// <exception cref="InvalidOperationException">
		/// The name is in the main registry, differs from a name there or in this set only by case, or is already in this
		/// set with other types or from a table.
		/// </exception>
		public void Register(string token, Type? openGenericSelectorType, Type? nonGenericSelectorType)
			=> SelectorRegistry.RegisterTypes(this, token, openGenericSelectorType, nonGenericSelectorType);

		/// <summary>
		/// Registers a function in this set from its table of overloads alone, as
		/// <see cref="SelectorRegistry.Register(string, IReadOnlyList{FunctionSignature}, FunctionOptions?)"/> does in the
		/// main registry. <see cref="FunctionOptions.Replace"/> doesn't apply: a set can't take a built-in's name.
		/// </summary>
		/// <param name="token">The function's name, an identifier.</param>
		/// <param name="signatures">The function's overloads. The list is copied.</param>
		/// <param name="options">How the function behaves. Defaults when <see langword="null"/>.</param>
		/// <exception cref="ArgumentException">The name isn't an identifier, or there are no signatures.</exception>
		/// <exception cref="InvalidOperationException">
		/// The name is in the main registry, differs from a name there or in this set only by case, or is already in this
		/// set with selector types or different signatures or options.
		/// </exception>
		public void Register(string token, IReadOnlyList<FunctionSignature> signatures, FunctionOptions? options = null)
			=> SelectorRegistry.RegisterTable(this, token, signatures, options);

		/// <summary>
		/// Registers every type in an assembly that is marked with <see cref="SelectorTokenAttribute"/> and implements this
		/// set's key. The main <see cref="SelectorRegistry.RegisterAssembly"/> skips those types.
		/// </summary>
		/// <remarks>It scans the assembly with reflection, so it isn't compatible with trimming or native AOT.</remarks>
		/// <param name="assembly">The assembly to scan.</param>
		/// <exception cref="ArgumentException">A marked type isn't a valid function.</exception>
		/// <exception cref="InvalidOperationException">A name is taken (see <see cref="Register(string, Type?, Type?)"/>).</exception>
		public void RegisterAssembly(Assembly assembly) => SelectorRegistry.RegisterAssemblyIn(this, assembly);

		internal bool Marks(Type? type) => type is not null && type.GetInterfaces().Contains(Key);
	}
}
