namespace Steverzag.PropertySelectors.ConditionSelectors
{
	internal interface INullLiteralSelector;

	internal sealed record NullLiteralSelector<T> : PropertySelector<T>, INullLiteralSelector
	{
		public NullLiteralSelector() : base(ConditionUtils.NullKeyword)
		{
			PropertyAccess = _ => throw new InvalidOperationException(ConditionUtils.NullOutsideEqualityDetail);
		}

		internal override Type? InitPartType() => null;
	}

	internal sealed record NullLiteralSelector : PropertySelector, INullLiteralSelector
	{
		public NullLiteralSelector() : base(ConditionUtils.NullKeyword)
		{
			PropertyAccess = _ => throw new InvalidOperationException(ConditionUtils.NullOutsideEqualityDetail);
		}
	}
}
