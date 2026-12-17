using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;

namespace Steverzag.PropertySelectors.Metadata
{
	/// <summary>Where the text being completed starts, as <see cref="SelectorContinuations.Separator"/> reports it.</summary>
	public enum SelectorSeparator
	{
		/// <summary>No separator: the text is the start of the selector, so the root's members follow.</summary>
		None,

		/// <summary>After a <c>|</c>: members and functions follow.</summary>
		Pipe,

		/// <summary>After a <c>.</c>: only members follow.</summary>
		Dot,
	}

	/// <summary>What can be written next in a selector, as <see cref="SelectorPolicy.Complete{T}(string)"/> returns it.</summary>
	/// <remarks>
	/// The text being completed is the selector at the end of the typed text: the whole text, or the current function
	/// argument or arithmetic operand. <see cref="Argument"/> says which function argument it is, if any.
	/// </remarks>
	/// <param name="Prefix">
	/// The text before the last separator of the selector being completed, as written, or an empty string at its start.
	/// </param>
	/// <param name="Separator">The separator after <paramref name="Prefix"/>.</param>
	/// <param name="Partial">
	/// The text after the separator, as written. It doesn't narrow the lists; a UI matches it against the candidates' names
	/// and replaces it with the chosen <see cref="MemberContinuation.Text"/> or <see cref="FunctionMatch.Text"/>.
	/// </param>
	/// <param name="ChainType">
	/// The type <paramref name="Prefix"/> builds, or <see langword="null"/> at the start and wherever nothing can be offered.
	/// </param>
	/// <param name="Members">The members that can follow, each of which parses after the prefix under the policy.</param>
	/// <param name="Functions">The functions that can follow after a <c>|</c>; empty after a <c>.</c>. At the start, the functions on the root when it's a
	/// collection (<c>Count()</c>, <c>Sum(</c>), and otherwise empty.</param>
	public sealed record SelectorContinuations(
		string Prefix,
		SelectorSeparator Separator,
		string Partial,
		Type? ChainType,
		IReadOnlyList<MemberContinuation> Members,
		IReadOnlyList<FunctionMatch> Functions)
	{
		/// <summary>
		/// The innermost function whose arguments the text ends in, or <see langword="null"/> outside function arguments.
		/// </summary>
		public SelectorArgument? Argument { get; init; }

		/// <summary>
		/// Whether the text ends inside a string literal. Nothing is offered then, and <see cref="Partial"/> is the text after
		/// the opening quote.
		/// </summary>
		public bool InStringLiteral { get; init; }

		/// <summary>
		/// The operators that can follow the text as typed, when it ends with a whole operand whose type is known: the
		/// <see cref="OperatorCatalog.After(Type, SelectorPolicy)"/> list for that type, without the comparisons that would chain one
		/// (<c>a &lt; b &lt; c</c>), and with <c>&amp;&amp;</c> and <c>||</c> when the expression so far is a
		/// <see cref="bool"/>. Empty otherwise, for example while a name is half typed.
		/// </summary>
		public IReadOnlyList<OperatorMatch> Operators { get; init; } = [];

		/// <summary>
		/// The names the caller gave (<c>:total</c>) that can be written here, ordered by name: wherever a selector starts.
		/// Empty after a <c>|</c> or a <c>.</c>, and without names.
		/// </summary>
		public IReadOnlyList<NameContinuation> Names { get; init; } = [];

		/// <summary>The element type when <see cref="ChainType"/> is a collection, or <see langword="null"/>.</summary>
		public Type? ElementType => ChainType is null ? null : MemberContinuation.ElementOf(ChainType);

		/// <summary>Whether <see cref="ChainType"/> is a collection, which is where aggregates apply.</summary>
		public bool IsCollection => ElementType is not null;
	}

	/// <summary>The function argument the text being completed is in, as <see cref="SelectorContinuations.Argument"/> reports it.</summary>
	/// <param name="Function">The function.</param>
	/// <param name="Index">The argument's 0-based position as written, not counting a piped value.</param>
	/// <param name="ScopeType">
	/// The type the argument's members are read on: the scope root, or the element of the function's target for a
	/// function whose arguments read the elements (<see cref="ArgumentScope.TargetElement"/>).
	/// <see langword="null"/> when it isn't known, and nothing is offered then.
	/// </param>
	/// <param name="Constraints">
	/// What the argument may be at this position, across the function's overloads. When every one is a literal
	/// (<see cref="ArgumentConstraint.IsLiteral"/>), no members or functions are offered.
	/// </param>
	public sealed record SelectorArgument(FunctionDescriptor Function, int Index, Type? ScopeType, IReadOnlyList<ArgumentConstraint> Constraints);

	/// <summary>A member that can follow a selector prefix, as <see cref="SelectorContinuations.Members"/> lists it.</summary>
	/// <param name="Name">The property's name.</param>
	/// <param name="Text">The text to write for it, escaped when the name reads as a literal, as in <c>@True</c>.</param>
	/// <param name="MemberType">The property's own type: <c>Stars</c> on a review is <c>int</c>.</param>
	/// <param name="ChainType">
	/// The type the prefix with this member builds: <c>Reviews.Stars</c> is <c>IEnumerable&lt;int&gt;</c>, and
	/// <c>Reviews|First()|Stars</c> is <c>int</c>.
	/// </param>
	public sealed record MemberContinuation(string Name, string Text, Type MemberType, Type ChainType)
	{
		/// <summary>The element type when <see cref="ChainType"/> is a collection, or <see langword="null"/>.</summary>
		public Type? ElementType => ElementOf(ChainType);

		/// <summary>Whether <see cref="ChainType"/> is a collection, which is where aggregates apply.</summary>
		public bool IsCollection => ElementType is not null;

		internal static Type? ElementOf(Type type) =>
			SelectorExpressions.TryGetEnumerableElementType(type, out var element) ? element : null;
	}

	/// <summary>A name that can be written in a selector, as <see cref="SelectorContinuations.Names"/> lists it.</summary>
	/// <param name="Name">The name, as given to <see cref="SelectorNames"/>: <c>total</c>.</param>
	/// <param name="Text">The text to write for it: <c>:total</c>.</param>
	/// <param name="Type">The type of its value.</param>
	public sealed record NameContinuation(string Name, string Text, Type Type);

	internal static class SelectorCompletion
	{
		private static readonly MethodInfo ParseAsMethod =
			typeof(SelectorCompletion).GetMethod(nameof(ParseAs), BindingFlags.NonPublic | BindingFlags.Static)!;

		private static readonly ConcurrentDictionary<Type, Func<SelectorPolicy, string, PropertySelector>> Parsers = new();

		private sealed class Level
		{
			internal int Start;
			internal int ExpressionStart;
			internal string? Token;
			internal int TokenStart;
			internal int ParentStart;
			internal int Index;
		}

		internal static SelectorContinuations Next(SelectorPolicy policy, Type root, string prefix)
		{
			ArgumentNullException.ThrowIfNull(root);
			ArgumentNullException.ThrowIfNull(prefix);

			return Complete(policy, root, prefix);
		}

		internal static SelectorContinuations NextOf<T>(SelectorPolicy policy, string prefix)
		{
			ArgumentNullException.ThrowIfNull(prefix);

			return Complete(policy, typeof(T), prefix);
		}

		private static SelectorContinuations Complete(SelectorPolicy policy, Type root, string text)
		{
			var levels = new List<Level> { new() };
			int? openQuote = null;

			for (var i = 0; i < text.Length; i++)
			{
				var level = levels[^1];
				switch (text[i])
				{
					case '"':
						var end = text.IndexOf('"', i + 1);
						if (end < 0)
						{
							openQuote = i;
							i = text.Length;
						}
						else
							i = end;
						break;
					case '(':
						var tokenStart = TokenStart(text, level.Start, i);
						levels.Add(new Level
						{
							Start = i + 1,
							ExpressionStart = i + 1,
							Token = tokenStart is { } start ? text[start..i] : null,
							TokenStart = tokenStart ?? i,
							ParentStart = level.Start,
						});
						break;
					case ')':
						if (levels.Count > 1)
							levels.RemoveAt(levels.Count - 1);
						break;
					case ',':
						if (level.Token is not null)
						{
							level.Index++;
							level.Start = i + 1;
							level.ExpressionStart = i + 1;
						}
						break;
					case '+' or '-' or '*' or '/':
						if (!IsExponentSign(text, i))
							level.Start = i + 1;
						break;
					case '<' or '>' or '=' or '!' or '&':
						level.Start = i + 1;
						break;
					case '|' when i + 1 < text.Length && text[i + 1] == '|':
						level.Start = i + 2;
						i++;
						break;
				}
			}

			Type? scope = root;
			SelectorArgument? argument = null;
			foreach (var level in levels.Skip(1).Where(level => level.Token is not null))
			{
				argument = ArgumentOf(policy, scope, text, level);
				scope = argument.ScopeType;
			}

			if (openQuote is { } quote)
				return new(string.Empty, SelectorSeparator.None, text[(quote + 1)..], null, [], []) { Argument = argument, InStringLiteral = true };

			var segment = text[levels[^1].Start..].TrimStart();
			var takesNoMore = argument is { Constraints.Count: 0, Function.Signatures.Count: > 0 };
			if (scope is null || takesNoMore || argument is { Constraints: { Count: > 0 } constraints } && constraints.All(c => c.IsLiteral))
			{
				var (head, separator, partial) = Split(segment);
				return new(head, separator, partial, null, [], []) { Argument = argument };
			}

			return Chain(policy, scope, segment) with { Argument = argument, Operators = OperatorsAfter(policy, scope, text, levels[^1]) };
		}

		private static SelectorContinuations Chain(SelectorPolicy policy, Type root, string text)
		{
			var (head, separator, partial) = Split(text);

			if (separator == SelectorSeparator.None)
			{
				var start = MemberContinuation.ElementOf(root) is null ? [] : FunctionsOn(policy, root);
				return new(string.Empty, separator, partial, null, Members(policy, root, root, string.Empty, null), start) { Names = Names(policy, root) };
			}

			var chainType = TypeOf(root, Parse(policy, root, head));
			var functions = separator == SelectorSeparator.Pipe ? FunctionsOn(policy, chainType) : [];

			var separatorText = separator == SelectorSeparator.Pipe ? SelectorDefaults.PropertyDelimiter : ".";
			return new(head, separator, partial, chainType, Members(policy, root, chainType, head, separatorText), functions);
		}

		private static List<NameContinuation> Names(SelectorPolicy policy, Type root)
		{
			var names = new List<NameContinuation>();
			foreach (var name in SelectorNames.Active.All)
			{
				var text = SelectorDefaults.ReservedCharacter + name;
				try
				{
					names.Add(new NameContinuation(name, text, TypeOf(root, Parse(policy, root, text))));
				}
				catch (SelectorParseException)
				{
					continue;
				}
			}
			return names;
		}

		private static List<FunctionMatch> FunctionsOn(SelectorPolicy policy, Type type) =>
			[.. FunctionCatalog.AfterWithActiveSets(type, policy).Where(match => match.Function.HasGenericForm)];

		private static List<OperatorMatch> OperatorsAfter(SelectorPolicy policy, Type scope, string text, Level level)
		{
			var operand = text[level.Start..].Trim();
			if (operand.Length == 0 || operand.EndsWith('.') || operand.EndsWith(SelectorDefaults.PropertyDelimiter, StringComparison.Ordinal))
				return [];

			List<OperatorMatch> operators;
			if (operand == ConditionSelectors.ConditionUtils.NullKeyword && level.Start > level.ExpressionStart)
				operators = [];
			else if (TryTypeOf(policy, scope, operand) is { } operandType)
				operators = [.. OperatorCatalog.After(operandType, policy)];
			else
				return [];

			if (HasOpenComparison(text[level.ExpressionStart..level.Start]))
				operators.RemoveAll(o => o.Kind == OperatorKind.Comparison);

			if (!operators.Any(o => o.Kind == OperatorKind.Logical)
				&& TryTypeOf(policy, scope, text[level.ExpressionStart..].Trim()) == typeof(bool))
				operators.AddRange(OperatorCatalog.Logical.Where(o => policy.AllowsFunction(o.Text, typeof(bool), isBuiltIn: true)));

			return operators;
		}

		private static Type? TryTypeOf(SelectorPolicy policy, Type scope, string text)
		{
			if (text.Length == 0)
				return null;

			try
			{
				return TypeOf(scope, Parse(policy, scope, text));
			}
			catch (Exception e) when (e is SelectorParseException or ArgumentException or InvalidOperationException)
			{
				return null;
			}
		}

		private static bool HasOpenComparison(string text)
		{
			var open = false;
			var depth = 0;
			for (var i = 0; i < text.Length; i++)
			{
				var c = text[i];
				var next = i + 1 < text.Length ? text[i + 1] : '\0';
				if (c == '"')
				{
					var end = text.IndexOf('"', i + 1);
					if (end < 0)
						break;
					i = end;
				}
				else if (c == '(')
					depth++;
				else if (c == ')')
					depth--;
				else if (depth == 0 && ((c == '&' && next == '&') || (c == '|' && next == '|')))
				{
					open = false;
					i++;
				}
				else if (depth == 0 && c is '<' or '>' or '=')
					open = true;
			}

			return open;
		}

		private static SelectorArgument ArgumentOf(SelectorPolicy policy, Type? scope, string text, Level level)
		{
			var token = level.Token!;
			var before = text[level.ParentStart..level.TokenStart].TrimEnd();
			var piped = before.EndsWith(SelectorDefaults.PropertyDelimiter, StringComparison.Ordinal);
			var target = scope;
			if (piped && scope is not null)
				target = TypeOf(scope, Parse(policy, scope, before[..^SelectorDefaults.PropertyDelimiter.Length]));
			else if (before.Trim().Length > 0 && scope is not null)
				Parse(policy, scope, before + token);

			var function = FunctionCatalog.FindWithActiveSets(token, piped ? target : null, piped) ?? throw PropertySelectorUtils.UnknownFunction(token);
			if (piped && !policy.AllowsFunction(token, target, function.IsBuiltIn))
				throw new SelectorParseException(SelectorPolicy.NotAvailable(token, target), token, 0, token);

			var argumentScope = !function.HasGenericForm ? null : function.Arguments switch
			{
				ArgumentScope.TargetElement => target is null ? null : MemberContinuation.ElementOf(target),
				_ => scope,
			};

			var position = level.Index + (piped && function.Piped == PipedForm.FirstArgument ? 1 : 0);
			var constraints = function.Signatures
				.Where(signature => position < signature.Parameters.Count || signature.Rest is not null)
				.Select(signature => signature.ConstraintAt(position))
				.DistinctBy(constraint => constraint.Description)
				.ToList();

			return new SelectorArgument(function, level.Index, argumentScope, constraints);
		}

		private static List<MemberContinuation> Members(SelectorPolicy policy, Type root, Type chainType, string head, string? separator)
		{
			var membersType = chainType;
			if (MemberContinuation.ElementOf(membersType) is { } element)
				membersType = element;
			membersType = Nullable.GetUnderlyingType(membersType) ?? membersType;

			var members = new List<MemberContinuation>();
			foreach (var property in membersType.GetProperties(BindingFlags.Public | BindingFlags.Instance).Concat(policy.Members?.Of(membersType) ?? []))
			{
				if (property.GetIndexParameters().Length > 0)
					continue;

				var text = bool.TryParse(property.Name, out _) ? $"{SelectorDefaults.PropertyNameEscape}{property.Name}" : property.Name;
				PropertySelector selector;
				try
				{
					selector = Parse(policy, root, head + separator + text);
				}
				catch (SelectorParseException ex)
				{
					if (property is SelectorMemberProperty { Unavailable: { } reason } && ex.Detail == reason && ex.Token == property.Name)
						members.Add(new MemberContinuation(property.Name, text, property.PropertyType, property.PropertyType));
					continue;
				}

				members.Add(new MemberContinuation(property.Name, text, property.PropertyType, TypeOf(root, selector)));
			}

			return members;
		}

		private static PropertySelector Parse(SelectorPolicy policy, Type root, string text) =>
			Parsers.GetOrAdd(root, static type =>
				ParseAsMethod.MakeGenericMethod(type).CreateDelegate<Func<SelectorPolicy, string, PropertySelector>>())(policy, text);

		private static PropertySelector ParseAs<T>(SelectorPolicy policy, string text) => policy.ParseWithActiveSets<T>(text, SelectorNames.Active);

		private static Type TypeOf(Type root, PropertySelector selector) =>
			selector.Type ?? SelectorExpressions.CreateMemberAccess(Expression.Parameter(root, "x"), selector).Type;

		private static int? TokenStart(string text, int from, int paren)
		{
			var start = paren;
			while (start > from && !IsTokenDelimiter(text[start - 1]))
				start--;

			return start < paren && (start == 0 || text[start - 1] != '.') && PropertySelectorUtils.IsIdentifier(text.AsSpan(start, paren - start))
				? start
				: null;
		}

		private static bool IsTokenDelimiter(char c) =>
			char.IsWhiteSpace(c) || c is '|' or '.' or '(' or ')' or ',' or '"' or '+' or '-' or '*' or '/' or '<' or '>' or '=' or '!' or '&';

		private static bool IsExponentSign(string text, int i)
		{
			if (text[i] is not ('+' or '-') || i < 2 || text[i - 1] is not ('e' or 'E'))
				return false;

			var start = i - 2;
			while (start >= 0 && (char.IsAsciiDigit(text[start]) || text[start] == '.'))
				start--;

			return start < i - 2 && (start < 0 || !(char.IsLetterOrDigit(text[start]) || text[start] is '_' or '@'));
		}

		private static (string Head, SelectorSeparator Separator, string Partial) Split(string text)
		{
			var depth = 0;
			var last = -1;
			for (var i = 0; i < text.Length; i++)
			{
				var c = text[i];
				if (c == '"')
				{
					var end = text.IndexOf('"', i + 1);
					i = end < 0 ? text.Length : end;
				}
				else if (c == '(')
					depth++;
				else if (c == ')')
					depth--;
				else if (depth == 0 && (c == SelectorDefaults.PropertyDelimiter[0] || c == '.'))
					last = i;
			}

			if (last < 0)
				return (string.Empty, SelectorSeparator.None, text);

			var separator = text[last] == '.' ? SelectorSeparator.Dot : SelectorSeparator.Pipe;
			return (text[..last], separator, text[(last + 1)..]);
		}
	}
}
