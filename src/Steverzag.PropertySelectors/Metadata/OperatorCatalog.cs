using System.Diagnostics.CodeAnalysis;
using Steverzag.PropertySelectors.ArithmeticSelectors;
using Steverzag.PropertySelectors.ConditionSelectors;

namespace Steverzag.PropertySelectors.Metadata
{
	/// <summary>What an operator does, as <see cref="OperatorMatch.Kind"/> reports it.</summary>
	public enum OperatorKind
	{
		/// <summary><c>+</c>, <c>-</c>, <c>*</c> or <c>/</c>: a number.</summary>
		Arithmetic,

		/// <summary><c>==</c>, <c>!=</c>, <c>&lt;</c>, <c>&gt;</c>, <c>&lt;=</c> or <c>&gt;=</c>: a <see cref="bool"/>.</summary>
		Comparison,

		/// <summary><c>&amp;&amp;</c> or <c>||</c>: a <see cref="bool"/> from two.</summary>
		Logical,
	}

	/// <summary>An operator that can follow a value, as <see cref="OperatorCatalog.After(Type, SelectorPolicy)"/> lists it.</summary>
	/// <param name="Text">The operator as written, such as <c>&gt;=</c>.</param>
	/// <param name="Kind">What it does.</param>
	public sealed record OperatorMatch(string Text, OperatorKind Kind);

	/// <summary>The binary operators a selector accepts after a value of a given type (decision 079).</summary>
	[RequiresUnreferencedCode(TrimmingMessages.Unreferenced), RequiresDynamicCode(TrimmingMessages.Dynamic)]
	public static class OperatorCatalog
	{
		private static readonly OperatorMatch[] Arithmetic =
			[.. new[] { "+", "-", "*", "/" }.Select(text => new OperatorMatch(text, OperatorKind.Arithmetic))];

		private static readonly OperatorMatch[] Equality =
			[new("==", OperatorKind.Comparison), new("!=", OperatorKind.Comparison)];

		private static readonly OperatorMatch[] Ordering =
			[.. new[] { "<", ">", "<=", ">=" }.Select(text => new OperatorMatch(text, OperatorKind.Comparison))];

		internal static readonly OperatorMatch[] Logical =
			[new("&&", OperatorKind.Logical), new("||", OperatorKind.Logical)];

		/// <summary>
		/// The operators that can follow a value of <paramref name="type"/> as their left operand: arithmetic on numbers,
		/// comparisons on numbers, dates, durations and enums, <c>==</c> and <c>!=</c> on strings, <see cref="bool"/>,
		/// <see cref="Guid"/> and references (against <c>null</c>), and <c>&amp;&amp;</c> / <c>||</c> on a
		/// <see cref="bool"/>. A collection takes none.
		/// </summary>
		/// <param name="type">The type of the value before the operator.</param>
		/// <returns>The operators, arithmetic first, then comparisons, then logical.</returns>
		public static IReadOnlyList<OperatorMatch> After(Type type) => After(type, SelectorPolicy.All);

		/// <summary>
		/// The operators that can follow a value of <paramref name="type"/> under a policy, leaving out those its function
		/// rules hide for that type (an operator is named by its symbol).
		/// </summary>
		/// <param name="type">The type of the value before the operator.</param>
		/// <param name="policy">The policy, such as a shaper's <c>Policy</c>.</param>
		/// <returns>The operators, arithmetic first, then comparisons, then logical.</returns>
		public static IReadOnlyList<OperatorMatch> After(Type type, SelectorPolicy policy)
		{
			ArgumentNullException.ThrowIfNull(type);
			ArgumentNullException.ThrowIfNull(policy);

			var underlying = Nullable.GetUnderlyingType(type) ?? type;
			var (equality, ordering) = ConditionUtils.ComparisonsOn(type);
			var operators = new List<OperatorMatch>();

			if (!underlying.IsEnum && ArithmeticUtils.IsNumericType(underlying) && !NullPropagation.IsCollection(type))
				operators.AddRange(Arithmetic);
			if (equality)
				operators.AddRange(Equality);
			if (ordering)
				operators.AddRange(Ordering);
			if (type == typeof(bool))
				operators.AddRange(Logical);

			operators.RemoveAll(o => !policy.AllowsFunction(o.Text, type, isBuiltIn: true));
			return operators;
		}
	}
}
