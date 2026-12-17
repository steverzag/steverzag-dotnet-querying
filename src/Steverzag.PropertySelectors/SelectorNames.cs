using System.Collections.Immutable;
using System.Linq.Expressions;
using Steverzag.PropertySelectors.Metadata;
using Steverzag.PropertySelectors.ValueSelectors;

namespace Steverzag.PropertySelectors
{
	/// <summary>
	/// The names a selector may use, written <c>:name</c>, and what each one stands for. A caller supplies them when it parses:
	/// <c>names.Parse&lt;T&gt;(text)</c> or <c>filter.Parse&lt;T&gt;(text, names)</c>.
	/// </summary>
	/// <remarks>
	/// A name starts a chain the way a property does: on its own, as an operand, as a function argument, and followed by
	/// <c>|</c> (<c>:total|Round(2)</c>), but never after a <c>|</c>. Names are case-sensitive. A set is immutable: every
	/// <c>Add</c> returns a new one. Only the generic form resolves names; the non-generic form keeps <c>:name</c> as text
	/// until it's converted with <see cref="PropertySelectorExtensions.ToGeneric{T}(PropertySelector, SelectorNames)"/>.
	/// </remarks>
	/// <example>
	/// <code>
	/// var names = SelectorNames.Empty.AddValue("total", 2500m);
	/// var share = names.Parse&lt;OrderLine&gt;("Quantity / :total * 100"); // x => x.Quantity / @total * 100
	/// </code>
	/// </example>
	public sealed class SelectorNames
	{
		[ThreadStatic]
		private static SelectorNames? _active;

		private readonly ImmutableDictionary<string, SelectorName> _names;

		private SelectorNames(ImmutableDictionary<string, SelectorName> names) => _names = names;

		/// <summary>A set with no names. Start from it and add names.</summary>
		public static SelectorNames Empty { get; } = new(ImmutableDictionary.Create<string, SelectorName>(StringComparer.Ordinal));

		/// <summary>Whether the set has a name, given without the leading <c>:</c>.</summary>
		/// <param name="name">The name, such as <c>total</c>.</param>
		/// <returns><see langword="true"/> if the set has it.</returns>
		public bool Contains(string name) => _names.ContainsKey(name);

		/// <summary>Whether text is a valid name, given without the leading <c>:</c>: a letter or <c>_</c>, then letters, digits or <c>_</c>.</summary>
		/// <param name="name">The name to check.</param>
		/// <returns><see langword="true"/> if <see cref="AddValue{TValue}"/> and the other <c>Add</c> methods accept it.</returns>
		public static bool IsValidName(string? name) => name is not null && PropertySelectorUtils.IsIdentifier(name);

		/// <summary>Adds a name for a value that is the same for every row, sent to the database as a query parameter.</summary>
		/// <typeparam name="TValue">The value's type, which is the type the name declares.</typeparam>
		/// <param name="name">The name, without the leading <c>:</c>: a letter or <c>_</c>, then letters, digits or <c>_</c>.</param>
		/// <param name="value">The value.</param>
		/// <returns>A new set with the name added.</returns>
		/// <exception cref="ArgumentException">The name isn't valid, or the set already has it.</exception>
		public SelectorNames AddValue<TValue>(string name, TValue value)
			=> With(name, new SelectorName(typeof(TValue), null, _ => ParameterValue.Create(value, typeof(TValue))));

		/// <summary>
		/// Adds a name for an expression that doesn't depend on the row, such as a constant or a subquery over another table.
		/// </summary>
		/// <param name="name">The name, without the leading <c>:</c>.</param>
		/// <param name="value">The expression. Its type is the type the name declares.</param>
		/// <returns>A new set with the name added.</returns>
		/// <exception cref="ArgumentException">The name isn't valid, or the set already has it.</exception>
		public SelectorNames Add(string name, Expression value)
		{
			ArgumentNullException.ThrowIfNull(value);
			return With(name, new SelectorName(value.Type, null, _ => value));
		}

		/// <summary>
		/// Adds a name whose value is computed from each row, such as the orders that share a product's code. The lambda's
		/// parameter is replaced with the row the selector reads.
		/// </summary>
		/// <typeparam name="TRow">The row type the name can be used on. A selector over another root type rejects it.</typeparam>
		/// <typeparam name="TValue">The value's type, which is the type the name declares.</typeparam>
		/// <param name="name">The name, without the leading <c>:</c>.</param>
		/// <param name="fromRow">The value, built from the row.</param>
		/// <returns>A new set with the name added.</returns>
		/// <exception cref="ArgumentException">The name isn't valid, or the set already has it.</exception>
		public SelectorNames Add<TRow, TValue>(string name, Expression<Func<TRow, TValue>> fromRow)
		{
			ArgumentNullException.ThrowIfNull(fromRow);
			var parameter = fromRow.Parameters[0];
			return With(name, new SelectorName(typeof(TValue), typeof(TRow), row =>
			{
				var typedRow = row.Type == typeof(TRow) ? row : Expression.Convert(row, typeof(TRow));
				return new ParameterReplacer(parameter, typedRow).Visit(fromRow.Body);
			}));
		}

		/// <summary>Parses selector text against <typeparamref name="T"/> with these names and no selector policy.</summary>
		/// <typeparam name="T">The type the selector starts from.</typeparam>
		/// <param name="selector">The selector text, such as <c>Quantity / :total * 100</c>.</param>
		/// <returns>The parsed selector.</returns>
		/// <exception cref="SelectorParseException">The text isn't a valid selector, or it uses a name the set doesn't have.</exception>
		public PropertySelector<T> Parse<T>(string selector) => SelectorPolicy.All.Parse<T>(selector, this);

		internal static SelectorNames Active => _active ?? Empty;

		internal IEnumerable<string> All => _names.Keys.Order(StringComparer.Ordinal);

		private SelectorNames With(string name, SelectorName entry)
		{
			ArgumentNullException.ThrowIfNull(name);
			if (name.StartsWith(SelectorDefaults.ReservedCharacter))
				throw new ArgumentException($"Give the name without the leading '{SelectorDefaults.ReservedCharacter}': '{name[1..]}'.", nameof(name));
			if (!PropertySelectorUtils.IsIdentifier(name))
				throw new ArgumentException($"'{name}' isn't a valid name: use a letter or '_', then letters, digits or '_'.", nameof(name));
			if (_names.ContainsKey(name))
				throw new ArgumentException($"The name '{name}' is already in the set.", nameof(name));

			return new SelectorNames(_names.Add(name, entry));
		}

		internal static T Using<T>(SelectorNames? names, Func<T> parse)
		{
			var previous = _active;
			_active = names is null || names._names.IsEmpty ? null : names;
			try
			{
				return parse();
			}
			finally
			{
				_active = previous;
			}
		}

		internal static bool IsNamePart(string part) => part.Length > 0 && part[0] == SelectorDefaults.ReservedCharacter;

		internal static string ValidateNamePart(string part)
		{
			var end = 1;
			while (end < part.Length && part[end] != '.')
				end++;

			var name = part[1..end];
			if (!PropertySelectorUtils.IsIdentifier(name))
				throw new SelectorParseException($"'{part}' isn't a valid name: use a letter or '_' after '{SelectorDefaults.ReservedCharacter}', then letters, digits or '_'.", part, 0, part);

			if (end < part.Length)
				throw new SelectorParseException(
					$"A member can't follow a name with '.'. Write it after a pipe: '{part[..end]}{SelectorDefaults.PropertyDelimiter}{part[(end + 1)..]}'.", part, end, ".");

			return name;
		}

		internal static PropertySelector<T> Resolve<T>(string part)
		{
			var name = ValidateNamePart(part);

			if (_active is null || !_active._names.TryGetValue(name, out var entry))
				throw UnknownName(part, name);

			if (entry.RowType is { } rowType && !rowType.IsAssignableFrom(typeof(T)))
				throw new SelectorParseException(
					$"'{part}' is computed from a {TypeDisplay.Name(rowType)} row; here the row is a {TypeDisplay.Name(typeof(T))}.", part, 0, part);

			return new NameSelector<T>(part, entry);
		}

		internal static SelectorParseException UnknownName(string part, string name)
		{
			var differentlyCased = _active?._names.Keys.FirstOrDefault(key => string.Equals(key, name, StringComparison.OrdinalIgnoreCase));
			var hint = differentlyCased is null ? string.Empty : $" Names are case-sensitive: '{SelectorDefaults.ReservedCharacter}{differentlyCased}'.";
			return new SelectorParseException($"Unknown name '{part}'.{hint}", part, 0, part);
		}

		private sealed class ParameterReplacer(ParameterExpression parameter, Expression replacement) : ExpressionVisitor
		{
			protected override Expression VisitParameter(ParameterExpression node) => node == parameter ? replacement : node;
		}
	}

	internal sealed record SelectorName(Type Type, Type? RowType, Func<Expression, Expression> Build)
	{
		internal bool MayBeNull => !Type.IsValueType || Nullable.GetUnderlyingType(Type) is not null;
	}

	internal sealed record NameSelector<T> : PropertySelector<T>
	{
		public override Type? PartType { get; internal init; }

		public NameSelector(string text, SelectorName name) : base(text)
		{
			PartType = name.Type;
			MayBeNull = name.MayBeNull;
			PropertyAccess = target => name.Build(target ?? throw new ArgumentNullException(nameof(target), $"'{text}' needs a target expression."));
		}

		internal override Type? InitPartType() => null;
	}

	internal sealed record NameSelector : PropertySelector
	{
		public NameSelector(string text) : base(text)
		{
			PropertyAccess = _ => throw new SelectorParseException(
				$"'{text}' is a name, and only the generic form resolves names: parse it with the names, or convert it with ToGeneric<T>(names).", text, 0, text);
		}
	}
}
