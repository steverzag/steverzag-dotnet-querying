using System.Linq.Expressions;

namespace Steverzag.PropertySelectors.ValueSelectors
{
	internal interface ILiteralSelector
	{
		object Value { get; }

		PropertySelector WithValue(object value);
	}

	internal sealed record LiteralSelector<T> : PropertySelector<T>, ILiteralSelector
	{
		public object Value { get; private init; }
		public bool AsParameter { get; }
		public override Type? PartType { get; internal init; }

		private protected override string SegmentToString() => LiteralText.Segment(PlainValue, ChildSelector);

		public LiteralSelector(object value, bool asParameter = false) : base(SelectorLiteral.Format(value))
		{
			Value = value;
			AsParameter = asParameter;
			PartType = value.GetType();
			PropertyAccess = _ => Build(value, asParameter);
		}

		internal override Type? InitPartType() => null;

		public PropertySelector WithValue(object value)
			=> this with { Value = value, PartType = value.GetType(), PropertyAccess = _ => Build(value, AsParameter) };

		internal static Expression Build(object value, bool asParameter)
			=> asParameter ? ParameterValue.Create(value, value.GetType()) : Expression.Constant(value, value.GetType());
	}

	internal sealed record LiteralSelector : PropertySelector, ILiteralSelector
	{
		public object Value { get; private init; }
		public bool AsParameter { get; }
		public override Type? PartType { get; internal init; }

		private protected override string SegmentToString() => LiteralText.Segment(PlainValue, ChildSelector);

		public LiteralSelector(object value, bool asParameter = false) : base(SelectorLiteral.Format(value))
		{
			Value = value;
			AsParameter = asParameter;
			PartType = value.GetType();
			PropertyAccess = _ => LiteralSelector<object>.Build(value, asParameter);
		}

		public PropertySelector WithValue(object value)
			=> this with { Value = value, PartType = value.GetType(), PropertyAccess = _ => LiteralSelector<object>.Build(value, AsParameter) };
	}

	internal static class LiteralText
	{
		internal static string Segment(string text, PropertySelector? child)
			=> child is not null && text.StartsWith('-') ? $"({text})" : text;
	}
}
