using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Steverzag.PropertySelectors.Registration;
using Steverzag.PropertySelectors.ValueSelectors;
using System.Linq.Expressions;
using System.Text;

namespace Steverzag.PropertySelectors
{
	/// <summary>
	/// A selector parsed against the root type <typeparamref name="T"/>: text such as <c>"Address.City"</c> or
	/// <c>"Phones.Id|Average()"</c> that builds a LINQ expression over a <typeparamref name="T"/>.
	/// </summary>
	/// <remarks>
	/// Because the root type is known, property types, function overloads and arithmetic are resolved when the text is
	/// parsed, so an error in the selector is reported then. Prefer this form whenever <typeparamref name="T"/> is known;
	/// the non-generic <see cref="PropertySelector"/> is for places where it isn't yet, such as request DTOs.
	/// The grammar is described in <c>docs/property-selectors/reference/grammar.md</c>.
	/// </remarks>
	/// <typeparam name="T">The type the selector starts from.</typeparam>
	/// <example>
	/// <code>
	/// PropertySelector&lt;Person&gt; average = "Phones.Id|Average()";
	/// var person = Expression.Parameter(typeof(Person), "p");
	/// Expression body = SelectorExpressions.CreateMemberAccess(person, average); // p.Phones.Select(x => x.Id).Average()
	/// </code>
	/// </example>
	public record PropertySelector<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicFields)] T> : PropertySelector
	{
		/// <summary>Initializes a selector with no text, for derived selectors such as functions.</summary>
		protected PropertySelector() : base()
		{
			PartType = InitPartType();
		}

		internal PropertySelector(string plainValue) : base(plainValue)
		{
			if (PartType is not null)
				return;

			PartType = InitPartType();
		}

		internal override Type? InitPartType()
		{
			var type = typeof(T).GetPropertyType(this, out var mayBeNull);
			MayBeNull = mayBeNull;
			Members = SelectorMembers.Active;
			NullHint = NullPropagation.Hint;
			return type;
		}

		/// <summary>Parses selector text against <typeparamref name="T"/>.</summary>
		/// <param name="selector">The selector text, such as <c>"Address.City"</c> or <c>"Salary|Round(2)"</c>.</param>
		/// <exception cref="SelectorParseException">
		/// The text isn't a valid selector for <typeparamref name="T"/>: a syntax error, an unknown property or function, a
		/// wrong argument, a member hidden by the active <see cref="SelectorPolicy"/>, or a selector over the
		/// <see cref="SelectorLimits"/>.
		/// </exception>
		[RequiresUnreferencedCode(TrimmingMessages.Unreferenced), RequiresDynamicCode(TrimmingMessages.Dynamic)]
		public static implicit operator PropertySelector<T>(string selector)
			=> SelectorLimits.Parse(selector, ParseText);

		private static PropertySelector<T> ParseText(string selector)
		{
			var analysis = selector.AnalyzePropertySelector();
			if (analysis.IsTopLevelArithmetic)
			{
				return (PropertySelector<T>)PropertySelectorUtils.ParseArithmetic(selector, () => PropertySelectorUtils.CreateArithmeticOperationSelector<T>(selector));
			}

			return Chain(selector, analysis.Parts, null, null);
		}

		internal static PropertySelector<T> Chain(string selector, IEnumerable<SelectorPartText> selectorParts, PropertySelector<T>? head, string? pipedText)
		{
			var memberDepth = SelectorMembers.Depth;
			try
			{
				return ChainParts(selector, selectorParts, head, pipedText);
			}
			finally
			{
				SelectorMembers.Depth = memberDepth;
			}
		}

		private static PropertySelector<T> ChainParts(string selector, IEnumerable<SelectorPartText> selectorParts, PropertySelector<T>? head, string? pipedText)
		{
			PropertySelector<T> result = head!;
			Type currentIterationType = head is null ? typeof(T) : head.Type!;
			var currentMayBeNull = LastSegment(head)?.MayBeNull ?? false;

			foreach (var (selectorPart, offset) in selectorParts)
			{
				var isFunctionPart = PropertySelectorUtils.IsFunctionPart(selectorPart);
				var nullBehavior = isFunctionPart ? SelectorRegistry.NullBehavior(selectorPart, NullPropagation.Unwrap(currentIterationType), result is not null) : default;
				var propagates = result is not null && NullPropagation.Propagates(currentIterationType, currentMayBeNull)
					&& !(isFunctionPart && nullBehavior.HandlesNull);
				var pipedType = propagates && isFunctionPart ? NullPropagation.Unwrap(currentIterationType) : currentIterationType;

				var propertySelector = PropertySelectorUtils.ParsePart(selector, selectorPart, offset, () =>
				{
					if (isFunctionPart)
					{
						return SelectorRegistry.TryResolveGeneric(selectorPart, pipedType, typeof(T), pipedText, out var registeredSelector)
							? registeredSelector
							: throw PropertySelectorUtils.UnknownFunction(selectorPart, currentIterationType);
					}

					if (SelectorNames.IsNamePart(selectorPart))
						return result is null ? SelectorNames.Resolve<T>(selectorPart) : throw PropertySelectorUtils.NameAfterPipe(selectorPart);

					if (ValueSelectorFactory.TryCreate<T>(selectorPart, out var valueSelector))
						return result is null ? valueSelector : throw PropertySelectorUtils.LiteralAfterPipe(selectorPart);

					PropertySelectorUtils.ValidatePropertyPath(selectorPart);
					if (SelectorPolicy.IsActive)
						SelectorPolicy.PipeFrom(LastSegment(result));
					return PropertySelectorUtils.CreatePropertySegment(selectorPart, currentIterationType);
				});

				if (result is null)
					result = (PropertySelector<T>)propertySelector;
				else
				{
					var current = (PropertySelector)result;
					while (current.ChildSelector is not null)
					{
						current = current.ChildSelector;
					}
					current.ChildSelector = propertySelector;
				}

				if (propertySelector.PartType is { } partType && !NullPropagation.IsCollection(partType))
				{
					var appliesToPart = propagates && (isFunctionPart || !currentIterationType.IsValueType);
					if (appliesToPart && partType.IsValueType)
						propertySelector.NullLiftedType = SelectorExpressions.LiftToNullable(partType);
					else if (!partType.IsValueType && (appliesToPart || (isFunctionPart && nullBehavior.Category == FunctionCategory.Element)))
						propertySelector.MayBeNull = true;
				}

				currentIterationType = propertySelector.PartType!;
				currentMayBeNull = propertySelector.MayBeNull;
				pipedText = pipedText is null ? selectorPart : pipedText + SelectorDefaults.PropertyDelimiter + selectorPart;
			}

			return result;
		}

		private static PropertySelector? LastSegment(PropertySelector? selector)
		{
			while (selector?.ChildSelector is not null)
				selector = selector.ChildSelector;
			return selector;
		}
	}



	/// <summary>
	/// The members every selector shares. Use <see cref="PropertySelector{T}"/> or <see cref="PropertySelector"/>; this
	/// type can't be derived from outside the library.
	/// </summary>
	public abstract record SelectorBase
	{
		/// <summary>
		/// The text of this part of the chain alone: a property path such as <c>Address.City</c>, a function call such as <c>Round(2)</c>, or a
		/// literal. Use <see cref="PropertySelector.ToString"/> for the whole selector.
		/// </summary>
		public string PlainValue { get; internal init; } = string.Empty;

		/// <summary>
		/// The type this part alone declares, or <see langword="null"/> when it isn't known yet: in the non-generic form, or
		/// for a function whose result depends on an argument that isn't typed. In <c>Phones|Count()</c> the first
		/// part's is <c>List&lt;Phone&gt;</c>; <see cref="Type"/> is <c>int</c>.
		/// </summary>
		public virtual Type? PartType { get => NullLiftedType ?? _partType; internal init => _partType = value; }

		private readonly Type? _partType;

		internal Type? NullLiftedType { get; set; }

		internal bool MayBeNull { get; set; }

		internal Func<Type, PropertyInfo, bool>? NullHint { get; set; }

		internal IReadOnlySet<Type>? InlinedTypes { get; set; }

		/// <summary>
		/// The type of the whole chain from this part on, which is the type its last part declares, or
		/// <see langword="null"/> when that isn't known. This is the type a selector produces; <see cref="PartType"/> is
		/// one part's.
		/// </summary>
		public Type? Type
		{
			get
			{
				var t = PartType;
				var child = ChildSelector;
				while (child != null)
				{ 
					t = child.PartType;
					child = child.ChildSelector;
				}
				return t;
			}
		}
		/// <summary>The part that follows this one after a <c>|</c>, or <see langword="null"/> if this is the last part.</summary>
		public PropertySelector? ChildSelector { get; internal set; }

		/// <summary>
		/// Builds the expression for this part alone, given its target. To build the whole chain, use
		/// <see cref="SelectorExpressions.CreateMemberAccess"/>, which also applies every <see cref="ChildSelector"/>.
		/// </summary>
		public Func<Expression?, Expression> PropertyAccess { get; internal set; } = null!; // assigned by every PropertySelector constructor
		internal abstract Type? InitPartType();
	}

	/// <summary>
	/// A selector parsed without a root type, for request DTOs and serialization where the type isn't known yet.
	/// </summary>
	/// <remarks>
	/// Property paths are resolved when the expression is built, so an unknown property is reported then, not when the
	/// text is parsed; the error is the same <see cref="SelectorParseException"/> the generic form reports. Convert to the
	/// generic form with <see cref="PropertySelectorExtensions.ToGeneric{T}(PropertySelector)"/> once the type is known.
	/// </remarks>
	public record PropertySelector : SelectorBase
	{
		internal override Type? InitPartType()
		{
			return PartType;
		}

		internal SelectorMembers? Members { get; set; }

		internal string? SourceText { get; set; }

		internal int SourceOffset { get; set; }

		/// <summary>Initializes a selector with no text, for derived selectors such as functions.</summary>
		protected PropertySelector()
		{
			InlinedTypes = ValueSelectors.ParameterValue.Inlined;
			PlainValue = string.Empty;
			PropertyAccess = (target) => target ?? Expression.Constant(null);
		}

		internal PropertySelector(string plainValue)
		{
			InlinedTypes = ValueSelectors.ParameterValue.Inlined;
			PlainValue = plainValue;
			PropertyAccess = (target) =>
			{
				var propertyNames = PlainValue.Split('.');

				try
				{
					return SelectorExpressions.CreateMemberAccessRec(target ?? throw new ArgumentNullException(nameof(target), $"Property path '{PlainValue}' needs a target expression."), propertyNames, 0, Members);
				}
				catch (SelectorParseException e) when (SourceText is not null && e.Selector == PlainValue)
				{
					throw e.Within(SourceText, SourceOffset);
				}
			};
		}

		/// <summary>
		/// Returns selector text that parses back to an equivalent selector, in either form. The text is normalized, not
		/// echoed: for example, arithmetic keeps only the parentheses its structure needs, and literals are written as
		/// <see cref="SelectorLiteral.Format(object)"/> writes them.
		/// </summary>
		public sealed override string ToString()
		{
			StringBuilder sb = new StringBuilder();

			sb.Append(SegmentToString());
			var child = ChildSelector;

			while (child != null)
			{
				sb.Append(SelectorDefaults.PropertyDelimiter);
				sb.Append(child.SegmentToString());
				child = child.ChildSelector;
			}

			return sb.ToString();
		}

		private protected virtual string SegmentToString() => PlainValue;

		/// <summary>Parses selector text without a root type.</summary>
		/// <param name="selector">The selector text, such as <c>"Address.City"</c> or <c>"Salary|Round(2)"</c>.</param>
		/// <exception cref="SelectorParseException">
		/// The text isn't a valid selector: a syntax error, an unknown function, a wrong argument, or a selector over the
		/// <see cref="SelectorLimits"/>. An unknown property is reported later, when the expression is built.
		/// </exception>
		[RequiresUnreferencedCode(TrimmingMessages.Unreferenced), RequiresDynamicCode(TrimmingMessages.Dynamic)]
		public static implicit operator PropertySelector(string selector)
			=> SelectorLimits.Parse(selector, ParseText);

		private static PropertySelector ParseText(string selector)
		{
			var analysis = selector.AnalyzePropertySelector();
			if (analysis.IsTopLevelArithmetic)
			{
				return PropertySelectorUtils.ParseArithmetic(selector, () => PropertySelectorUtils.CreateArithmeticOperationSelector(selector));
			}
			return Chain(selector, analysis.Parts, null, null);
		}

		internal static PropertySelector Chain(string selector, IEnumerable<SelectorPartText> selectorParts, PropertySelector? head, string? pipedText)
		{
			PropertySelector result = head!;

			foreach (var (selectorPart, offset) in selectorParts)
			{
				var isFunctionPart = PropertySelectorUtils.IsFunctionPart(selectorPart);

				var propertySelector = PropertySelectorUtils.ParsePart(selector, selectorPart, offset, () =>
				{
					if (isFunctionPart)
					{
						return SelectorRegistry.TryResolveNonGeneric(selectorPart, pipedText, out var registeredSelector)
							? registeredSelector
							: throw PropertySelectorUtils.UnknownFunction(selectorPart);
					}

					if (SelectorNames.IsNamePart(selectorPart))
					{
						SelectorNames.ValidateNamePart(selectorPart);
						return result is null ? new NameSelector(selectorPart) : throw PropertySelectorUtils.NameAfterPipe(selectorPart);
					}

					if (ValueSelectorFactory.TryCreate(selectorPart, out var valueSelector))
						return result is null ? valueSelector : throw PropertySelectorUtils.LiteralAfterPipe(selectorPart);

					PropertySelectorUtils.ValidatePropertyPath(selectorPart);
					var path = new PropertySelector(selectorPart);
					SelectorLimits.TrackPath(path);
					return path;
				});

				if (result is null)
					result = propertySelector;
				else
				{
					var current = result;
					while (current.ChildSelector is not null)
					{
						current = current.ChildSelector;
					}
					current.ChildSelector = propertySelector;
				}

				pipedText = pipedText is null ? selectorPart : pipedText + SelectorDefaults.PropertyDelimiter + selectorPart;
			}

			return result;
		}
	}
}
