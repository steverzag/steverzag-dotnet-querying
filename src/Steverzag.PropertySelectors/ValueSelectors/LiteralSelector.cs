using System.Linq.Expressions;

namespace Steverzag.PropertySelectors.ValueSelectors
{
	internal interface ILiteralSelector
	{
		object Value { get; }
	}

	internal sealed record LiteralSelector<T> : PropertySelector<T>, ILiteralSelector
	{
		public object Value { get; }
		public override Type? PartType { get; internal init; }

		public LiteralSelector(object value) : base(SelectorLiteral.Format(value))
		{
			Value = value;
			PartType = value.GetType();
			PropertyAccess = _ => Expression.Constant(value, value.GetType());
		}

		internal override Type? InitPartType() => null;
	}

	internal sealed record LiteralSelector : PropertySelector, ILiteralSelector
	{
		public object Value { get; }
		public override Type? PartType { get; internal init; }

		public LiteralSelector(object value) : base(SelectorLiteral.Format(value))
		{
			Value = value;
			PartType = value.GetType();
			PropertyAccess = _ => Expression.Constant(value, value.GetType());
		}
	}
}
