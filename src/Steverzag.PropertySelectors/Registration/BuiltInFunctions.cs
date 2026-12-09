namespace Steverzag.PropertySelectors.Registration
{
	internal sealed record BuiltInFunction(string Name, IReadOnlyList<FunctionSignature> Signatures, FunctionOptions Options);

	internal static class BuiltInFunctions
	{
		internal static readonly IReadOnlyList<BuiltInFunction> All =
		[
			AggregationSelectors.AvgAggregation.Function,
			AggregationSelectors.CountAggregation.Function,
			AggregationSelectors.CountDistinctAggregation.Function,
			AggregationSelectors.LongCountAggregation.Function,
			AggregationSelectors.MaxAggregation.Function,
			AggregationSelectors.MinAggregation.Function,
			AggregationSelectors.SumAggregation.Function,

			ArithmeticSelectors.MathAcos.Function,
			ArithmeticSelectors.MathAsin.Function,
			ArithmeticSelectors.MathAtan.Function,
			ArithmeticSelectors.MathAtan2.Function,
			ArithmeticSelectors.MathCeiling.Function,
			ArithmeticSelectors.MathCos.Function,
			ArithmeticSelectors.MathExp.Function,
			ArithmeticSelectors.MathFloor.Function,
			ArithmeticSelectors.MathLog.Function,
			ArithmeticSelectors.MathLog10.Function,
			ArithmeticSelectors.MathMax.Function,
			ArithmeticSelectors.MathMin.Function,
			ArithmeticSelectors.MathPow.Function,
			ArithmeticSelectors.MathRound.Function,
			ArithmeticSelectors.MathSign.Function,
			ArithmeticSelectors.MathSin.Function,
			ArithmeticSelectors.MathSqrt.Function,
			ArithmeticSelectors.MathTan.Function,
			ArithmeticSelectors.MathTruncate.Function,

			DateSelectors.DateAddDays.Function,
			DateSelectors.DateAddHours.Function,
			DateSelectors.DateAddMilliseconds.Function,
			DateSelectors.DateAddMinutes.Function,
			DateSelectors.DateAddMonths.Function,
			DateSelectors.DateAddSeconds.Function,
			DateSelectors.DateAddYears.Function,
			DateSelectors.DateDiffDays.Function,
			DateSelectors.DateDiffHours.Function,
			DateSelectors.DateDiffMinutes.Function,
			DateSelectors.DateDiffMonths.Function,
			DateSelectors.DateDiffSeconds.Function,
			DateSelectors.DateDiffWeeks.Function,
			DateSelectors.DateDiffYears.Function,
			DateSelectors.DateNow.Function,
			DateSelectors.DateNowOffset.Function,
			DateSelectors.DateOnlyLiteral.Function,
			DateSelectors.DateTimeLiteral.Function,
			DateSelectors.DateTimeOffsetLiteral.Function,
			DateSelectors.DateToday.Function,
			DateSelectors.DateUtcNow.Function,
			DateSelectors.DateUtcNowOffset.Function,
			DateSelectors.TimeOnlyLiteral.Function,

			ElementSelectors.ElementAt.Function,
			ElementSelectors.FirstElement.Function,
			ElementSelectors.LastElement.Function,

			ConversionSelectors.Casts.ToInt,
			ConversionSelectors.Casts.ToLong,
			ConversionSelectors.Casts.ToDouble,
			ConversionSelectors.Casts.ToDecimal,
			ConversionSelectors.Casts.ToText,

			NullSelectors.Coalesce.Function,

			ConditionalSelectors.If.Function,
			ConditionalSelectors.Switch.Function,

			OrderingSelectors.OrderByAscending.Function,
			OrderingSelectors.OrderByDescending.Function,
			OrderingSelectors.ThenOrderByAscending.Function,
			OrderingSelectors.ThenOrderByDescending.Function,

			StringSelectors.StringCompare.Function,
			StringSelectors.StringConcat.Function,
			StringSelectors.StringContains.Function,
			StringSelectors.StringEndsWith.Function,
			StringSelectors.StringIndexOf.Function,
			StringSelectors.StringIsNullOrEmpty.Function,
			StringSelectors.StringIsNullOrWhiteSpace.Function,
			StringSelectors.StringJoin.Function,
			StringSelectors.StringReplace.Function,
			StringSelectors.StringStartsWith.Function,
			StringSelectors.StringSubstring.Function,
			StringSelectors.StringToLower.Function,
			StringSelectors.StringToUpper.Function,
			StringSelectors.StringTrim.Function,
			StringSelectors.StringTrimEnd.Function,
			StringSelectors.StringTrimStart.Function,
		];
	}
}
