using Steverzag.PropertySelectors.Extensions;

namespace Steverzag.PropertySelectors
{
	internal static class LegacySyntax
	{
		private static readonly Dictionary<string, string> Names = new(StringComparer.Ordinal)
		{
			["AGGR_COUNT"] = SelectorDefaults.CountAggregateFunction,
			["AGGR_LONG_COUNT"] = SelectorDefaults.LongCountAggregateFunction,
			["AGGR_COUNTDISTINCT"] = SelectorDefaults.CountDistinctAggregateFunction,
			["AGGR_SUM"] = SelectorDefaults.SumAggregateFunction,
			["AGGR_AVG"] = SelectorDefaults.AvgAggregateFunction,
			["AGGR_MIN"] = SelectorDefaults.MinAggregateFunction,
			["AGGR_MAX"] = SelectorDefaults.MaxAggregateFunction,
			["ELM_FIRST"] = SelectorDefaults.ElementFirst,
			["ELM_LAST"] = SelectorDefaults.ElementLast,
			["ELM_ATINDEX"] = SelectorDefaults.ElementAtIndex,
			["ORDER_ASC"] = SelectorDefaults.OrderAscending,
			["ORDER_DESC"] = SelectorDefaults.OrderDescending,
			["THEN_ORDER_ASC"] = SelectorDefaults.ThenOrderByAscending,
			["THEN_ORDER_DESC"] = SelectorDefaults.ThenOrderByDescending,
			["MATH_CEILING"] = SelectorDefaults.MathCeiling,
			["MATH_FLOOR"] = SelectorDefaults.MathFloor,
			["MATH_ROUND"] = SelectorDefaults.MathRound,
			["MATH_TRUNCATE"] = SelectorDefaults.MathTruncate,
			["MATH_SIGN"] = SelectorDefaults.MathSign,
			["MATH_POW"] = SelectorDefaults.MathPower,
			["MATH_SQRT"] = SelectorDefaults.MathSqrt,
			["MATH_EXP"] = SelectorDefaults.MathExp,
			["MATH_LOG"] = SelectorDefaults.MathLog,
			["MATH_LOG10"] = SelectorDefaults.MathLog10,
			["MATH_SIN"] = SelectorDefaults.MathSin,
			["MATH_COS"] = SelectorDefaults.MathCos,
			["MATH_TAN"] = SelectorDefaults.MathTan,
			["MATH_ASIN"] = SelectorDefaults.MathAsin,
			["MATH_ACOS"] = SelectorDefaults.MathAcos,
			["MATH_ATAN"] = SelectorDefaults.MathAtan,
			["MATH_ATAN2"] = SelectorDefaults.MathAtan2,
			["MATH_MAX"] = SelectorDefaults.MathMax,
			["MATH_MIN"] = SelectorDefaults.MathMin,
			["STR_TOUPPER"] = SelectorDefaults.StringToUpper,
			["STR_TOLOWER"] = SelectorDefaults.StringToLower,
			["STR_TRIM"] = SelectorDefaults.StringTrim,
			["STR_TRIMSTART"] = SelectorDefaults.StringTrimStart,
			["STR_TRIMEND"] = SelectorDefaults.StringTrimEnd,
			["STR_SUBSTRING"] = SelectorDefaults.StringSubstring,
			["STR_INDEXOF"] = SelectorDefaults.StringIndexOf,
			["STR_REPLACE"] = SelectorDefaults.StringReplace,
			["STR_CONTAINS"] = SelectorDefaults.StringContains,
			["STR_STARTSWITH"] = SelectorDefaults.StringStartsWith,
			["STR_ENDSWITH"] = SelectorDefaults.StringEndsWith,
			["STR_CONCAT"] = SelectorDefaults.StringConcat,
			["STR_JOIN"] = SelectorDefaults.StringJoin,
			["STR_COMPARE"] = SelectorDefaults.StringCompare,
			["STR_ISNULLOREMPTY"] = SelectorDefaults.StringIsNullOrEmpty,
			["STR_ISNULLORWHITESPACE"] = SelectorDefaults.StringIsNullOrWhiteSpace,
			["DT_ADDYEARS"] = SelectorDefaults.DateAddYears,
			["DT_ADDMONTHS"] = SelectorDefaults.DateAddMonths,
			["DT_ADDDAYS"] = SelectorDefaults.DateAddDays,
			["DT_ADDHOURS"] = SelectorDefaults.DateAddHours,
			["DT_ADDMINUTES"] = SelectorDefaults.DateAddMinutes,
			["DT_ADDSECONDS"] = SelectorDefaults.DateAddSeconds,
			["DT_ADDMILLISECONDS"] = SelectorDefaults.DateAddMilliseconds,
			["DT_NOW"] = SelectorDefaults.DateNow,
			["DT_UTCNOW"] = SelectorDefaults.DateUtcNow,
			["DT_NOWOFFSET"] = SelectorDefaults.DateNowOffset,
			["DT_UTCNOWOFFSET"] = SelectorDefaults.DateUtcNowOffset,
			["DT_TODAY"] = SelectorDefaults.DateToday,
			["DT_DATETIME"] = SelectorDefaults.DateTimeLiteral,
			["DT_DATEONLY"] = SelectorDefaults.DateOnlyLiteral,
			["DT_TIMEONLY"] = SelectorDefaults.TimeOnlyLiteral,
			["DT_DIFFDAYS"] = SelectorDefaults.DateDiffDays,
			["DT_DIFFHOURS"] = SelectorDefaults.DateDiffHours,
			["DT_DIFFMINUTES"] = SelectorDefaults.DateDiffMinutes,
			["DT_DIFFSECONDS"] = SelectorDefaults.DateDiffSeconds,
			["DT_DIFFWEEKS"] = SelectorDefaults.DateDiffWeeks,
			["DT_DIFFMONTHS"] = SelectorDefaults.DateDiffMonths,
			["DT_DIFFYEARS"] = SelectorDefaults.DateDiffYears,
			["COALESCE"] = SelectorDefaults.Coalesce,
		};

		internal static SelectorParseException ReservedPrefix(string text, int position)
		{
			if (!text.AsSpan(position).StartsWith(SelectorDefaults.LegacyFunctionStart, StringComparison.Ordinal))
				return new($"'{SelectorDefaults.ReservedPrefix}' is reserved; write it inside a quoted string to use it as text.",
					text, position, SelectorDefaults.ReservedPrefix.ToString());

			var end = position + SelectorDefaults.LegacyFunctionStart.Length;
			while (end < text.Length && (char.IsAsciiLetterOrDigit(text[end]) || text[end] == '_'))
				end++;

			var token = text[position..end];
			var body = token[SelectorDefaults.LegacyFunctionStart.Length..];
			var replacement = body == "STR_LENGTH" ? "the 'Length' property"
				: Names.TryGetValue(body, out var name) ? $"'{name}({Arguments(text, end)})'"
				: "the function by its name, such as 'First()'";

			return new($"'{token}' is the old syntax. Write {replacement}.", text, position, token);
		}

		private static string Arguments(string text, int open)
		{
			if (open >= text.Length || text[open] != '(')
				return string.Empty;

			var depth = 0;
			for (var i = open; i < text.Length; i++)
			{
				var c = text[i];
				if (c == '"')
					i = text.EndOfQuotedLiteral(i);
				else if (c == '(')
					depth++;
				else if (c == ')' && --depth == 0)
				{
					var arguments = text[(open + 1)..i].Trim();
					return arguments.Contains(SelectorDefaults.LegacyFunctionStart, StringComparison.Ordinal) ? "…" : arguments;
				}
			}

			return "…";
		}
	}
}
