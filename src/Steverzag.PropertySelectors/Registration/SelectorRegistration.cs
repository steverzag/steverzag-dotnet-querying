namespace Steverzag.PropertySelectors.Registration
{
	internal sealed record SelectorRegistration(Type? OpenGenericSelectorType, Type? NonGenericSelectorType, FunctionTable? Table = null);

	internal sealed record FunctionTable(string Name, IReadOnlyList<FunctionSignature> Signatures, FunctionOptions Options)
	{
		internal bool IsTyped { get; init; }

		internal bool SameAs(FunctionTable other) =>
			Options == other.Options && Signatures.SequenceEqual(other.Signatures);
	}

	internal sealed record TableFunctionSelector<T> : FunctionPropertySelector<T>
	{
		internal TableFunctionSelector(string token, List<PropertySelector> parameters, FunctionTable table)
			: base(token, parameters, table.Signatures, table.Options.Arguments)
		{
		}
	}

	internal sealed record TableFunctionSelector : FunctionPropertySelector
	{
		internal TableFunctionSelector(string token, List<PropertySelector> parameters, FunctionTable table)
			: base(token, parameters, table.Signatures, table.Options.Arguments)
		{
		}
	}
}
