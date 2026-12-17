using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;

namespace Steverzag.PropertySelectors.Registration
{
	/// <summary>
	/// Maps function names to the selectors that implement them. Parsing looks a function up here by its exact,
	/// case-sensitive name.
	/// </summary>
	/// <remarks>
	/// The built-in functions are registered automatically. To add your own, derive from
	/// <see cref="FunctionPropertySelector{T}"/> and <see cref="FunctionPropertySelector"/>, mark both with
	/// <see cref="SelectorTokenAttribute"/>, and call <see cref="RegisterAssembly"/> once at startup; or pass just the
	/// table of overloads to <see cref="Register(string, IReadOnlyList{FunctionSignature}, FunctionOptions?)"/>. A name
	/// belongs to one of your registrations, whatever its signatures. Under a built-in's name, yours shadows the built-in
	/// for the piped types it accepts, and the built-in keeps the rest. In the non-generic form, where a piped type isn't
	/// known when the selector is parsed, yours is used.
	/// </remarks>
	[RequiresUnreferencedCode(TrimmingMessages.Unreferenced), RequiresDynamicCode(TrimmingMessages.Dynamic)]
	public static class SelectorRegistry
	{
		private static readonly ConcurrentDictionary<string, SelectorRegistration> Entries = new(StringComparer.Ordinal);

		private static readonly ConcurrentDictionary<(Type OpenGenericType, Type ElementType), SelectorFactories> GenericFactoryCache = new();
		private static readonly ConcurrentDictionary<Type, SelectorFactories> NonGenericFactoryCache = new();
		private static readonly ConcurrentDictionary<Type, Func<string, PropertySelector>> GenericArgumentParserCache = new();
		private static readonly ConcurrentDictionary<(FunctionTable Table, Type? ElementType), SelectorFactories> TableFactoryCache = new(TableKeyComparer.Instance);
		private static readonly ConcurrentDictionary<Type, Func<string, List<PropertySelector>, FunctionTable, PropertySelector>> TableConstructors = new();

		private static readonly ConcurrentDictionary<Type, FunctionSet> Sets = new();

		[ThreadStatic]
		private static FunctionSet[]? _activeSets;

		[ThreadStatic]
		private static SelectorFunctions? _activeFunctions;

		private static readonly object RegistrationLock = new();
		private static readonly ConcurrentDictionary<string, SelectorRegistration> BuiltInEntries = new(StringComparer.Ordinal);

		private static readonly Lazy<bool> BuiltInRegistration = new(() =>
		{
			foreach (var function in BuiltInFunctions.All)
				RegisterBuiltInTable(function.Name, function.Signatures, function.Options);
			return true;
		}, LazyThreadSafetyMode.ExecutionAndPublication);

		private sealed record SelectorFactories(
			Func<PropertySelector>? CreateParameterless,
			Func<List<PropertySelector>, PropertySelector>? CreateWithParameters,
			PipedForm Piped,
			string? PipedHint,
			ArgumentScope Arguments);

		/// <summary>
		/// Registers the built-in functions now. This is optional, since the first parse does it, but calling it at startup
		/// keeps that one-time cost off the first request. Calling it again does nothing.
		/// </summary>
		public static void Initialize()
		{
			_ = BuiltInRegistration.Value;
		}

		/// <summary>
		/// Registers the selectors that implement a function. Prefer <see cref="RegisterAssembly"/>, which reads the name
		/// from <see cref="SelectorTokenAttribute"/>.
		/// </summary>
		/// <remarks>
		/// Either form may be <see langword="null"/> and registered by a later call. Registering the same type again does
		/// nothing. A name belongs to one registration, whatever its signatures. Under a built-in's name, yours shadows the
		/// built-in for the piped types it accepts.
		/// </remarks>
		/// <param name="token">The function's name, an identifier such as <c>Distance</c>.</param>
		/// <param name="openGenericSelectorType">The generic form, as an open generic type such as <c>typeof(MyFunc&lt;&gt;)</c>, or <see langword="null"/>.</param>
		/// <param name="nonGenericSelectorType">The non-generic form, or <see langword="null"/>.</param>
		/// <exception cref="ArgumentException">
		/// The name isn't an identifier, or a type isn't a selector of the right shape or doesn't implement
		/// <see cref="IFunctionSignatures"/>, or implements the key of a <see cref="FunctionSet"/> (register it with the set).
		/// </exception>
		/// <exception cref="InvalidOperationException">
		/// The name differs from one of your registered names only by case, it's in a <see cref="FunctionSet"/>, or it's
		/// already registered to other types or from a table.
		/// </exception>
		public static void Register(string token, Type? openGenericSelectorType, Type? nonGenericSelectorType)
			=> RegisterTypes(null, token, openGenericSelectorType, nonGenericSelectorType);

		internal static void RegisterTypes(FunctionSet? set, string token, Type? openGenericSelectorType, Type? nonGenericSelectorType)
		{
			Initialize();
			ValidateToken(token);

			if (openGenericSelectorType is not null
				&& (!openGenericSelectorType.IsGenericTypeDefinition || openGenericSelectorType.GetGenericArguments().Length != 1))
				throw new ArgumentException($"The provided type {openGenericSelectorType.FullName} is not an open generic selector type of arity 1.", nameof(openGenericSelectorType));

			if (nonGenericSelectorType is not null && !nonGenericSelectorType.IsAssignableTo(typeof(PropertySelector)))
				throw new ArgumentException($"The provided type {nonGenericSelectorType.FullName} is not a PropertySelector.", nameof(nonGenericSelectorType));

			foreach (var (type, name) in new[] { (openGenericSelectorType, nameof(openGenericSelectorType)), (nonGenericSelectorType, nameof(nonGenericSelectorType)) })
			{
				if (type is not null && !FunctionSignatures.IsDeclaredBy(type))
					throw new ArgumentException($"The provided type {type.FullName} declares no signatures. A function selector must implement {nameof(IFunctionSignatures)}.", name);
				if (set is null && type is not null && SetMarking(type) is { } owner)
					throw new ArgumentException($"The provided type {type.FullName} implements {owner.Key.FullName}, the key of a function set. Register it with SelectorRegistry.Set<{owner.Key.Name}>().", name);
			}

			lock (RegistrationLock)
			{
				var entries = EntriesOf(set);
				if (!entries.TryGetValue(token, out var existing))
				{
					ThrowIfTaken(set, token);
					entries[token] = new SelectorRegistration(openGenericSelectorType, nonGenericSelectorType);
					Changed();
					return;
				}

				var sameTypes = existing.Table is null
					&& (openGenericSelectorType is null || existing.OpenGenericSelectorType == openGenericSelectorType)
					&& (nonGenericSelectorType is null || existing.NonGenericSelectorType == nonGenericSelectorType);
				if (sameTypes)
					return;

				if (existing.Table is not null)
					throw new InvalidOperationException($"The function '{token}' is already registered from a table of signatures and cannot be re-registered to a selector type.");

				entries[token] = new SelectorRegistration(
					MergeSlot(token, existing.OpenGenericSelectorType, openGenericSelectorType),
					MergeSlot(token, existing.NonGenericSelectorType, nonGenericSelectorType));
				Changed();
			}
		}

		/// <summary>
		/// Registers a function from its table of overloads alone, without writing selector types. It parses in both the
		/// generic and the non-generic form.
		/// </summary>
		/// <remarks>
		/// Call it once at startup. Registering the same name again with equal signatures and options does nothing. A name
		/// belongs to one registration, whatever its signatures. Under a built-in's name, yours shadows the built-in for the
		/// piped types it accepts. See <c>docs/property-selectors/guides/custom-functions.md</c>.
		/// </remarks>
		/// <param name="token">The function's name, an identifier such as <c>Percent</c>.</param>
		/// <param name="signatures">The function's overloads. The list is copied.</param>
		/// <param name="options">How the function treats a piped value, what its arguments are typed against, and its category. Defaults when <see langword="null"/>.</param>
		/// <exception cref="ArgumentException">The name isn't an identifier, or there are no signatures.</exception>
		/// <exception cref="InvalidOperationException">
		/// The name differs from one of your registered names only by case, it's in a <see cref="FunctionSet"/>, or it's
		/// already registered to selector types or to different signatures or options.
		/// </exception>
		public static void Register(string token, IReadOnlyList<FunctionSignature> signatures, FunctionOptions? options = null)
			=> RegisterTable(null, token, signatures, options);

		internal static void RegisterTable(FunctionSet? set, string token, IReadOnlyList<FunctionSignature> signatures, FunctionOptions? options)
		{
			ValidateToken(token);
			ArgumentNullException.ThrowIfNull(signatures);

			if (signatures.Count == 0 || signatures.Any(s => s is null))
				throw new ArgumentException($"A function needs at least one signature, and none may be null. Name: '{token}'.", nameof(signatures));

			var table = new FunctionTable(token, [.. signatures], options ?? new FunctionOptions());
			Initialize();

			lock (RegistrationLock)
			{
				var entries = EntriesOf(set);
				if (!entries.TryGetValue(token, out var existing))
				{
					if (set is null && BuiltInEntries.TryGetValue(token, out var builtIn) && builtIn.Table is { } own && own.SameAs(table))
						return;

					ThrowIfTaken(set, token);
					entries[token] = new SelectorRegistration(null, null, table);
					Changed();
					return;
				}

				if (existing.Table is { } current && current.SameAs(table))
					return;

				throw new InvalidOperationException(existing.Table is null
					? $"The function '{token}' is already registered to {(existing.NonGenericSelectorType ?? existing.OpenGenericSelectorType)!.FullName} and cannot be re-registered from a table of signatures."
					: $"The function '{token}' is already registered with different signatures or options.");
			}
		}

		internal static void RegisterAsBuiltIn(string token, IReadOnlyList<FunctionSignature> signatures, FunctionOptions? options = null)
		{
			Initialize();
			RegisterBuiltInTable(token, signatures, options);
		}

		private static void RegisterBuiltInTable(string token, IReadOnlyList<FunctionSignature> signatures, FunctionOptions? options)
		{
			lock (RegistrationLock)
			{
				BuiltInEntries.TryAdd(token, new SelectorRegistration(null, null, new FunctionTable(token, [.. signatures], options ?? new FunctionOptions())));
				Changed();
			}
		}

		private static ConcurrentDictionary<string, SelectorRegistration> EntriesOf(FunctionSet? set) => set?.Entries ?? Entries;

		private static void ThrowIfTaken(FunctionSet? set, string token)
		{
			if (set is not null && Entries.ContainsKey(token))
				throw new InvalidOperationException(
					$"'{token}' is a function in the main registry, so it can't also be in a function set. Rename the one in the set.");

			if (set is null && Sets.Values.FirstOrDefault(s => s.Entries.ContainsKey(token)) is { } owner)
				throw new InvalidOperationException(
					$"'{token}' is a function in the set keyed by {owner.Key.FullName}, so it can't also be in the main registry. Rename one of them.");

			var names = set is null
				? Entries.Keys.Concat(Sets.Values.SelectMany(s => s.Entries.Keys))
				: Entries.Keys.Concat(set.Entries.Keys);
			var other = names.FirstOrDefault(key => string.Equals(key, token, StringComparison.OrdinalIgnoreCase));
			if (other is not null)
				throw new InvalidOperationException(
					$"'{token}' differs from the registered function '{other}' only by case. Function names are case-sensitive, so two can't differ only by case.");
		}

		internal static void ValidateToken(string token)
		{
			if (!PropertySelectorUtils.IsIdentifier(token) || bool.TryParse(token, out _))
				throw new ArgumentException($"A function name must be an identifier, such as 'Percent', and not 'true' or 'false'. Name: '{token}'.", nameof(token));
		}

		/// <summary>
		/// Registers every type in an assembly that is marked with <see cref="SelectorTokenAttribute"/>. Call it once at
		/// startup for each assembly that defines functions.
		/// </summary>
		/// <remarks>
		/// A type that implements the key of a <see cref="FunctionSet"/> is skipped: it belongs to that set. It scans the
		/// assembly with reflection, so it isn't compatible with trimming or native AOT.
		/// </remarks>
		/// <param name="assembly">The assembly, such as <c>typeof(MyFunc&lt;&gt;).Assembly</c>.</param>
		/// <exception cref="ArgumentException">A marked type isn't a valid function, or its name is taken (see <see cref="Register(string, Type?, Type?)"/>).</exception>
		public static void RegisterAssembly(Assembly assembly) => RegisterAssemblyIn(null, assembly);

		internal static void RegisterAssemblyIn(FunctionSet? set, Assembly assembly)
		{
			ArgumentNullException.ThrowIfNull(assembly);
			Initialize();

			foreach (var type in assembly.GetTypes())
			{
				var attribute = type.GetCustomAttribute<SelectorTokenAttribute>();
				if (attribute is null || (set is null ? SetMarking(type) is not null : !set.Marks(type)))
					continue;

				if (type.IsGenericTypeDefinition)
					RegisterTypes(set, attribute.Token, type, null);
				else
					RegisterTypes(set, attribute.Token, null, type);
			}
		}

		/// <summary>
		/// Returns the function set for a key, creating it on first use; every later call returns the same instance.
		/// </summary>
		/// <remarks>
		/// The key is an interface the owning library defines, so two libraries can't pick the same set by accident. It also
		/// marks the selector types that belong to the set: <see cref="FunctionSet.RegisterAssembly"/> takes them, and
		/// <see cref="RegisterAssembly"/> skips them. A type that implements the key and was registered in the main
		/// registry before the set existed moves to the set when the set is created.
		/// </remarks>
		/// <typeparam name="TKey">The set's key, an interface.</typeparam>
		/// <returns>The set.</returns>
		/// <exception cref="ArgumentException"><typeparamref name="TKey"/> isn't an interface.</exception>
		public static FunctionSet Set<TKey>() => Sets.TryGetValue(typeof(TKey), out var set) ? set : CreateSet(typeof(TKey));

		private static FunctionSet CreateSet(Type key)
		{
			if (!key.IsInterface)
				throw new ArgumentException($"A function set's key must be an interface, so it can mark the set's selector types: {key.FullName} isn't one.", "TKey");

			Initialize();
			lock (RegistrationLock)
			{
				if (Sets.TryGetValue(key, out var existing))
					return existing;

				var set = new FunctionSet(key);
				foreach (var (token, registration) in Entries)
				{
					if (set.Marks(registration.OpenGenericSelectorType) || set.Marks(registration.NonGenericSelectorType))
					{
						set.Entries[token] = registration;
						Entries.TryRemove(token, out _);
					}
				}

				Sets[key] = set;
				Changed();
				return set;
			}
		}

		private static FunctionSet? SetMarking(Type type) => Sets.Values.FirstOrDefault(set => set.Marks(type));

		internal static T With<T>(SelectorPolicy policy, IReadOnlyList<FunctionSet>? sets, Func<T> action)
		{
			var previous = _activeSets;
			var previousFunctions = _activeFunctions;
			_activeSets = Validate(sets);
			_activeFunctions = policy.Functions;
			try
			{
				return action();
			}
			finally
			{
				_activeSets = previous;
				_activeFunctions = previousFunctions;
			}
		}

		private static FunctionSet[]? Validate(IReadOnlyList<FunctionSet>? sets)
		{
			if (sets is null || sets.Count == 0)
				return null;

			var distinct = new List<FunctionSet>();
			foreach (var set in sets)
			{
				ArgumentNullException.ThrowIfNull(set, nameof(sets));
				if (!distinct.Contains(set))
					distinct.Add(set);
			}

			for (var i = 0; i < distinct.Count; i++)
			{
				for (var j = i + 1; j < distinct.Count; j++)
				{
					var shared = distinct[i].Entries.Keys.FirstOrDefault(distinct[j].Entries.ContainsKey);
					if (shared is not null)
						throw new ArgumentException($"The function '{shared}' is in two of the sets turned on. Turn on only one of them.", nameof(sets));
				}
			}

			return [.. distinct];
		}

		internal static IReadOnlyList<FunctionSet> ActiveSets => _activeSets ?? [];

		internal static bool TryResolveGeneric(string selectorPart, Type currentIterationType, Type rootType, string? pipedText, [NotNullWhen(true)] out PropertySelector? selector)
		{
			selector = null;
			var name = TokenName(selectorPart);
			var piped = pipedText is not null;
			var candidates = Candidates(name, entry => entry.Table is not null || entry.OpenGenericSelectorType is not null);
			for (var i = 0; i < candidates.Count; i++)
			{
				var (entry, isBuiltIn) = candidates[i];
				var factories = entry.Table is { } table
					? TableFactories(table, currentIterationType)
					: GenericFactoryCache.GetOrAdd(
						(entry.OpenGenericSelectorType!, currentIterationType),
						static key => BuildFactories(key.OpenGenericType.MakeGenericType(key.ElementType)));

				var argumentScopeType = factories.Arguments switch
				{
					ArgumentScope.TargetElement => SelectorExpressions.TryGetEnumerableElementType(currentIterationType, out var elementType) ? elementType : null,
					_ => rootType,
				};

				ExceptionDispatchInfo? argumentError = null;
				var parameters = argumentScopeType is null
					? ParseParameters(selectorPart, ParseNonGeneric)
					: ParseParameters(selectorPart, (text, offset) =>
					{
						try
						{
							return PropertySelectorUtils.ParseArgument(GenericArgumentParser(argumentScopeType), selectorPart, text, offset);
						}
						catch (Exception e) when (e is not SelectorParseException { IsLimit: true })
						{
							argumentError ??= ExceptionDispatchInfo.Capture(e);
						}
						// Not in the catch: the failed parse's stack is only freed when the catch ends, and nested arguments add up.
						return PropertySelectorUtils.ParseArgument(ParseNonGeneric, selectorPart, text, offset);
					});

				var subject = SubjectType(factories.Piped, currentIterationType, parameters, piped);
				if (i < candidates.Count - 1 && !Accepts(entry, factories.Piped, subject, piped))
					continue;

				SelectorPolicy.CheckFunction(name, subject, isBuiltIn, selectorPart);
				ApplyPipedForm(selectorPart, pipedText, currentIterationType, parameters, factories);

				selector = CreateSelector(selectorPart, parameters, factories, piped, entry);
				if (isBuiltIn)
					Rewrite(selector, name, subject);
				argumentError?.Throw();
				return true;
			}

			return false;
		}

		internal static bool TryResolveNonGeneric(string selectorPart, string? pipedText, [NotNullWhen(true)] out PropertySelector? selector)
		{
			selector = null;
			var name = TokenName(selectorPart);
			var piped = pipedText is not null;
			var candidates = Candidates(name, entry => entry.Table is not null || entry.NonGenericSelectorType is not null);
			for (var i = 0; i < candidates.Count; i++)
			{
				var (entry, isBuiltIn) = candidates[i];
				var factories = entry.Table is { } table
					? TableFactories(table, null)
					: NonGenericFactoryCache.GetOrAdd(entry.NonGenericSelectorType!, static type => BuildFactories(type));

				var parameters = ParseParameters(selectorPart, ParseNonGeneric);

				var subject = SubjectType(factories.Piped, null, parameters, piped);
				if (i < candidates.Count - 1 && !Accepts(entry, factories.Piped, subject, piped))
					continue;

				SelectorPolicy.CheckFunction(name, subject, isBuiltIn, selectorPart);
				ApplyPipedForm(selectorPart, pipedText, null, parameters, factories);

				selector = CreateSelector(selectorPart, parameters, factories, piped, entry);
				if (isBuiltIn)
					Rewrite(selector, name, subject);
				return true;
			}

			return false;
		}

		private static List<(SelectorRegistration Entry, bool IsBuiltIn)> Candidates(string token, Func<SelectorRegistration, bool> hasForm)
		{
			var candidates = new List<(SelectorRegistration, bool)>(2);
			if (_activeFunctions is { } functions && functions.TryGet(token, out var carried))
				candidates.Add((carried, false));
			if (TryGetAppRegistration(token, out var own) && hasForm(own))
				candidates.Add((own, false));
			if (BuiltInEntries.TryGetValue(token, out var builtIn) && hasForm(builtIn))
				candidates.Add((builtIn, true));
			return candidates;
		}

		private static Type? SubjectType(PipedForm form, Type? target, List<PropertySelector> parameters, bool piped) => form switch
		{
			PipedForm.Target => target,
			PipedForm.FirstArgument when piped => target,
			PipedForm.FirstArgument => parameters.Count > 0 ? parameters[0].Type : null,
			_ => null,
		};

		private static bool Accepts(SelectorRegistration entry, PipedForm form, Type? subject, bool piped)
		{
			if (form == PipedForm.Rejected)
				return !piped;
			if (subject is null)
				return true;

			return SignaturesOf(entry).Any(signature => form == PipedForm.FirstArgument
				? (signature.Parameters.Count > 0 || signature.Rest is not null) && signature.ConstraintAt(0).Accepts(subject)
				: signature.Target.Accepts(subject));
		}

		private static IReadOnlyList<FunctionSignature> SignaturesOf(SelectorRegistration entry)
			=> entry.Table?.Signatures
				?? FunctionSignatures.Of(entry.NonGenericSelectorType ?? entry.OpenGenericSelectorType!.MakeGenericType(typeof(object)));

		private static PipedForm PipedFormOf(SelectorRegistration entry)
			=> entry.Table?.Options.Piped
				?? (entry.NonGenericSelectorType ?? entry.OpenGenericSelectorType)?.GetCustomAttribute<SelectorTokenAttribute>()?.Piped
				?? PipedForm.Target;

		internal static (SelectorRegistration Entry, bool IsBuiltIn)? Resolve(string token, Type? pipedType, bool piped)
		{
			var candidates = Candidates(token, _ => true);
			if (candidates.Count == 0)
				return null;

			foreach (var candidate in candidates.Take(candidates.Count - 1))
			{
				if (Accepts(candidate.Entry, PipedFormOf(candidate.Entry), pipedType, piped))
					return candidate;
			}

			return candidates[^1];
		}

		internal static bool IsShadowedFor(string token, Type pipedType)
			=> Resolve(token, pipedType, piped: true) is { IsBuiltIn: false } && BuiltInEntries.ContainsKey(token);

		private static void ApplyPipedForm(string selectorPart, string? pipedText, Type? pipedType, List<PropertySelector> parameters, SelectorFactories factories)
		{
			if (pipedText is null)
				return;

			switch (factories.Piped)
			{
				case PipedForm.FirstArgument:
					parameters.Insert(0, new PipedValueSelector(pipedType, pipedText));
					break;
				case PipedForm.Rejected:
					var name = TokenName(selectorPart);
					var message = $"{name} takes no piped value, but '{pipedText}' is piped into it. Write it at the start of a chain: '{selectorPart}'.";
					throw new ArgumentException(factories.PipedHint is null ? message : $"{message} {factories.PipedHint}");
			}
		}

		private static string TokenName(string selectorPart) => PropertySelectorUtils.FunctionName(selectorPart);

		private static SelectorFactories BuildFactories(Type closedSelectorType)
		{
			if (!closedSelectorType.IsAssignableTo(typeof(PropertySelector)))
				throw new ArgumentException($"The provided type {closedSelectorType.FullName} is not a PropertySelector.");

			Func<PropertySelector>? createParameterless = null;
			var parameterlessConstructor = closedSelectorType.GetConstructor(Type.EmptyTypes);
			if (parameterlessConstructor is not null)
			{
				createParameterless = Expression.Lambda<Func<PropertySelector>>(
					Expression.New(parameterlessConstructor)).Compile();
			}

			Func<List<PropertySelector>, PropertySelector>? createWithParameters = null;
			var parametersConstructor = closedSelectorType.GetConstructor([typeof(List<PropertySelector>)]);
			if (parametersConstructor is not null)
			{
				var parametersArgument = Expression.Parameter(typeof(List<PropertySelector>), "parameters");
				createWithParameters = Expression.Lambda<Func<List<PropertySelector>, PropertySelector>>(
					Expression.New(parametersConstructor, parametersArgument), parametersArgument).Compile();
			}

			var attribute = closedSelectorType.GetCustomAttribute<SelectorTokenAttribute>();

			return new SelectorFactories(createParameterless, createWithParameters,
				attribute?.Piped ?? PipedForm.Target, attribute?.PipedHint, attribute?.Arguments ?? ArgumentScope.Root);
		}

		private sealed class TableKeyComparer : IEqualityComparer<(FunctionTable Table, Type? ElementType)>
		{
			internal static readonly TableKeyComparer Instance = new();

			public bool Equals((FunctionTable Table, Type? ElementType) x, (FunctionTable Table, Type? ElementType) y)
				=> ReferenceEquals(x.Table, y.Table) && x.ElementType == y.ElementType;

			public int GetHashCode((FunctionTable Table, Type? ElementType) key)
				=> HashCode.Combine(RuntimeHelpers.GetHashCode(key.Table), key.ElementType);
		}

		private static SelectorFactories TableFactories(FunctionTable table, Type? elementType) =>
			TableFactoryCache.GetOrAdd((table, elementType), static key =>
			{
				var (table, elementType) = key;
				var token = table.Name;
				var create = elementType is null
					? (string t, List<PropertySelector> p, FunctionTable f) => new TableFunctionSelector(t, p, f)
					: TableConstructors.GetOrAdd(elementType, static type => BuildTableConstructor(type));
				var options = table.Options;

				return new SelectorFactories(() => create(token, [], table), parameters => create(token, parameters, table),
					options.Piped, options.PipedHint, options.Arguments);
			});

		private static Func<string, List<PropertySelector>, FunctionTable, PropertySelector> BuildTableConstructor(Type elementType)
		{
			var constructor = typeof(TableFunctionSelector<>).MakeGenericType(elementType).GetConstructor(
				BindingFlags.NonPublic | BindingFlags.Instance, [typeof(string), typeof(List<PropertySelector>), typeof(FunctionTable)])!;
			var token = Expression.Parameter(typeof(string), "token");
			var parameters = Expression.Parameter(typeof(List<PropertySelector>), "parameters");
			var table = Expression.Parameter(typeof(FunctionTable), "table");

			return Expression.Lambda<Func<string, List<PropertySelector>, FunctionTable, PropertySelector>>(
				Expression.New(constructor, token, parameters, table), token, parameters, table).Compile();
		}

		private static PropertySelector CreateSelector(string selectorPart, List<PropertySelector> parameters, SelectorFactories factories, bool piped, SelectorRegistration entry)
		{
			var selector = Instantiate(selectorPart, parameters, factories);

			if (selector is IPipeableFunctionSelector function)
			{
				function.IsPiped = piped;
				function.HandlesNull = BehaviorOf(entry).HandlesNull;
			}

			if (entry.Table is { IsTyped: true })
				selector.PropertyAccess = TypedSignatures.Under(_activeFunctions?.Overrides, selector.PropertyAccess);

			if (entry.Table is { IsTyped: true } && parameters.Any(p => p.Type is { IsValueType: false } && TypedSignatures.MayBeNull(p)))
			{
				if (selector.PartType is { IsValueType: true } type)
					selector.NullLiftedType = SelectorExpressions.LiftToNullable(type);
				else
					selector.MayBeNull = true;
			}

			return selector;
		}

		private static void Rewrite(PropertySelector selector, string name, Type? subject)
		{
			if (SelectorPolicy.RewriteOf(name, subject) is not { } rewrite)
				return;

			var build = selector.PropertyAccess;
			selector.PropertyAccess = target =>
			{
				var built = build(target);
				var rewritten = rewrite(built) ?? throw new InvalidOperationException($"The rewrite of '{name}' returned null.");
				return rewritten.Type == built.Type
					? rewritten
					: throw new InvalidOperationException($"The rewrite of '{name}' returned {Metadata.TypeDisplay.Name(rewritten.Type)}; it must return {Metadata.TypeDisplay.Name(built.Type)}, the type the built-in built.");
			};
		}

		private static PropertySelector Instantiate(string selectorPart, List<PropertySelector> parameters, SelectorFactories factories)
		{
			if (parameters.Count > 0)
			{
				return factories.CreateWithParameters is not null
					? factories.CreateWithParameters(parameters)
					: throw new SelectorParseException($"{TokenName(selectorPart)} takes no arguments.", selectorPart, selectorPart.IndexOf('('), TokenName(selectorPart));
			}

			return factories.CreateParameterless is not null
				? factories.CreateParameterless()
				: throw new SelectorParseException($"{TokenName(selectorPart)} needs arguments.", selectorPart, 0, TokenName(selectorPart));
		}

		internal static bool IsRegistered(string token) => TryGetRegistration(TokenName(token), out _);

		internal static (bool HandlesNull, FunctionCategory Category) NullBehavior(string selectorPart, Type pipedType, bool piped)
			=> Resolve(TokenName(selectorPart), pipedType, piped) is { } chosen ? BehaviorOf(chosen.Entry) : (true, FunctionCategory.Other);

		private static (bool HandlesNull, FunctionCategory Category) BehaviorOf(SelectorRegistration entry) =>
			NullBehaviors.GetOrAdd(entry, static entry =>
			{
				if (entry.Table is { } table)
					return (table.Options.HandlesNull, table.Options.Category);

				var attribute = (entry.NonGenericSelectorType ?? entry.OpenGenericSelectorType)?.GetCustomAttribute<SelectorTokenAttribute>();
				return (attribute?.HandlesNull ?? false, attribute?.Category ?? FunctionCategory.Other);
			});

		private static readonly ConcurrentDictionary<SelectorRegistration, (bool HandlesNull, FunctionCategory Category)> NullBehaviors = new();

		internal sealed record RegisteredFunction(string Token, SelectorRegistration Registration, bool IsBuiltIn, FunctionSet? Set);

		internal static IReadOnlyList<RegisteredFunction> Snapshot() => Snapshot([]);

		internal static IReadOnlyList<RegisteredFunction> SnapshotWithActiveSets() => Snapshot(ActiveSets);

		private static int _version;
		private static SnapshotCache? _snapshot;

		internal sealed record SnapshotCache(int Version, RegisteredFunction[] Functions);

		private static void Changed() => Interlocked.Increment(ref _version);

		private static IReadOnlyList<RegisteredFunction> Snapshot(IReadOnlyList<FunctionSet> sets)
		{
			Initialize();

			if (sets.Count > 0)
				return Build(sets);

			ref var snapshot = ref _snapshot;
			if (_activeFunctions is { } carried)
				snapshot = ref carried.Snapshot;

			var version = Volatile.Read(ref _version);
			if (Volatile.Read(ref snapshot) is { } cached && cached.Version == version)
				return cached.Functions;

			var functions = Build(sets);
			Volatile.Write(ref snapshot, new SnapshotCache(version, functions));
			return functions;
		}

		private static RegisteredFunction[] Build(IReadOnlyList<FunctionSet> sets)
		{
			var all = (_activeFunctions?.All ?? []).Select(function => new RegisteredFunction(function.Name, function.Registration, false, null))
				.Concat(Entries.ToArray().Select(entry => new RegisteredFunction(entry.Key, entry.Value, false, null)))
				.Concat(sets.SelectMany(set => set.Entries.ToArray().Select(entry => new RegisteredFunction(entry.Key, entry.Value, false, set))))
				.Concat(BuiltInEntries.ToArray().Select(entry => new RegisteredFunction(entry.Key, entry.Value, true, null)));

			return [.. all.OrderBy(entry => entry.Token, StringComparer.Ordinal).ThenBy(entry => entry.IsBuiltIn)];
		}

		internal static bool TryGetMainRegistration(string token, [NotNullWhen(true)] out SelectorRegistration? registration, out bool isBuiltIn)
		{
			Initialize();

			isBuiltIn = false;
			if (Entries.TryGetValue(token, out registration))
				return true;

			isBuiltIn = BuiltInEntries.TryGetValue(token, out registration);
			return isBuiltIn;
		}

		internal static bool TryGetRegistration(string token, [NotNullWhen(true)] out SelectorRegistration? registration)
			=> (_activeFunctions is { } functions && functions.TryGet(token, out registration))
				|| TryGetAppRegistration(token, out registration) || BuiltInEntries.TryGetValue(token, out registration);

		private static bool TryGetAppRegistration(string token, [NotNullWhen(true)] out SelectorRegistration? registration)
		{
			Initialize();

			if (Entries.TryGetValue(token, out registration))
				return true;

			foreach (var active in ActiveSets)
			{
				if (active.Entries.TryGetValue(token, out registration))
					return true;
			}

			return false;
		}

		internal static bool IsBuiltIn(string token)
		{
			Initialize();

			return BuiltInEntries.ContainsKey(token);
		}

		internal static string? FindTokenIgnoringCase(string token)
		{
			Initialize();

			return (_activeFunctions?.All.Select(function => function.Name) ?? []).Concat(Entries.Keys).Concat(ActiveSets.SelectMany(set => set.Entries.Keys)).Concat(BuiltInEntries.Keys)
				.FirstOrDefault(key => string.Equals(key, token, StringComparison.OrdinalIgnoreCase));
		}

		internal static FunctionSet? SetNotOnWith(string token)
		{
			var sets = Sets.Values.Where(set => !ActiveSets.Contains(set) && set.Entries.ContainsKey(token)).ToList();
			return sets.FirstOrDefault(set => !string.IsNullOrWhiteSpace(set.Hint)) ?? sets.FirstOrDefault();
		}

		private static List<PropertySelector> ParseParameters(string selectorPart, Func<string, PropertySelector> parse)
			=> ParseParameters(selectorPart, (text, offset) => PropertySelectorUtils.ParseArgument(parse, selectorPart, text, offset));

		private static List<PropertySelector> ParseParameters(string selectorPart, Func<string, int, PropertySelector> parse)
		{
			PropertySelectorUtils.TryGetParameters(selectorPart, parse, out var parameters);
			return parameters;
		}

		private static PropertySelector ParseNonGeneric(string text) => (PropertySelector)text;

		private static PropertySelector ParseGeneric<TScope>(string text) => (PropertySelector<TScope>)text;

		private static readonly MethodInfo ParseGenericMethod =
			typeof(SelectorRegistry).GetMethod(nameof(ParseGeneric), BindingFlags.NonPublic | BindingFlags.Static)!;

		private static Func<string, PropertySelector> GenericArgumentParser(Type scopeType) =>
			GenericArgumentParserCache.GetOrAdd(scopeType, static type =>
				ParseGenericMethod.MakeGenericMethod(type).CreateDelegate<Func<string, PropertySelector>>());

		private static Type? MergeSlot(string token, Type? existing, Type? incoming)
		{
			if (incoming is null)
				return existing;
			if (existing is not null && existing != incoming)
				throw new InvalidOperationException($"The function '{token}' is already registered to {existing.FullName} and cannot be re-registered to {incoming.FullName}.");
			return incoming;
		}
	}
}
