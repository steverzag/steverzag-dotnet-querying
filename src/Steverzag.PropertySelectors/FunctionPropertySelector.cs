using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors
{
	internal interface IPipeableFunctionSelector
	{
		bool IsPiped { get; set; }

		bool HandlesNull { get; set; }
	}

	internal interface IFunctionSelector
	{
		IReadOnlyList<PropertySelector> Parameters { get; }
	}

	internal sealed record PipedValueSelector : PropertySelector
	{
		public string PipedText { get; }

		public PipedValueSelector(Type? pipedType, string pipedText)
		{
			PartType = pipedType;
			PipedText = pipedText;
		}
	}

	/// <summary>
	/// The base of a function in the generic form, such as <c>Round()</c>. Derive from it, and from the non-generic
	/// <see cref="FunctionPropertySelector"/>, to add a custom function.
	/// </summary>
	/// <remarks>
	/// A derived function needs public constructors <c>()</c> and <c>(List&lt;PropertySelector&gt;)</c>, a
	/// <see cref="Registration.SelectorTokenAttribute"/>, and a static table of overloads through
	/// <see cref="IFunctionSignatures"/>; register its assembly with <see cref="Registration.SelectorRegistry.RegisterAssembly"/>.
	/// See "Extending: custom functions" in <c>docs/property-selectors.md</c>.
	/// </remarks>
	/// <typeparam name="T">The type the selector starts from.</typeparam>
	public abstract record FunctionPropertySelector<T> : PropertySelector<T>, IPipeableFunctionSelector, IFunctionSelector
	{
		private readonly Type? _declaredType;

		/// <summary>Whether a value was piped into this function with <c>|</c>, rather than being the head of the chain.</summary>
		public bool IsPiped { get; internal set; }
		bool IPipeableFunctionSelector.IsPiped { get => IsPiped; set => IsPiped = value; }
		private bool _handlesNull;
		bool IPipeableFunctionSelector.HandlesNull { get => _handlesNull; set => _handlesNull = value; }

		/// <summary>The function's arguments, as written. A piped function that takes its subject as argument 0 has a placeholder for the piped value there.</summary>
		public IReadOnlyList<PropertySelector> Parameters { get; internal init; } = [];

		/// <summary>The overload the arguments resolved to, or <see langword="null"/> if it can only be chosen when the expression is built.</summary>
		public FunctionSignature? Signature { get; }

		/// <inheritdoc/>
		public override Type? PartType => NullLiftedType ?? _declaredType;

		/// <summary>Initializes the function and resolves its overload against the arguments.</summary>
		/// <param name="PlainValue">The function's name, such as <c>Clamp</c>.</param>
		/// <param name="parameters">The arguments, as parsed.</param>
		/// <exception cref="SelectorParseException">No overload fits the arguments, or more than one fits equally well.</exception>
		protected FunctionPropertySelector(string PlainValue, List<PropertySelector>? parameters = null)
			: this(PlainValue, parameters, null, null)
		{
		}

		private protected FunctionPropertySelector(string PlainValue, List<PropertySelector>? parameters,
			IReadOnlyList<FunctionSignature>? signatures, ArgumentScope? scope) : base()
		{
			Parameters = parameters ?? [];
			this.PlainValue = $"{PlainValue}({string.Join(",", Parameters.Select(p => p.PlainValue))})";

			var call = FunctionCall.Resolve(PlainValue, signatures ?? FunctionSignatures.Of(GetType()), Parameters, typeof(T),
				scope ?? FunctionSignatures.ScopeOf(GetType()));
			Signature = call.Signature;
			_declaredType = call.DeclaredType;
			PropertyAccess = call.PropertyAccess;
		}

		private protected override string SegmentToString() => FunctionSelectorFormatter.Format(PlainValue, Parameters);
	}

	/// <summary>
	/// The base of a function in the non-generic form. A custom function derives from it and from
	/// <see cref="FunctionPropertySelector{T}"/>, with the same name and the same table of overloads.
	/// </summary>
	public abstract record FunctionPropertySelector : PropertySelector, IPipeableFunctionSelector, IFunctionSelector
	{
		private readonly Type? _declaredType;

		/// <summary>Whether a value was piped into this function with <c>|</c>, rather than being the head of the chain.</summary>
		public bool IsPiped { get; internal set; }
		bool IPipeableFunctionSelector.IsPiped { get => IsPiped; set => IsPiped = value; }
		private bool _handlesNull;
		bool IPipeableFunctionSelector.HandlesNull { get => _handlesNull; set => _handlesNull = value; }

		/// <summary>The function's arguments, as written. A piped function that takes its subject as argument 0 has a placeholder for the piped value there.</summary>
		public IReadOnlyList<PropertySelector> Parameters { get; internal init; } = [];

		/// <summary>The overload the arguments resolved to, or <see langword="null"/> if it can only be chosen when the expression is built.</summary>
		public FunctionSignature? Signature { get; }

		/// <inheritdoc/>
		public override Type? PartType => NullLiftedType ?? _declaredType;

		/// <summary>Initializes the function and resolves its overload against the arguments, as far as their types are known.</summary>
		/// <param name="PlainValue">The function's name, such as <c>Clamp</c>.</param>
		/// <param name="parameters">The arguments, as parsed.</param>
		/// <exception cref="SelectorParseException">No overload fits the arguments, or more than one fits equally well.</exception>
		protected FunctionPropertySelector(string PlainValue, List<PropertySelector>? parameters = null)
			: this(PlainValue, parameters, null, null)
		{
		}

		private protected FunctionPropertySelector(string PlainValue, List<PropertySelector>? parameters,
			IReadOnlyList<FunctionSignature>? signatures, ArgumentScope? scope) : base()
		{
			Parameters = parameters ?? [];
			this.PlainValue = $"{PlainValue}({string.Join(",", Parameters.Select(p => p.PlainValue))})";

			var call = FunctionCall.Resolve(PlainValue, signatures ?? FunctionSignatures.Of(GetType()), Parameters, null,
				scope ?? FunctionSignatures.ScopeOf(GetType()));
			Signature = call.Signature;
			_declaredType = call.DeclaredType;
			PropertyAccess = call.PropertyAccess;
		}

		private protected override string SegmentToString() => FunctionSelectorFormatter.Format(PlainValue, Parameters);
	}

	internal static class FunctionSelectorFormatter
	{
		internal static string Format(string plainValue, IReadOnlyList<PropertySelector> parameters)
		{
			var argumentsStart = plainValue.IndexOf('(');
			var name = argumentsStart < 0 ? plainValue : plainValue[..argumentsStart];

			if (parameters.Count > 0 && parameters[0] is PipedValueSelector)
				parameters = [.. parameters.Skip(1)];

			return $"{name}({string.Join(", ", parameters.Select(p => p.ToString()))})";
		}

		internal static string ArgumentCountMessage(string token, IReadOnlyList<PropertySelector> parameters, IReadOnlyList<FunctionSignature>? signatures = null)
		{
			var written = Format(token, parameters);
			var piped = parameters.Count > 0 ? parameters[0] as PipedValueSelector : null;
			var accepted = signatures is null ? null : DescribeAccepted(signatures, piped is null ? 0 : 1);

			if (piped is null)
				return $"{token} can't be called with {DescribeCount(parameters.Count)}: '{written}'." +
					(accepted is null ? "" : $" It takes {accepted}.");

			return $"{token} can't be called with {DescribeCount(parameters.Count - 1)} besides the piped value: " +
				$"'{piped.PipedText}{SelectorDefaults.PropertyDelimiter}{written}'." +
				(accepted is null ? "" : $" It takes {accepted} besides the piped value.") +
				$" The piped value is its first argument, " +
				$"so '{piped.PipedText}{SelectorDefaults.PropertyDelimiter}{token}(…)' means '{token}({piped.PipedText}, …)'.";
		}

		private static string? DescribeAccepted(IReadOnlyList<FunctionSignature> signatures, int offset)
		{
			var fixedCounts = signatures.Where(s => s.Rest is null).Select(s => s.Parameters.Count - offset).Where(c => c >= 0).Distinct().Order().ToList();
			var variadicMinimum = signatures.Where(s => s.Rest is not null).Select(s => (int?)Math.Max(0, s.Parameters.Count - offset)).Min();

			var parts = fixedCounts.Select(c => c.ToString()).ToList();
			if (variadicMinimum is { } minimum)
				parts.Add($"{minimum} or more");

			if (parts.Count == 0)
				return null;
			if (variadicMinimum is null && fixedCounts is [0])
				return "no arguments";

			var list = parts.Count == 1 ? parts[0] : $"{string.Join(", ", parts[..^1])} or {parts[^1]}";
			return variadicMinimum is null && fixedCounts is [1] ? "1 argument" : $"{list} arguments";
		}

		private static string DescribeCount(int count) => count switch
		{
			0 => "no arguments",
			1 => "1 argument",
			_ => $"{count} arguments",
		};
	}
}
