namespace Steverzag.PropertySelectors.ConditionSelectors
{
	internal record ConditionSelector<T> : PropertySelector<T>, IConditionSelector
	{
		public PropertySelector LeftExpression { get; init; } = null!;
		public PropertySelector? RightExpression { get; init; }
		public ConditionOperator Operator { get; init; }
		public override Type? PartType => typeof(bool);

		public ConditionSelector() : base(SelectorDefaults.ConditionOperation)
		{
			PropertyAccess = target => Implementations.CreateConditionExpression(target, this);
		}

		internal override Type? InitPartType() => null;

		private protected override string SegmentToString() => ConditionFormatter.FormatSegment(this, ChildSelector);
	}

	internal record ConditionSelector : PropertySelector, IConditionSelector
	{
		public PropertySelector LeftExpression { get; init; } = null!;
		public PropertySelector? RightExpression { get; init; }
		public ConditionOperator Operator { get; init; }
		public override Type? PartType => typeof(bool);

		public ConditionSelector() : base(SelectorDefaults.ConditionOperation)
		{
			PropertyAccess = target => Implementations.CreateConditionExpression(target, this);
		}

		private protected override string SegmentToString() => ConditionFormatter.FormatSegment(this, ChildSelector);
	}

	internal interface IConditionSelector : IOperatorSelector
	{
		ConditionOperator Operator { get; }
	}

	internal interface IOperatorSelector
	{
		PropertySelector LeftExpression { get; }
		PropertySelector? RightExpression { get; }
	}
}
