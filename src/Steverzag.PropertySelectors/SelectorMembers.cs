using System.Collections.Immutable;
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using Steverzag.PropertySelectors.Metadata;

namespace Steverzag.PropertySelectors
{
	/// <summary>
	/// Members a type doesn't declare, each built from the row by an expression the caller supplies, such as a contact's
	/// visits from another table. A selector writes one like a property (<c>Visits|Count()</c>, <c>Contact.Email</c>), on any
	/// type, at any depth. Attach them to a filter with <see cref="SelectorPolicy.WithMembers(SelectorMembers)"/>.
	/// </summary>
	/// <remarks>
	/// A member applies to its row type and to types derived from it; a property the type declares wins over a member of
	/// the same name. Filter rules see a member as a read-only property declared on its row type, so
	/// <c>Except(c => c.Property.Name == "Visits")</c> hides it. A member whose value is a reference other than a collection
	/// may be <see langword="null"/>, and what follows it is null-propagated. Only the generic form resolves members. A set
	/// is immutable: every <c>Add</c> returns a new one.
	/// </remarks>
	/// <example>
	/// <code>
	/// var members = SelectorMembers.Empty
	///     .Add&lt;Contact, IQueryable&lt;WebVisit&gt;&gt;("Visits", c => db.WebVisits.Where(v => v.ContactId == c.Id));
	/// var count = SelectorPolicy.All.WithMembers(members).Parse&lt;Contact&gt;("Visits|Count()");
	/// </code>
	/// </example>
	public sealed class SelectorMembers
	{
		[ThreadStatic]
		private static SelectorMembers? _active;

		[ThreadStatic]
		private static int _depth;

		private readonly ImmutableList<SelectorMemberProperty> _members;

		private SelectorMembers(ImmutableList<SelectorMemberProperty> members, int? maxDepth)
		{
			_members = members;
			MaxDepth = maxDepth;
		}

		/// <summary>A set with no members. Start from it and add members.</summary>
		public static SelectorMembers Empty { get; } = new(ImmutableList<SelectorMemberProperty>.Empty, null);

		/// <summary>Whether the set has no members.</summary>
		public bool IsEmpty => _members.IsEmpty;

		/// <summary>
		/// How many members one selector may nest, or <see langword="null"/> for no cap. Members are counted along a chain,
		/// with a function's arguments nested in the chain they're piped from: <c>Visits|First()|Contact</c> is 2 deep, and
		/// so is <c>Visits|Sum(Contact|Id)</c>; <c>Visits|Count() + Tours|Count()</c> is 1 deep.
		/// </summary>
		public int? MaxDepth { get; }

		/// <summary>Returns a set with the same members and a cap on how many one selector may nest.</summary>
		/// <param name="maxDepth">The cap, at least 1. A member past it is a <see cref="SelectorParseException"/> at its position.</param>
		/// <returns>A new set; this one is unchanged.</returns>
		/// <exception cref="ArgumentOutOfRangeException"><paramref name="maxDepth"/> is less than 1.</exception>
		public SelectorMembers WithMaxDepth(int maxDepth)
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(maxDepth, 1);
			return new(_members, maxDepth);
		}

		/// <summary>
		/// Adds a member of <typeparamref name="TRow"/> whose value is built from the row. The lambda's parameter is replaced
		/// with the row the selector reads.
		/// </summary>
		/// <typeparam name="TRow">The type the member belongs to, along with types derived from it.</typeparam>
		/// <typeparam name="TValue">The member's type.</typeparam>
		/// <param name="name">The member's name: a letter or <c>_</c>, then letters, digits or <c>_</c>.</param>
		/// <param name="fromRow">The value, built from the row.</param>
		/// <returns>A new set with the member added.</returns>
		/// <exception cref="ArgumentException">
		/// The name isn't valid, <typeparamref name="TRow"/> has a property with that name or one that differs only by case,
		/// or the set already has a member of <typeparamref name="TRow"/> with that name or one that differs only by case.
		/// </exception>
		public SelectorMembers Add<TRow, TValue>(string name, Expression<Func<TRow, TValue>> fromRow)
		{
			ArgumentNullException.ThrowIfNull(fromRow);
			return With(new SelectorMemberProperty(name, typeof(TRow), typeof(TValue), fromRow));
		}

		/// <summary>
		/// Adds a member of <typeparamref name="TRow"/> that a selector can't read, with the reason. Completion still offers it,
		/// and a selector that reads it is a <see cref="SelectorParseException"/> at its position whose message is
		/// <paramref name="reason"/>, so a client learns why and what to write instead.
		/// </summary>
		/// <typeparam name="TRow">The type the member belongs to, along with types derived from it.</typeparam>
		/// <typeparam name="TValue">The member's type, as completion reports it.</typeparam>
		/// <param name="name">The member's name: a letter or <c>_</c>, then letters, digits or <c>_</c>.</param>
		/// <param name="reason">The message of the parse error, such as what to write instead.</param>
		/// <returns>A new set with the member added.</returns>
		/// <exception cref="ArgumentException">
		/// <paramref name="reason"/> is empty, the name isn't valid, <typeparamref name="TRow"/> has a property with that
		/// name or one that differs only by case, or the set already has a member of <typeparamref name="TRow"/> with that
		/// name or one that differs only by case.
		/// </exception>
		public SelectorMembers AddUnavailable<TRow, TValue>(string name, string reason)
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(reason);
			return With(new SelectorMemberProperty(name, typeof(TRow), typeof(TValue), null, reason));
		}

		internal SelectorMembers Merge(SelectorMembers other)
		{
			var merged = this;
			foreach (var member in other._members)
				merged = merged.With(member);
			var maxDepth = MaxDepth is { } mine && other.MaxDepth is { } theirs ? Math.Min(mine, theirs) : MaxDepth ?? other.MaxDepth;
			return new(merged._members, maxDepth);
		}

		private SelectorMembers With(SelectorMemberProperty member)
		{
			ArgumentNullException.ThrowIfNull(member.Name, "name");
			if (!PropertySelectorUtils.IsIdentifier(member.Name))
				throw new ArgumentException($"'{member.Name}' isn't a valid member name: use a letter or '_', then letters, digits or '_'.", "name");

			var row = member.DeclaringType!;
			if (row.GetProperties(BindingFlags.Public | BindingFlags.Instance).FirstOrDefault(p => string.Equals(p.Name, member.Name, StringComparison.OrdinalIgnoreCase)) is { } property)
				throw new ArgumentException($"'{TypeDisplay.Name(row)}' already has a property '{property.Name}'.", "name");

			if (_members.FirstOrDefault(m => m.DeclaringType == row && string.Equals(m.Name, member.Name, StringComparison.OrdinalIgnoreCase)) is { } existing)
				throw new ArgumentException($"The set already has a member '{existing.Name}' on '{TypeDisplay.Name(row)}'.", "name");

			return new SelectorMembers(_members.Add(member), MaxDepth);
		}

		internal PropertyInfo? Find(Type type, string name)
		{
			SelectorMemberProperty? found = null;
			foreach (var member in _members)
			{
				if (member.Name == name && member.DeclaringType!.IsAssignableFrom(type)
					&& (found is null || found.DeclaringType!.IsAssignableFrom(member.DeclaringType)))
					found = member;
			}
			return found;
		}

		internal IEnumerable<PropertyInfo> Of(Type type)
			=> _members.Where(m => m.DeclaringType!.IsAssignableFrom(type) && TypesExtensions.FindProperty(type, m.Name) is null)
				.GroupBy(m => m.Name, StringComparer.Ordinal)
				.Select(g => Find(type, g.Key)!);

		internal static SelectorMembers? Active => _active;

		internal static T Using<T>(SelectorMembers? members, Func<T> action)
		{
			var previous = _active;
			var previousDepth = _depth;
			_active = members is null || members.IsEmpty ? null : members;
			_depth = 0;
			try
			{
				return action();
			}
			finally
			{
				_active = previous;
				_depth = previousDepth;
			}
		}

		internal static int Depth { get => _depth; set => _depth = value; }

		internal static void Cross(string name, string path, int offset)
		{
			_depth++;
			if (_active?.MaxDepth is { } max && _depth > max)
				throw new SelectorParseException($"'{name}' is nested {_depth} members deep; at most {max} can be nested in one selector.", path, offset, name);
		}
	}

	internal sealed class SelectorMemberProperty : PropertyInfo
	{
		private readonly LambdaExpression? _fromRow;

		internal SelectorMemberProperty(string name, Type rowType, Type valueType, LambdaExpression? fromRow, string? unavailable = null)
		{
			Name = name;
			DeclaringType = rowType;
			PropertyType = valueType;
			_fromRow = fromRow;
			Unavailable = unavailable;
			MayBeNull = !valueType.IsValueType && !NullPropagation.IsCollection(valueType);
		}

		internal bool MayBeNull { get; }

		internal string? Unavailable { get; }

		internal Expression Build(Expression row)
		{
			if (_fromRow is null)
				throw new InvalidOperationException($"'{Name}' can't be read: {Unavailable}");
			var typedRow = row.Type == DeclaringType ? row : Expression.Convert(row, DeclaringType!);
			return new ParameterReplacer(_fromRow.Parameters[0], typedRow).Visit(_fromRow.Body);
		}

		public override string Name { get; }
		public override Type DeclaringType { get; }
		public override Type PropertyType { get; }
		public override Type ReflectedType => DeclaringType;
		public override PropertyAttributes Attributes => PropertyAttributes.None;
		public override bool CanRead => true;
		public override bool CanWrite => false;
		public override MethodInfo[] GetAccessors(bool nonPublic) => [];
		public override MethodInfo? GetGetMethod(bool nonPublic) => null;
		public override MethodInfo? GetSetMethod(bool nonPublic) => null;
		public override ParameterInfo[] GetIndexParameters() => [];
		public override object[] GetCustomAttributes(bool inherit) => [];
		public override object[] GetCustomAttributes(Type attributeType, bool inherit) => [];
		public override bool IsDefined(Type attributeType, bool inherit) => false;

		public override object? GetValue(object? obj, BindingFlags invokeAttr, Binder? binder, object?[]? index, CultureInfo? culture)
			=> throw new NotSupportedException($"'{Name}' is a selector member; it has no value outside an expression.");

		public override void SetValue(object? obj, object? value, BindingFlags invokeAttr, Binder? binder, object?[]? index, CultureInfo? culture)
			=> throw new NotSupportedException($"'{Name}' is a selector member and can't be set.");

		private sealed class ParameterReplacer(ParameterExpression parameter, Expression replacement) : ExpressionVisitor
		{
			protected override Expression VisitParameter(ParameterExpression node) => node == parameter ? replacement : node;
		}
	}
}
