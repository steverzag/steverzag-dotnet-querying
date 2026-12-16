using System.Diagnostics.CodeAnalysis;
using System.Collections.Concurrent;
using System.Reflection;
using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors.Metadata
{
	/// <summary>A registered function as <see cref="FunctionCatalog"/> describes it, for UIs and documentation.</summary>
	/// <param name="Name">The function's name, such as <c>Round</c>.</param>
	/// <param name="Category">The group the function belongs to, for UIs.</param>
	/// <param name="Piped">What a value piped into the function with <c>|</c> means for it.</param>
	/// <param name="PipedHint">An extra sentence for the error when the function rejects a piped value, if any.</param>
	/// <param name="Arguments">What the function's arguments are typed against in the generic form.</param>
	/// <param name="HasGenericForm">Whether the function can be used in <see cref="PropertySelector{T}"/>.</param>
	/// <param name="HasNonGenericForm">Whether the function can be used in <see cref="PropertySelector"/>.</param>
	/// <param name="Signatures">The function's overloads.</param>
	public sealed record FunctionDescriptor(
		string Name,
		FunctionCategory Category,
		PipedForm Piped,
		string? PipedHint,
		ArgumentScope Arguments,
		bool HasGenericForm,
		bool HasNonGenericForm,
		IReadOnlyList<FunctionSignature> Signatures)
	{
		/// <summary>
		/// Whether the function deals with a null piped value itself. When it doesn't, a null piped value gives null and a
		/// value result type is made nullable, as <see cref="FunctionCatalog.After(Type, SelectorPolicy)"/> reports.
		/// </summary>
		public bool HandlesNull { get; init; }

		/// <summary>
		/// Whether this is a built-in function rather than one your app registered. Under a shared name,
		/// <see cref="FunctionCatalog.All"/> lists both, yours first.
		/// </summary>
		public bool IsBuiltIn { get; init; }
	}

	/// <summary>One overload of a function that accepts a piped value of a given type, as <see cref="FunctionCatalog.After(Type, SelectorPolicy)"/> returns it.</summary>
	/// <param name="Function">The function.</param>
	/// <param name="Signature">The overload that accepts the piped value.</param>
	/// <param name="Parameters">The arguments still to write, without the one the piped value fills.</param>
	/// <param name="Rest">The constraint for any number of extra arguments, if the overload takes them.</param>
	/// <param name="ResultType">
	/// The type the function returns for this piped value, or <see langword="null"/> when it depends on an argument.
	/// </param>
	public sealed record FunctionMatch(
		FunctionDescriptor Function,
		FunctionSignature Signature,
		IReadOnlyList<ArgumentConstraint> Parameters,
		ArgumentConstraint? Rest,
		Type? ResultType)
	{
		/// <summary>A C#-style name for <see cref="ResultType"/>, such as <c>decimal?</c>, or <see langword="null"/> when it isn't known.</summary>
		public string? ResultTypeName => ResultType is null ? null : TypeDisplay.Name(ResultType);

		/// <summary>
		/// The text to write for this overload after the <c>|</c>: <c>Round()</c> when nothing is left to write, or
		/// <c>Round(</c> when <see cref="Parameters"/> or <see cref="Rest"/> are still to be written.
		/// </summary>
		public string Text => Parameters.Count == 0 && Rest is null ? $"{Function.Name}()" : $"{Function.Name}(";

		/// <summary>
		/// The <see cref="FunctionSet"/> the function comes from, or <see langword="null"/> for the main registry. Only
		/// <see cref="SelectorPolicy.CompleteWith{T}(string, FunctionSet[])"/> lists functions from a set.
		/// </summary>
		public FunctionSet? Set { get; init; }

		/// <summary>
		/// Whether this function is your app's and shadows a built-in of the same name for this piped type, so the built-in
		/// can't be reached on it.
		/// </summary>
		public bool ShadowsBuiltIn { get; init; }
	}

	/// <summary>
	/// Lists the registered functions, including those registered from other assemblies, so a UI can offer them.
	/// </summary>
	/// <remarks>
	/// Combine it with <see cref="MemberExplorer{T}"/>: pick a property from the tree, ask <see cref="After(Type, SelectorPolicy)"/> what can
	/// follow its type, and repeat with the result type. To complete text as it is typed, including members after a function, use
	/// <see cref="SelectorPolicy.Complete{T}(string)"/>.
	/// </remarks>
	[RequiresUnreferencedCode(TrimmingMessages.Unreferenced), RequiresDynamicCode(TrimmingMessages.Dynamic)]
	public static class FunctionCatalog
	{
		private static readonly ConcurrentDictionary<(string Token, SelectorRegistration Registration, bool IsBuiltIn), FunctionDescriptor> Descriptors = new();

		/// <summary>
		/// Every registered function, ordered by name. Where your app registered a built-in's name, both are listed, yours
		/// first; <see cref="FunctionDescriptor.IsBuiltIn"/> tells them apart.
		/// </summary>
		public static IReadOnlyList<FunctionDescriptor> All =>
			[.. SelectorRegistry.With(SelectorPolicy.All, null, SelectorRegistry.Snapshot).Select(entry => Describe(entry.Token, entry.Registration, entry.IsBuiltIn))];

		/// <summary>Finds a registered function by its name: yours if your app registered one, else the built-in.</summary>
		/// <param name="token">The name, such as <c>Round</c>. Names are case-sensitive.</param>
		/// <returns>The function, or <see langword="null"/> if no function has that name.</returns>
		public static FunctionDescriptor? Find(string token)
			=> SelectorRegistry.TryGetMainRegistration(token, out var registration, out var isBuiltIn) ? Describe(token, registration, isBuiltIn) : null;

		internal static FunctionDescriptor? FindWithActiveSets(string token, Type? pipedType, bool piped) =>
			SelectorRegistry.Resolve(token, pipedType, piped) is { } chosen ? Describe(token, chosen.Entry, chosen.IsBuiltIn) : null;

		/// <summary>Answers "what can follow a value of this type with <c>|</c>?", from the whole grammar.</summary>
		/// <remarks>
		/// It lists every function, whatever a policy hides; use <see cref="After(Type, SelectorPolicy)"/> for what a policy
		/// accepts. A built-in your app shadows for this type is left out: yours is listed with
		/// <see cref="FunctionMatch.ShadowsBuiltIn"/>.
		/// </remarks>
		/// <param name="pipedType">The type of the value before the <c>|</c>.</param>
		/// <returns>
		/// One match per overload that accepts the type. Functions that reject a piped value are never listed. With valid
		/// arguments, each match parses and declares the result type it reports.
		/// </returns>
		/// <example>
		/// <code>
		/// FunctionCatalog.After(typeof(decimal));   // Round() → decimal, Round(an integer) → decimal, …
		/// FunctionCatalog.After(typeof(List&lt;int&gt;)); // Sum() → int, Average() → double?, First() → int, …
		/// </code>
		/// </example>
		public static IReadOnlyList<FunctionMatch> After(Type pipedType) => After(pipedType, SelectorPolicy.All);

		/// <summary>
		/// Answers "what can follow a value of this type with <c>|</c>?" under a policy, leaving out the functions it hides
		/// for that type, as <see cref="MemberExplorer{T}.Explore(int, SelectorPolicy?)"/> leaves out members.
		/// </summary>
		/// <param name="pipedType">The type of the value before the <c>|</c>.</param>
		/// <param name="policy">The policy, such as a shaper's <c>Policy</c>.</param>
		/// <returns>One match per overload that accepts the type and that the policy allows.</returns>
		public static IReadOnlyList<FunctionMatch> After(Type pipedType, SelectorPolicy policy)
		{
			ArgumentNullException.ThrowIfNull(pipedType);
			ArgumentNullException.ThrowIfNull(policy);

			return SelectorRegistry.With(policy, null, () => Matches(SelectorRegistry.Snapshot(), pipedType, policy));
		}

		internal static IReadOnlyList<FunctionMatch> AfterWithActiveSets(Type pipedType, SelectorPolicy policy) =>
			Matches(SelectorRegistry.SnapshotWithActiveSets(), pipedType, policy);

		private static List<FunctionMatch> Matches(IReadOnlyList<SelectorRegistry.RegisteredFunction> functions, Type pipedType, SelectorPolicy policy)
		{
			var subject = NullPropagation.Unwrap(pipedType);
			var matches = new List<FunctionMatch>();
			foreach (var entry in functions)
			{
				var chosen = SelectorRegistry.Resolve(entry.Token, subject, piped: true);
				if (chosen is not { } resolved || !ReferenceEquals(resolved.Entry, entry.Registration))
					continue;
				if (!policy.AllowsFunction(entry.Token, subject, entry.IsBuiltIn))
					continue;

				var function = Describe(entry.Token, entry.Registration, entry.IsBuiltIn);
				var shadows = !entry.IsBuiltIn && SelectorRegistry.IsBuiltIn(entry.Token);
				foreach (var signature in function.Signatures)
				{
					if (Match(function, signature, pipedType) is { } match)
						matches.Add(match with { Set = entry.Set, ShadowsBuiltIn = shadows });
				}
			}

			return matches;
		}
		private static FunctionMatch? Match(FunctionDescriptor function, FunctionSignature signature, Type pipedType)
		{
			var liftsNull = !function.HandlesNull && NullPropagation.Propagates(pipedType, mayBeNull: false);
			if (liftsNull)
				pipedType = NullPropagation.Unwrap(pipedType);

			if (function.Piped == PipedForm.Rejected || !signature.Target.Accepts(pipedType)
				|| signature.OfferedAfter is { } offered && !offered(pipedType))
				return null;

			IReadOnlyList<ArgumentConstraint> parameters = signature.Parameters;
			var argumentTypes = new List<Type?>();

			if (function.Piped == PipedForm.FirstArgument)
			{
				if ((signature.Parameters.Count == 0 && signature.Rest is null)
					|| !signature.ConstraintAt(0).Accepts(pipedType))
					return null;

				parameters = [.. signature.Parameters.Skip(1)];
				argumentTypes.Add(pipedType);
			}

			argumentTypes.AddRange(parameters.Select(_ => (Type?)null));

			Type? resultType;
			try
			{
				resultType = signature.ResultType(pipedType, argumentTypes);
				if (liftsNull && resultType is { IsValueType: true })
					resultType = SelectorExpressions.LiftToNullable(resultType);
			}
			catch (Exception e) when (e is ArgumentException or InvalidOperationException or NotSupportedException)
			{
				return null;
			}

			return new FunctionMatch(function, signature, parameters, signature.Rest, resultType);
		}

		private static FunctionDescriptor Describe(string token, SelectorRegistration registration, bool isBuiltIn) =>
			Descriptors.GetOrAdd((token, registration, isBuiltIn), static key =>
			{
				var (token, registration, isBuiltIn) = key;
				if (registration.Table is { } table)
				{
					var options = table.Options;
					return new FunctionDescriptor(token, options.Category, options.Piped, options.PipedHint, options.Arguments,
						true, true, table.Signatures) { HandlesNull = options.HandlesNull, IsBuiltIn = isBuiltIn };
				}

				var selectorType = registration.NonGenericSelectorType
					?? registration.OpenGenericSelectorType!.MakeGenericType(typeof(object));
				var attribute = (registration.NonGenericSelectorType ?? registration.OpenGenericSelectorType)!
					.GetCustomAttribute<SelectorTokenAttribute>();

				return new FunctionDescriptor(
					token,
					attribute?.Category ?? FunctionCategory.Other,
					attribute?.Piped ?? PipedForm.Target,
					attribute?.PipedHint,
					attribute?.Arguments ?? ArgumentScope.Root,
					registration.OpenGenericSelectorType is not null,
					registration.NonGenericSelectorType is not null,
					FunctionSignatures.Of(selectorType)) { HandlesNull = attribute?.HandlesNull ?? false, IsBuiltIn = isBuiltIn };
			});
	}
}
