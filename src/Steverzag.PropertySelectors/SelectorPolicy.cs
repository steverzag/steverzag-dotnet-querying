using System.Diagnostics.CodeAnalysis;
using System.Collections.Immutable;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Steverzag.PropertySelectors.Metadata;
using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors
{
	/// <summary>A member a selector reads, and where its value came from, as a <see cref="SelectorPolicy"/> predicate sees it.</summary>
	/// <param name="Type">
	/// The type the member is read on: the underlying type for a nullable value, and the element type for a collection
	/// projection.
	/// </param>
	/// <param name="Property">The member.</param>
	/// <param name="Source">
	/// The property the value was read from, or <see langword="null"/> when the member is read on the root, on a function
	/// result or on a literal. It carries across <c>|</c> and out of a parenthesized group.
	/// </param>
	/// <param name="SourceType">The type <paramref name="Source"/> was read on, or <see langword="null"/> when there is no source.</param>
	public sealed record MemberContext(Type Type, PropertyInfo Property, PropertyInfo? Source = null, Type? SourceType = null);

	/// <summary>A function or operator a selector uses, as a <see cref="SelectorPolicy"/> function rule sees it.</summary>
	/// <param name="Name">
	/// The function's name, such as <c>AddDays</c>, or the operator's symbol: <c>+</c>, <c>-</c>, <c>*</c>, <c>/</c>,
	/// <c>==</c>, <c>!=</c>, <c>&lt;</c>, <c>&gt;</c>, <c>&lt;=</c>, <c>&gt;=</c>, <c>&amp;&amp;</c>, <c>||</c> or <c>!</c>.
	/// A unary minus is <c>-</c>.
	/// </param>
	/// <param name="PipedType">
	/// The type of the value the function works on: the value piped into it, or its first argument when it's written
	/// without a pipe (<c>Round(Price, 2)</c>). An operator's is its left operand's. The underlying type for a nullable
	/// value. <see langword="null"/> for a function with none, such as <c>Now()</c>, and where the type isn't known yet.
	/// </param>
	/// <param name="IsBuiltIn">
	/// Whether the overloads that accept <paramref name="PipedType"/> are a built-in's rather than a function your app
	/// registered under the same name. Always <see langword="true"/> for an operator.
	/// </param>
	public sealed record FunctionContext(string Name, Type? PipedType, bool IsBuiltIn);

	/// <summary>
	/// Decides which members a selector may reach. The same policy hides members from <see cref="MemberExplorer{T}"/>
	/// and rejects them when <see cref="Parse{T}(string)"/> parses a selector.
	/// </summary>
	/// <remarks>
	/// A policy is immutable: every method returns a new one, and rules compose so the strictest wins. A hidden member is
	/// reported exactly like a missing one, so a client can't tell that it exists; the real reason is the error's
	/// <see cref="Exception.InnerException"/>. See <c>docs/property-selectors/guides/selector-policies.md</c>.
	/// </remarks>
	/// <example>
	/// <code>
	/// var policy = SelectorPolicy.All.Hide&lt;Person&gt;(p => p.PasswordHash);
	/// new MemberExplorer&lt;Person&gt;().Explore(4, policy);  // PasswordHash is left out
	/// policy.Parse&lt;Person&gt;("PasswordHash");              // SelectorParseException: not found
	/// </code>
	/// </example>
	public sealed class SelectorPolicy
	{
		private readonly Func<MemberContext, bool> _allows;

		[ThreadStatic]
		private static SelectorPolicy? _active;

		[ThreadStatic]
		private static (PropertyInfo Property, Type Type)? _pipedSource;

		private static readonly ConditionalWeakTable<PropertySelector, Tuple<PropertyInfo, Type>> LastMembers = new();

		private readonly SelectorMembers? _members;

		private readonly Func<FunctionContext, bool>? _allowsFunction;

		private readonly ImmutableArray<BuiltInRewrite> _rewrites;

		private readonly Func<Type, PropertyInfo, bool>? _mayBeNull;

		private sealed record BuiltInRewrite(string Name, Func<Type?, bool> AppliesTo, Func<Expression, Expression> Rewrite);

		private SelectorPolicy(Func<MemberContext, bool> allows, bool isAll = false, SelectorMembers? members = null, Func<FunctionContext, bool>? allowsFunction = null,
			ImmutableArray<BuiltInRewrite> rewrites = default, Func<Type, PropertyInfo, bool>? mayBeNull = null, ImmutableHashSet<Type>? inlined = null, SelectorFunctions? functions = null)
		{
			Functions = functions is { IsEmpty: false } ? functions : null;
			_rewrites = rewrites.IsDefault ? [] : rewrites;
			_allows = allows;
			_inlined = inlined is { Count: > 0 } ? inlined : null;
			IsAll = isAll && members is null && allowsFunction is null && _rewrites.IsEmpty && mayBeNull is null && _inlined is null && Functions is null;
			_mayBeNull = mayBeNull;
			_members = members;
			_allowsFunction = allowsFunction;
		}

		internal SelectorMembers? Members => _members;

		internal SelectorFunctions? Functions { get; }

		/// <summary>A policy that allows every member. It is the default wherever a policy is optional.</summary>
		public static SelectorPolicy All { get; } = new(_ => true, isAll: true);

		/// <summary>Whether this policy is <see cref="All"/>, which allows every member and every function, rewrites none, and adds or overrides none.</summary>
		public bool IsAll { get; }

		/// <summary>Whether the policy allows a member read on the root, with no source.</summary>
		/// <param name="type">The type the member is read on.</param>
		/// <param name="property">The member.</param>
		/// <returns><see langword="true"/> if the member is allowed.</returns>
		public bool Allows(Type type, PropertyInfo property)
		{
			ArgumentNullException.ThrowIfNull(type);
			ArgumentNullException.ThrowIfNull(property);
			return _allows(new MemberContext(type, property));
		}

		/// <summary>Whether the policy allows a member, given where its value came from.</summary>
		/// <param name="context">The member and its source.</param>
		/// <returns><see langword="true"/> if the member is allowed.</returns>
		public bool Allows(MemberContext context)
		{
			ArgumentNullException.ThrowIfNull(context);
			return _allows(context);
		}

		/// <summary>Returns a policy that also hides every member the predicate matches.</summary>
		/// <param name="hide">
		/// Receives the type the member is read on and the member, and returns <see langword="true"/> to hide it. A predicate
		/// that checks only the name applies to every type with a member of that name.
		/// </param>
		/// <returns>A new policy; this one is unchanged.</returns>
		/// <example><code>SelectorPolicy.All.Except((_, p) => p.IsDefined(typeof(SensitiveAttribute)))</code></example>
		public SelectorPolicy Except(Func<Type, PropertyInfo, bool> hide)
		{
			ArgumentNullException.ThrowIfNull(hide);
			return Except(context => hide(context.Type, context.Property));
		}

		/// <summary>Returns a policy that also hides every member the predicate matches, which can look at the member's source.</summary>
		/// <param name="hide">Receives the member and where its value came from, and returns <see langword="true"/> to hide it.</param>
		/// <returns>A new policy; this one is unchanged.</returns>
		/// <example><code>SelectorPolicy.All.Except(c => c.Source?.Name == "Address") // everything behind any Address property</code></example>
		public SelectorPolicy Except(Func<MemberContext, bool> hide)
		{
			ArgumentNullException.ThrowIfNull(hide);
			var allows = _allows;
			return new(context => allows(context) && !hide(context), members: _members, allowsFunction: _allowsFunction, rewrites: _rewrites, mayBeNull: _mayBeNull, inlined: _inlined, functions: Functions);
		}

		/// <summary>Returns a policy that allows only the members the predicate matches, among those this one allows.</summary>
		/// <param name="allow">Receives the type the member is read on and the member, and returns <see langword="true"/> to allow it.</param>
		/// <returns>A new policy; this one is unchanged.</returns>
		public SelectorPolicy Only(Func<Type, PropertyInfo, bool> allow)
		{
			ArgumentNullException.ThrowIfNull(allow);
			return Only(context => allow(context.Type, context.Property));
		}

		/// <summary>
		/// Returns a policy that allows only the members the predicate matches, among those this one allows. The predicate
		/// can look at the member's source.
		/// </summary>
		/// <param name="allow">Receives the member and where its value came from, and returns <see langword="true"/> to allow it.</param>
		/// <returns>A new policy; this one is unchanged.</returns>
		public SelectorPolicy Only(Func<MemberContext, bool> allow)
		{
			ArgumentNullException.ThrowIfNull(allow);
			var allows = _allows;
			return new(context => allows(context) && allow(context), members: _members, allowsFunction: _allowsFunction, rewrites: _rewrites, mayBeNull: _mayBeNull, inlined: _inlined, functions: Functions);
		}

		/// <summary>Whether the policy allows a function or an operator.</summary>
		/// <param name="context">The function's name, the type of the value it works on, and whether it's a built-in.</param>
		/// <returns><see langword="true"/> if it's allowed.</returns>
		public bool Allows(FunctionContext context)
		{
			ArgumentNullException.ThrowIfNull(context);
			return _allowsFunction?.Invoke(context) ?? true;
		}

		/// <summary>
		/// Returns a policy that also hides every function and operator the predicate matches, for the piped types it
		/// matches. Operators are named by their symbol (<c>c.Name == "/"</c>).
		/// </summary>
		/// <remarks>
		/// A hidden function is reported as not available for that type, not as unknown, and completion, the catalog and
		/// descriptions leave it out. A rule that checks only the name hides your own function of that name too; check
		/// <see cref="FunctionContext.IsBuiltIn"/> to hide the built-in alone.
		/// </remarks>
		/// <param name="hide">Receives the function and the type of the value it works on, and returns <see langword="true"/> to hide it.</param>
		/// <returns>A new policy; this one is unchanged.</returns>
		/// <example><code>SelectorPolicy.All.ExceptFunctions(f => f.Name == "AddDays" &amp;&amp; f.PipedType == typeof(DateTimeOffset))</code></example>
		public SelectorPolicy ExceptFunctions(Func<FunctionContext, bool> hide)
		{
			ArgumentNullException.ThrowIfNull(hide);
			var allows = _allowsFunction;
			return new(_allows, members: _members, allowsFunction: allows is null ? context => !hide(context) : context => allows(context) && !hide(context), rewrites: _rewrites, mayBeNull: _mayBeNull, inlined: _inlined, functions: Functions);
		}

		/// <summary>
		/// Returns a policy that allows only the functions and operators the predicate matches, among those this one allows.
		/// </summary>
		/// <param name="allow">Receives the function and the type of the value it works on, and returns <see langword="true"/> to allow it.</param>
		/// <returns>A new policy; this one is unchanged.</returns>
		/// <example><code>SelectorPolicy.All.OnlyFunctions(f => f.Name is "Round" or "Sum" or "+" or "-")</code></example>
		public SelectorPolicy OnlyFunctions(Func<FunctionContext, bool> allow)
		{
			ArgumentNullException.ThrowIfNull(allow);
			var allows = _allowsFunction;
			return new(_allows, members: _members, allowsFunction: allows is null ? allow : context => allows(context) && allow(context), rewrites: _rewrites, mayBeNull: _mayBeNull, inlined: _inlined, functions: Functions);
		}

		/// <summary>
		/// Returns a policy that also counts the members the predicate matches as possibly <see langword="null"/>, whatever
		/// their type and nullable annotation say. A value read through such a member propagates <see langword="null"/>, as
		/// through <c>?.</c>: a value type behind it reads as nullable (<c>Shipment.ShippedAt</c> as <c>DateTime?</c>).
		/// </summary>
		/// <remarks>
		/// For code without nullable annotations, where a reference reads as never <see langword="null"/>, such as an optional
		/// navigation of an EF Core model. It hides nothing. Combined with <see cref="And"/>, a member is possibly
		/// <see langword="null"/> when either policy says so.
		/// </remarks>
		/// <param name="mayBeNull">Receives the type the member is read on and the member, and returns <see langword="true"/>
		/// when its value can be <see langword="null"/>.</param>
		/// <returns>A new policy; this one is unchanged. It isn't <see cref="IsAll"/>.</returns>
		/// <example><code>policy.MayBeNull((type, property) => type == typeof(Order) &amp;&amp; property.Name == nameof(Order.Shipment))</code></example>
		public SelectorPolicy MayBeNull(Func<Type, PropertyInfo, bool> mayBeNull)
		{
			ArgumentNullException.ThrowIfNull(mayBeNull);
			var previous = _mayBeNull;
			return new(_allows, members: _members, allowsFunction: _allowsFunction, rewrites: _rewrites,
				mayBeNull: previous is null ? mayBeNull : (type, property) => previous(type, property) || mayBeNull(type, property), inlined: _inlined, functions: Functions);
		}

		/// <summary>
		/// Returns a policy that writes the values a client sends of <paramref name="types"/> (literals in a condition, request
		/// values) into the query as constants, not parameters: for an engine that gives such a parameter a fixed precision and
		/// would round the value, such as SQL Server's <c>decimal(18,2)</c>. Each distinct value then compiles its own query.
		/// </summary>
		/// <remarks>
		/// Only the types in <see cref="InlinableTypes"/> can be inlined; a nullable type counts as its underlying type.
		/// </remarks>
		/// <param name="types">The types whose values are written as constants.</param>
		/// <returns>A new policy; this one is unchanged. It isn't <see cref="IsAll"/>.</returns>
		/// <exception cref="ArgumentException">A type isn't in <see cref="InlinableTypes"/>.</exception>
		/// <example><code>policy.InlineValuesOf(typeof(decimal))</code></example>
		public SelectorPolicy InlineValuesOf(params Type[] types)
		{
			ArgumentNullException.ThrowIfNull(types);
			var inlined = _inlined ?? [];
			foreach (var type in types)
			{
				ArgumentNullException.ThrowIfNull(type, nameof(types));
				var underlying = Nullable.GetUnderlyingType(type) ?? type;
				if (!InlinableTypes.Contains(underlying))
				{
					throw new ArgumentException(
						$"{Metadata.TypeDisplay.Name(type)} values can't be inlined; the types that can are {string.Join(", ", InlinableTypes.Select(Metadata.TypeDisplay.Name))}.",
						nameof(types));
				}
				inlined = inlined.Add(underlying);
			}
			return new(_allows, members: _members, allowsFunction: _allowsFunction, rewrites: _rewrites, mayBeNull: _mayBeNull, inlined: inlined, functions: Functions);
		}

		/// <summary>The types whose values are written into the query as constants (<see cref="InlineValuesOf"/>).</summary>
		public IReadOnlySet<Type> InlinedTypes => _inlined ?? ImmutableHashSet<Type>.Empty;

		/// <summary>The types <see cref="InlineValuesOf"/> accepts: <see cref="decimal"/>.</summary>
		public static IReadOnlySet<Type> InlinableTypes { get; } = ImmutableHashSet.Create(typeof(decimal));

		private readonly ImmutableHashSet<Type>? _inlined;

		/// <summary>
		/// Returns a policy that rewrites what a built-in function builds, for the piped types <paramref name="appliesTo"/>
		/// matches: for an engine that can't run the built-in's expression but can run an equivalent one.
		/// </summary>
		/// <remarks>
		/// The rewrite gets the expression the built-in built for one call, arguments included, and nothing else of the
		/// selector. It applies when a selector is parsed under this policy, so the parsed selector keeps it wherever it's
		/// built. Your own function of the same name isn't rewritten. Several rewrites of one function run in the order
		/// they were added.
		/// </remarks>
		/// <param name="name">The built-in's name, such as <c>DiffDays</c>.</param>
		/// <param name="appliesTo">
		/// Receives the type of the value the function works on, as <see cref="FunctionContext.PipedType"/> has it, and
		/// returns <see langword="true"/> to rewrite the call.
		/// </param>
		/// <param name="rewrite">Receives the built expression and returns the one to use, of the same type.</param>
		/// <returns>A new policy; this one is unchanged. It isn't <see cref="IsAll"/>.</returns>
		/// <exception cref="ArgumentException"><paramref name="name"/> is empty.</exception>
		/// <example><code>SelectorPolicy.All.RewriteBuiltIn("Round", type => type == typeof(decimal), e => new DecimalAsDouble().Visit(e))</code></example>
		public SelectorPolicy RewriteBuiltIn(string name, Func<Type?, bool> appliesTo, Func<Expression, Expression> rewrite)
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(name);
			ArgumentNullException.ThrowIfNull(appliesTo);
			ArgumentNullException.ThrowIfNull(rewrite);
			return new(_allows, members: _members, allowsFunction: _allowsFunction, rewrites: _rewrites.Add(new(name, appliesTo, rewrite)), mayBeNull: _mayBeNull, inlined: _inlined, functions: Functions);
		}

		/// <summary>
		/// Returns a policy that allows what both this one and <paramref name="other"/> allow, with the members, functions and
		/// rewrites of both. This policy's rewrites run first, and <paramref name="other"/>'s override of a function wins.
		/// </summary>
		/// <param name="other">The other policy, such as a preset's.</param>
		/// <returns>A new policy; neither is changed.</returns>
		/// <exception cref="ArgumentException">Both policies have a member of the same name on the same type, or different functions of the same name.</exception>
		public SelectorPolicy And(SelectorPolicy other)
		{
			ArgumentNullException.ThrowIfNull(other);
			if (other.IsAll)
				return this;
			if (IsAll)
				return other;

			var allows = _allows;
			var otherAllows = other._allows;
			var allowsFunction = _allowsFunction;
			var otherAllowsFunction = other._allowsFunction;
			var members = _members is null ? other._members : other._members is null ? _members : _members.Merge(other._members);
			return new(context => allows(context) && otherAllows(context), members: members,
				allowsFunction: allowsFunction is null ? otherAllowsFunction
					: otherAllowsFunction is null ? allowsFunction
					: context => allowsFunction(context) && otherAllowsFunction(context),
				rewrites: _rewrites.AddRange(other._rewrites),
				mayBeNull: _mayBeNull is not { } mayBeNull ? other._mayBeNull
					: other._mayBeNull is not { } otherMayBeNull ? mayBeNull
					: (type, property) => mayBeNull(type, property) || otherMayBeNull(type, property),
				inlined: _inlined is null ? other._inlined : other._inlined is null ? _inlined : _inlined.Union(other._inlined),
				functions: other.Functions is null ? Functions : (Functions ?? SelectorFunctions.Empty).And(other.Functions));
		}

		/// <summary>
		/// Returns a policy with the same rules that also resolves <paramref name="members"/>: members the types don't declare,
		/// written like properties. Rules see each one as a read-only property declared on its row type.
		/// </summary>
		/// <param name="members">The members. They are added to those this policy already has.</param>
		/// <returns>A new policy; this one is unchanged. It isn't <see cref="IsAll"/>.</returns>
		/// <exception cref="ArgumentException">A member's name is already used by a member of the same type in this policy.</exception>
		/// <example><code>SelectorPolicy.All.WithMembers(SelectorMembers.Empty.Add&lt;Contact, IQueryable&lt;WebVisit&gt;&gt;("Visits", c => visits.Where(v => v.ContactId == c.Id)))</code></example>
		public SelectorPolicy WithMembers(SelectorMembers members)
		{
			ArgumentNullException.ThrowIfNull(members);
			if (members.IsEmpty)
				return this;
			return new(_allows, IsAll, _members is null ? members : _members.Merge(members), _allowsFunction, _rewrites, _mayBeNull, _inlined, Functions);
		}

		/// <summary>
		/// Returns a policy with the same rules whose selectors can also call <paramref name="functions"/>, like built-ins.
		/// Selectors parsed under another policy, or under none, don't see them.
		/// </summary>
		/// <remarks>
		/// Completion and <see cref="Metadata.FunctionCatalog.After(Type, SelectorPolicy)"/> list them under this policy, and
		/// function rules see them with <see cref="FunctionContext.IsBuiltIn"/> <see langword="false"/>. Under the name of a
		/// built-in, or of a function in <see cref="SelectorRegistry"/>, yours is used for the first arguments it accepts.
		/// </remarks>
		/// <param name="functions">The functions. They are added to those this policy already has; the same one twice counts once.</param>
		/// <returns>A new policy; this one is unchanged. It isn't <see cref="IsAll"/>.</returns>
		/// <exception cref="ArgumentException">The policy has another function of the same name, or of one that differs only by case.</exception>
		/// <example><code>SelectorPolicy.All.WithFunctions(RoundAway)</code></example>
		public SelectorPolicy WithFunctions(params SelectorFunction[] functions)
		{
			ArgumentNullException.ThrowIfNull(functions);
			foreach (var function in functions)
				ArgumentNullException.ThrowIfNull(function, nameof(functions));
			if (functions.Length == 0)
				return this;
			return new(_allows, members: _members, allowsFunction: _allowsFunction, rewrites: _rewrites, mayBeNull: _mayBeNull, inlined: _inlined,
				functions: (Functions ?? SelectorFunctions.Empty).With(functions));
		}

		/// <summary>
		/// Returns a policy that runs <paramref name="body"/> instead of one overload of <paramref name="function"/>: for a
		/// database that can't run the function's own lambda, or runs it differently.
		/// </summary>
		/// <remarks>
		/// It replaces only a call that reads a row. One that doesn't, such as <c>RoundAway(2.5, 0)</c>, is computed in .NET, so
		/// it keeps the function's own lambda. It doesn't add the function: <see cref="WithFunctions"/> does. Overriding an
		/// overload again replaces the previous override.
		/// </remarks>
		/// <param name="function">The function, from <see cref="SelectorFunction.Define"/>.</param>
		/// <param name="body">A lambda with the parameter types and the result type of the overload it replaces.</param>
		/// <returns>A new policy; this one is unchanged. It isn't <see cref="IsAll"/>.</returns>
		/// <exception cref="ArgumentException">
		/// The function has no overload with these parameter types, the result type is another, or the overload has no parameters.
		/// </exception>
		/// <example><code>policy.OverrideFunction(RoundAway, (decimal value, int digits) => Math.Round(value, digits))</code></example>
		public SelectorPolicy OverrideFunction(SelectorFunction function, LambdaExpression body)
		{
			ArgumentNullException.ThrowIfNull(function);
			return new(_allows, members: _members, allowsFunction: _allowsFunction, rewrites: _rewrites, mayBeNull: _mayBeNull, inlined: _inlined,
				functions: (Functions ?? SelectorFunctions.Empty).With(function.Override(body)));
		}

		/// <summary>
		/// Returns a policy with several rules for one type, named with lambdas. The rules cover <typeparamref name="T"/> and
		/// types derived from it; other types are left alone.
		/// </summary>
		/// <typeparam name="T">The type the rules apply to.</typeparam>
		/// <param name="configure">Adds the rules, such as <c>r => r.Hide(x => x.A).Only(x => x.B, x => x.C)</c>.</param>
		/// <returns>A new policy; this one is unchanged.</returns>
		/// <exception cref="ArgumentException">A lambda doesn't read one property of its parameter directly.</exception>
		public SelectorPolicy For<T>(Action<MemberRulesBuilder<T>> configure)
		{
			ArgumentNullException.ThrowIfNull(configure);
			var builder = new MemberRulesBuilder<T>();
			configure(builder);
			return Only(builder.Build());
		}

		/// <summary>
		/// Returns a policy that also hides the named members of <typeparamref name="T"/>. Hiding a navigation also hides
		/// everything behind it.
		/// </summary>
		/// <typeparam name="T">The type whose members are hidden, along with types derived from it.</typeparam>
		/// <param name="members">The members, each a lambda that reads one property of its parameter, such as <c>x => x.PasswordHash</c>.</param>
		/// <returns>A new policy; this one is unchanged.</returns>
		/// <exception cref="ArgumentException">No member is named, or a lambda doesn't read one property of its parameter directly.</exception>
		public SelectorPolicy Hide<T>(params Expression<Func<T, object?>>[] members) => For<T>(rules => rules.Hide(members));

		/// <summary>
		/// Returns a policy in which the named members are the only ones reachable on <typeparamref name="T"/>. Other types
		/// are left alone.
		/// </summary>
		/// <typeparam name="T">The type whose members are restricted, along with types derived from it.</typeparam>
		/// <param name="members">The members, each a lambda that reads one property of its parameter, such as <c>x => x.Name</c>.</param>
		/// <returns>A new policy; this one is unchanged.</returns>
		/// <exception cref="ArgumentException">No member is named, or a lambda doesn't read one property of its parameter directly.</exception>
		public SelectorPolicy Only<T>(params Expression<Func<T, object?>>[] members) => For<T>(rules => rules.Only(members));

		/// <summary>Returns a policy with the rules of each <see cref="MemberRules"/> class added.</summary>
		/// <param name="rules">The rules, such as one class per entity.</param>
		/// <returns>A new policy; this one is unchanged.</returns>
		public SelectorPolicy WithRules(params MemberRules[] rules)
		{
			ArgumentNullException.ThrowIfNull(rules);
			var policy = this;
			foreach (var rule in rules)
			{
				ArgumentNullException.ThrowIfNull(rule, nameof(rules));
				policy = rule.ApplyTo(policy);
			}
			return policy;
		}

		/// <summary>
		/// Returns a policy with the rules of every concrete <see cref="MemberRules{T}"/> class in an assembly that has a
		/// public parameterless constructor.
		/// </summary>
		/// <param name="assembly">The assembly to scan, such as <c>typeof(Program).Assembly</c>.</param>
		/// <returns>A new policy; this one is unchanged.</returns>
		[RequiresUnreferencedCode(TrimmingMessages.Unreferenced), RequiresDynamicCode(TrimmingMessages.Dynamic)]
		public SelectorPolicy WithRulesFromAssembly(Assembly assembly)
		{
			ArgumentNullException.ThrowIfNull(assembly);
			var rules = assembly.GetTypes()
				.Where(type => !type.IsAbstract && !type.ContainsGenericParameters && type.IsAssignableTo(typeof(MemberRules)) && type.GetConstructor(Type.EmptyTypes) is not null)
				.OrderBy(type => type.FullName, StringComparer.Ordinal)
				.Select(type => (MemberRules)Activator.CreateInstance(type)!);
			return WithRules([.. rules]);
		}

		/// <summary>
		/// Parses a selector in the generic form and checks every property it reads against this policy: in the head, after
		/// a pipe, in function arguments and in arithmetic.
		/// </summary>
		/// <remarks>The policy applies only here. A plain parse and the non-generic form don't check members.</remarks>
		/// <typeparam name="T">The type the selector starts from.</typeparam>
		/// <param name="selector">The selector text.</param>
		/// <returns>The parsed selector.</returns>
		/// <exception cref="SelectorParseException">
		/// The selector reads a hidden member, reported as "not found", or it's invalid for another reason, which is reported first.
		/// </exception>
		public PropertySelector<T> Parse<T>(string selector) => Parse<T>(selector, SelectorNames.Empty);

		/// <summary>
		/// Parses selector text against <typeparamref name="T"/> under this policy, resolving each <c>:name</c> it uses from
		/// <paramref name="names"/>.
		/// </summary>
		/// <remarks>What a name stands for isn't checked against the policy: the caller supplied it.</remarks>
		/// <typeparam name="T">The type the selector starts from.</typeparam>
		/// <param name="selector">The selector text, such as <c>Quantity / :total * 100</c>.</param>
		/// <param name="names">The names the selector may use.</param>
		/// <returns>The parsed selector.</returns>
		/// <exception cref="SelectorParseException">
		/// The selector reads a hidden member, reported as "not found", uses a name <paramref name="names"/> doesn't have, or
		/// it's invalid for another reason.
		/// </exception>
		public PropertySelector<T> Parse<T>(string selector, SelectorNames names)
		{
			ArgumentNullException.ThrowIfNull(names);
			return SelectorRegistry.With(this, null, () => ParseWithActiveSets<T>(selector, names));
		}

		/// <summary>
		/// Parses selector text against <typeparamref name="T"/> under this policy, resolving each <c>:name</c> from
		/// <paramref name="names"/>, with the functions of <paramref name="sets"/> turned on.
		/// </summary>
		/// <remarks>
		/// A function in a set that isn't turned on is an unknown function.
		/// </remarks>
		/// <typeparam name="T">The type the selector starts from.</typeparam>
		/// <param name="selector">The selector text.</param>
		/// <param name="names">The names the selector may use; <see cref="SelectorNames.Empty"/> for none.</param>
		/// <param name="sets">The function sets to turn on, from <see cref="SelectorRegistry.Set{TKey}"/>.</param>
		/// <returns>The parsed selector.</returns>
		/// <exception cref="ArgumentException">Two of the sets have a function with the same name.</exception>
		/// <exception cref="SelectorParseException">
		/// The selector reads a hidden member, uses a name <paramref name="names"/> doesn't have, or it's invalid for another reason.
		/// </exception>
		public PropertySelector<T> Parse<T>(string selector, SelectorNames names, params FunctionSet[] sets)
		{
			ArgumentNullException.ThrowIfNull(names);
			ArgumentNullException.ThrowIfNull(sets);
			return SelectorRegistry.With(this, sets, () => ParseWithActiveSets<T>(selector, names));
		}

		internal PropertySelector<T> ParseWithActiveSets<T>(string selector, SelectorNames names)
		{
			var previous = _active;
			var previousSource = _pipedSource;
			_active = IsAll ? null : this;
			_pipedSource = null;
			try
			{
				return ValueSelectors.ParameterValue.Using(_inlined, () => NullPropagation.UsingHint(_mayBeNull, () => SelectorMembers.Using(_members, () => SelectorNames.Using(names, () => (PropertySelector<T>)selector))));
			}
			finally
			{
				_active = previous;
				_pipedSource = previousSource;
			}
		}

		/// <summary>
		/// Answers "what can be written next?" for selector text being typed: the members, and after a <c>|</c> the
		/// functions, that can follow it, under this policy.
		/// </summary>
		/// <remarks>
		/// The selector being completed is the one the text ends in: the whole text, or the current function argument or
		/// arithmetic operand, read against the root or, for an argument, against the function's argument scope
		/// (<see cref="SelectorContinuations.Argument"/>). It is split at its last <c>|</c> or <c>.</c> outside
		/// parentheses. The part before it is parsed as <see cref="Parse{T}(string)"/> would, and its built type decides
		/// what follows; the part after it is returned as <see cref="SelectorContinuations.Partial"/> without narrowing the
		/// lists. A member is listed only when the prefix with that member parses under this policy. Inside a string
		/// literal nothing is offered. Use <see cref="All"/> for the unfiltered answer.
		/// </remarks>
		/// <typeparam name="T">The type the selector starts from.</typeparam>
		/// <param name="prefix">The text typed so far, such as <c>Reviews|First()|</c> or <c>Reviews|OrderByDescending(Cre</c>.</param>
		/// <returns>What can follow the prefix.</returns>
		/// <exception cref="SelectorParseException">
		/// The part before the last separator isn't a valid selector under this policy, or a function the text is inside of,
		/// or its piped value, isn't valid.
		/// </exception>
		/// <example>
		/// <code>
		/// var next = policy.Complete&lt;Product&gt;("Reviews|First()|");
		/// // next.ChainType is ProductReview; next.Members has Stars, Customer, …; next.Functions has Coalesce().
		/// </code>
		/// </example>
		public SelectorContinuations Complete<T>(string prefix) => SelectorRegistry.With(this, null, () => SelectorCompletion.NextOf<T>(this, prefix));

		/// <summary>The non-generic form of <see cref="Complete{T}(string)"/>, for a root type known only at run time.</summary>
		/// <param name="root">The type the selector starts from.</param>
		/// <param name="prefix">The text typed so far.</param>
		/// <returns>What can follow the prefix.</returns>
		/// <exception cref="SelectorParseException">The text being completed, or a function it is inside of, isn't valid under this policy.</exception>
		public SelectorContinuations Complete(Type root, string prefix) => SelectorRegistry.With(this, null, () => SelectorCompletion.Next(this, root, prefix));

		/// <summary>
		/// Answers "what can be written next?" as <see cref="Complete{T}(string)"/> does, with the functions of
		/// <paramref name="sets"/> turned on.
		/// </summary>
		/// <remarks>
		/// The prefix parses with the sets on, so it may already use their functions. The functions offered are every one
		/// valid at that point, from the main registry and the sets; <see cref="FunctionMatch.Set"/> says which set each
		/// comes from, <see langword="null"/> for the main registry.
		/// </remarks>
		/// <typeparam name="T">The type the selector starts from.</typeparam>
		/// <param name="prefix">The text typed so far.</param>
		/// <param name="sets">The function sets to turn on.</param>
		/// <returns>What can follow the prefix.</returns>
		/// <exception cref="ArgumentException">Two of the sets have a function with the same name.</exception>
		/// <exception cref="SelectorParseException">The text being completed, or a function it is inside of, isn't valid under this policy.</exception>
		public SelectorContinuations CompleteWith<T>(string prefix, params FunctionSet[] sets)
		{
			ArgumentNullException.ThrowIfNull(sets);
			return SelectorRegistry.With(this, sets, () => SelectorCompletion.NextOf<T>(this, prefix));
		}

		/// <summary>The non-generic form of <see cref="CompleteWith{T}(string, FunctionSet[])"/>, for a root type known only at run time.</summary>
		/// <param name="root">The type the selector starts from.</param>
		/// <param name="prefix">The text typed so far.</param>
		/// <param name="sets">The function sets to turn on.</param>
		/// <returns>What can follow the prefix.</returns>
		/// <exception cref="ArgumentException">Two of the sets have a function with the same name.</exception>
		/// <exception cref="SelectorParseException">The text being completed, or a function it is inside of, isn't valid under this policy.</exception>
		public SelectorContinuations CompleteWith(Type root, string prefix, params FunctionSet[] sets)
		{
			ArgumentNullException.ThrowIfNull(sets);
			return SelectorRegistry.With(this, sets, () => SelectorCompletion.Next(this, root, prefix));
		}

		/// <summary>
		/// Answers "what can be written next?" as <see cref="Complete{T}(string)"/> does, for text that may use
		/// <paramref name="names"/> (<c>:total</c>): they are listed where a selector starts, and <c>:total|</c> is completed by
		/// the type of its value.
		/// </summary>
		/// <typeparam name="T">The type the selector starts from.</typeparam>
		/// <param name="prefix">The text typed so far, such as <c>Quantity / :total|</c>.</param>
		/// <param name="names">The names the text may use, listed in <see cref="SelectorContinuations.Names"/>.</param>
		/// <param name="sets">The function sets to turn on.</param>
		/// <returns>What can follow the prefix.</returns>
		/// <exception cref="ArgumentException">Two of the sets have a function with the same name.</exception>
		/// <exception cref="SelectorParseException">The text being completed, or a function it is inside of, isn't valid under this policy.</exception>
		public SelectorContinuations Complete<T>(string prefix, SelectorNames names, params FunctionSet[] sets) => Complete(typeof(T), prefix, names, sets);

		/// <summary>The non-generic form of <see cref="Complete{T}(string, SelectorNames, FunctionSet[])"/>, for a root type known only at run time.</summary>
		/// <param name="root">The type the selector starts from.</param>
		/// <param name="prefix">The text typed so far.</param>
		/// <param name="names">The names the text may use, listed in <see cref="SelectorContinuations.Names"/>.</param>
		/// <param name="sets">The function sets to turn on.</param>
		/// <returns>What can follow the prefix.</returns>
		/// <exception cref="ArgumentException">Two of the sets have a function with the same name.</exception>
		/// <exception cref="SelectorParseException">The text being completed, or a function it is inside of, isn't valid under this policy.</exception>
		public SelectorContinuations Complete(Type root, string prefix, SelectorNames names, params FunctionSet[] sets)
		{
			ArgumentNullException.ThrowIfNull(names);
			ArgumentNullException.ThrowIfNull(sets);
			return SelectorNames.Using(names, () => SelectorRegistry.With(this, sets.Length == 0 ? null : sets, () => SelectorCompletion.Next(this, root, prefix)));
		}

		internal static bool IsActive => _active is not null;

		internal static void PipeFrom(PropertySelector? previous)
		{
			if (_active is null)
				return;

			_pipedSource = previous is not null && LastMembers.TryGetValue(previous, out var last) ? (last.Item1, last.Item2) : null;
		}

		internal static (PropertyInfo Property, Type Type)? TakePipedSource()
		{
			var source = _pipedSource;
			_pipedSource = null;
			return source;
		}

		internal static void Remember(PropertySelector selector, PropertyInfo property, Type type)
		{
			if (_active is not null)
				LastMembers.AddOrUpdate(selector, Tuple.Create(property, type));
		}

		internal static void Check(Type type, PropertyInfo property, (PropertyInfo Property, Type Type)? source, string propertyPath, int offset)
		{
			if (_active is { } policy && !policy._allows(new MemberContext(type, property, source?.Property, source?.Type)))
			{
				var reason = source is { } from && policy._allows(new MemberContext(type, property))
					? $"Property '{property.Name}' on '{TypeDisplay.Name(type)}' is not allowed after '{from.Property.Name}'."
					: $"Property '{property.Name}' on '{TypeDisplay.Name(type)}' is not allowed.";
				throw TypesExtensions.PropertyNotFound(property.Name, type, propertyPath, offset,
					new SelectorParseException(reason, propertyPath, offset, property.Name), source);
			}
		}

		internal static FunctionContext FunctionContextOf(string name, Type? pipedType, bool isBuiltIn)
			=> new(name, pipedType is null ? null : Nullable.GetUnderlyingType(pipedType) ?? pipedType, isBuiltIn);

		internal bool AllowsFunction(string name, Type? pipedType, bool isBuiltIn)
			=> _allowsFunction is null || _allowsFunction(FunctionContextOf(name, pipedType, isBuiltIn));

		internal static void CheckFunction(string name, Type? pipedType, bool isBuiltIn, string selectorPart)
		{
			if (_active is { } policy && !policy.AllowsFunction(name, pipedType, isBuiltIn))
				throw new SelectorParseException(NotAvailable(name, pipedType), selectorPart, 0, name);
		}

		internal static Func<Expression, Expression>? RewriteOf(string name, Type? pipedType)
		{
			if (_active is not { _rewrites.IsEmpty: false } policy)
				return null;

			var type = pipedType is null ? null : Nullable.GetUnderlyingType(pipedType) ?? pipedType;
			Func<Expression, Expression>? result = null;
			foreach (var rule in policy._rewrites)
			{
				if (!string.Equals(rule.Name, name, StringComparison.Ordinal) || !rule.AppliesTo(type))
					continue;
				var rewrite = rule.Rewrite;
				var previous = result;
				result = previous is null ? rewrite : expression => rewrite(previous(expression));
			}
			return result;
		}

		internal static string? CheckOperator(string symbol, Type? leftType)
			=> _active is { } policy && !policy.AllowsFunction(symbol, leftType, isBuiltIn: true) ? NotAvailable(symbol, leftType) : null;

		internal static string NotAvailable(string name, Type? pipedType)
		{
			var type = pipedType is null ? null : Nullable.GetUnderlyingType(pipedType) ?? pipedType;
			return type is null
				? $"'{name}' isn't available here."
				: $"'{name}' isn't available for {TypeNames.WithArticle(type)} value.";
		}

		internal static bool Hides(Type type, PropertyInfo property, (PropertyInfo Property, Type Type)? source)
			=> _active is { } policy && !policy._allows(new MemberContext(type, property, source?.Property, source?.Type));
	}
}
