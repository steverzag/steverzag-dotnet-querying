using System.Linq.Expressions;
using System.Reflection;

namespace Steverzag.PropertySelectors.MetaData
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

	/// <summary>What can be written next in a selector, as <see cref="MemberFilter.Next{T}(string)"/> returns it.</summary>
	/// <param name="Prefix">The text before the last top-level separator, as written, or an empty string at the start.</param>
	/// <param name="Separator">The separator after <paramref name="Prefix"/>.</param>
	/// <param name="Partial">
	/// The text after the separator, as written. It doesn't narrow the lists; a UI matches it against the candidates' names
	/// and replaces it with the chosen <see cref="MemberContinuation.Text"/> or token.
	/// </param>
	/// <param name="ChainType">The type <paramref name="Prefix"/> builds, or <see langword="null"/> at the start.</param>
	/// <param name="Members">The members that can follow, each of which parses after the prefix under the filter.</param>
	/// <param name="Functions">The functions that can follow after a <c>|</c>; empty after a <c>.</c> and at the start.</param>
	public sealed record SelectorContinuations(
		string Prefix,
		SelectorSeparator Separator,
		string Partial,
		Type? ChainType,
		IReadOnlyList<MemberContinuation> Members,
		IReadOnlyList<FunctionMatch> Functions)
	{
		/// <summary>The element type when <see cref="ChainType"/> is a collection, or <see langword="null"/>.</summary>
		public Type? ElementType => ChainType is null ? null : MemberContinuation.ElementOf(ChainType);

		/// <summary>Whether <see cref="ChainType"/> is a collection, which is where aggregates apply.</summary>
		public bool IsCollection => ElementType is not null;
	}

	/// <summary>A member that can follow a selector prefix, as <see cref="SelectorContinuations.Members"/> lists it.</summary>
	/// <param name="Name">The property's name.</param>
	/// <param name="Text">The text to write for it, escaped when the name reads as a literal, as in <c>@True</c>.</param>
	/// <param name="MemberType">The property's own type: <c>Stars</c> on a review is <c>int</c>.</param>
	/// <param name="ChainType">
	/// The type the prefix with this member builds: <c>Reviews.Stars</c> is <c>IEnumerable&lt;int&gt;</c>, and
	/// <c>Reviews|$FN_ELM_FIRST|Stars</c> is <c>int</c>.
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

	internal static class SelectorCompletion
	{
		private static readonly MethodInfo NextOfMethod =
			typeof(SelectorCompletion).GetMethod(nameof(NextOf), BindingFlags.NonPublic | BindingFlags.Static)!;

		internal static SelectorContinuations Next(MemberFilter filter, Type root, string prefix)
		{
			ArgumentNullException.ThrowIfNull(root);
			ArgumentNullException.ThrowIfNull(prefix);

			try
			{
				return (SelectorContinuations)NextOfMethod.MakeGenericMethod(root).Invoke(null, [filter, prefix])!;
			}
			catch (TargetInvocationException e) when (e.InnerException is not null)
			{
				System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(e.InnerException);
				throw;
			}
		}

		internal static SelectorContinuations NextOf<T>(MemberFilter filter, string prefix)
		{
			ArgumentNullException.ThrowIfNull(prefix);

			var (head, separator, partial) = Split(prefix);

			if (separator == SelectorSeparator.None)
				return new(string.Empty, separator, partial, null, Members<T>(filter, typeof(T), string.Empty, null), []);

			var chainType = TypeOf(filter.Parse<T>(head));
			var functions = separator == SelectorSeparator.Pipe
				? FunctionCatalog.After(chainType).Where(match => match.Function.HasGenericForm).ToList()
				: [];

			var separatorText = separator == SelectorSeparator.Pipe ? SelectorDefaults.PropertyDelimiter : ".";
			return new(head, separator, partial, chainType, Members<T>(filter, chainType, head, separatorText), functions);
		}

		private static List<MemberContinuation> Members<T>(MemberFilter filter, Type chainType, string head, string? separator)
		{
			var membersType = chainType;
			if (MemberContinuation.ElementOf(membersType) is { } element)
				membersType = element;
			membersType = Nullable.GetUnderlyingType(membersType) ?? membersType;

			var members = new List<MemberContinuation>();
			foreach (var property in membersType.GetProperties(BindingFlags.Public | BindingFlags.Instance))
			{
				if (property.GetIndexParameters().Length > 0)
					continue;

				var text = bool.TryParse(property.Name, out _) ? $"{SelectorDefaults.PropertyNameEscape}{property.Name}" : property.Name;
				PropertySelector<T> selector;
				try
				{
					selector = filter.Parse<T>(head + separator + text);
				}
				catch (SelectorParseException)
				{
					continue;
				}

				members.Add(new MemberContinuation(property.Name, text, property.PropertyType, TypeOf(selector)));
			}

			return members;
		}

		private static Type TypeOf<T>(PropertySelector<T> selector) =>
			selector.Type ?? SelectorExpressions.CreateMemberAccess(Expression.Parameter(typeof(T), "x"), selector).Type;

		private static (string Head, SelectorSeparator Separator, string Partial) Split(string prefix)
		{
			var depth = 0;
			var last = -1;
			for (var i = 0; i < prefix.Length; i++)
			{
				var c = prefix[i];
				if (c == '"')
				{
					var end = prefix.IndexOf('"', i + 1);
					if (end < 0)
						throw Unsupported(prefix, "inside a string literal");
					i = end;
					continue;
				}

				if (c == '(')
					depth++;
				else if (c == ')')
					depth--;
				else if (depth == 0 && c is '+' or '-' or '*' or '/')
					throw Unsupported(prefix, "in arithmetic");
				else if (depth == 0 && (c == SelectorDefaults.PropertyDelimiter[0] || c == '.'))
					last = i;
			}

			if (depth > 0)
				throw Unsupported(prefix, "inside function arguments");

			if (last < 0)
				return (string.Empty, SelectorSeparator.None, prefix);

			var separator = prefix[last] == '.' ? SelectorSeparator.Dot : SelectorSeparator.Pipe;
			return (prefix[..last], separator, prefix[(last + 1)..]);
		}

		private static ArgumentException Unsupported(string prefix, string where) =>
			new($"Completion {where} isn't supported yet: '{prefix}'.", nameof(prefix));
	}
}
