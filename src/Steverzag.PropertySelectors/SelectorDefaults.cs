using System;
using System.Collections.Generic;
using System.Linq;

namespace Steverzag.PropertySelectors
{
	/// <summary>
	/// The selector grammar's special characters and the name of every built-in function, for building selector text in
	/// code.
	/// </summary>
	/// <remarks>
	/// A function is written as its name followed by its arguments in parentheses, also when there are none:
	/// <c>SelectorDefaults.ElementFirst + "()"</c> is <c>First()</c>. The names are frozen with the grammar, so the
	/// values won't change within a major version. What each function does is described in "Function catalog" in
	/// <c>docs/property-selectors.md</c>, and <see cref="Metadata.FunctionCatalog"/> lists them at runtime with their
	/// signatures.
	/// </remarks>
	public static class SelectorDefaults
	{
		/// <summary>The pipe, <c>|</c>: passes the value on its left to the part on its right.</summary>
		public const string PropertyDelimiter = "|";
		internal const char ReservedPrefix = '$';
		internal const string LegacyFunctionStart = "$FN_";

		/// <summary><c>Count()</c>: the number of elements in a collection, as an <see cref="int"/>.</summary>
		public const string CountAggregateFunction = "Count";
		/// <summary><c>LongCount()</c>: the number of elements in a collection, as a <see cref="long"/>.</summary>
		public const string LongCountAggregateFunction = "LongCount";
		/// <summary><c>CountDistinct()</c>: the number of distinct non-null values in a collection, like SQL's <c>COUNT(DISTINCT x)</c>.</summary>
		public const string CountDistinctAggregateFunction = "CountDistinct";
		/// <summary><c>Sum()</c>: the sum of a collection of numbers. An empty collection sums to 0.</summary>
		public const string SumAggregateFunction = "Sum";
		/// <summary><c>Average()</c>: the average of a collection of numbers, or <see langword="null"/> for an empty collection.</summary>
		public const string AvgAggregateFunction = "Average";
		/// <summary><c>Min()</c>: the smallest value in a collection, or <see langword="null"/> for an empty collection.</summary>
		public const string MinAggregateFunction = "Min";
		/// <summary><c>Max()</c>: the largest value in a collection, or <see langword="null"/> for an empty collection.</summary>
		public const string MaxAggregateFunction = "Max";

		/// <summary><c>First()</c>: the first element of a collection, or the default value if it's empty.</summary>
		public const string ElementFirst = "First";
		/// <summary><c>Last()</c>: the last element of a collection, or the default value if it's empty.</summary>
		public const string ElementLast = "Last";
		/// <summary><c>ElementAt()</c>: the element at an index given as an integer literal, or the default value if there is none.</summary>
		public const string ElementAtIndex = "ElementAt";

		/// <summary><c>OrderBy()</c>: orders a collection by a key, ascending.</summary>
		public const string OrderAscending = "OrderBy";
		/// <summary><c>OrderByDescending()</c>: orders a collection by a key, descending.</summary>
		public const string OrderDescending = "OrderByDescending";
		/// <summary><c>ThenBy()</c>: adds an ascending key to an ordering. It must follow <c>OrderBy()</c> or <c>OrderByDescending()</c>.</summary>
		public const string ThenOrderByAscending = "ThenBy";
		/// <summary><c>ThenByDescending()</c>: adds a descending key to an ordering. It must follow <c>OrderBy()</c> or <c>OrderByDescending()</c>.</summary>
		public const string ThenOrderByDescending = "ThenByDescending";

		/// <summary><c>Ceiling()</c>: rounds a number up. Exact on a <see cref="decimal"/>.</summary>
		public const string MathCeiling = "Ceiling";
		/// <summary><c>Floor()</c>: rounds a number down. Exact on a <see cref="decimal"/>.</summary>
		public const string MathFloor = "Floor";
		/// <summary><c>Round()</c>: rounds a number, optionally to a number of decimal places. Exact on a <see cref="decimal"/>.</summary>
		public const string MathRound = "Round";
		/// <summary><c>Truncate()</c>: drops a number's fractional part. Exact on a <see cref="decimal"/>.</summary>
		public const string MathTruncate = "Truncate";
		/// <summary><c>Sign()</c>: -1, 0 or 1, by the sign of a number.</summary>
		public const string MathSign = "Sign";
		/// <summary><c>Pow()</c>: a number raised to a power.</summary>
		public const string MathPower = "Pow";
		/// <summary><c>Sqrt()</c>: the square root of a number.</summary>
		public const string MathSqrt = "Sqrt";
		/// <summary><c>Exp()</c>: e raised to a number.</summary>
		public const string MathExp = "Exp";
		/// <summary><c>Log()</c>: the natural logarithm of a number, or its logarithm in a given base.</summary>
		public const string MathLog = "Log";
		/// <summary><c>Log10()</c>: the base-10 logarithm of a number.</summary>
		public const string MathLog10 = "Log10";
		/// <summary><c>Sin()</c>: the sine of an angle in radians.</summary>
		public const string MathSin = "Sin";
		/// <summary><c>Cos()</c>: the cosine of an angle in radians.</summary>
		public const string MathCos = "Cos";
		/// <summary><c>Tan()</c>: the tangent of an angle in radians.</summary>
		public const string MathTan = "Tan";
		/// <summary><c>Asin()</c>: the angle, in radians, whose sine is a number.</summary>
		public const string MathAsin = "Asin";
		/// <summary><c>Acos()</c>: the angle, in radians, whose cosine is a number.</summary>
		public const string MathAcos = "Acos";
		/// <summary><c>Atan()</c>: the angle, in radians, whose tangent is a number.</summary>
		public const string MathAtan = "Atan";
		/// <summary><c>Atan2()</c>: the angle, in radians, of the point (x, y), given y and x.</summary>
		public const string MathAtan2 = "Atan2";
		/// <summary>
		/// <c>Greatest()</c>: the larger of two values in the same row, ignoring a null. For the largest value in a
		/// collection, use <see cref="MaxAggregateFunction"/>.
		/// </summary>
		public const string MathMax = "Greatest";
		/// <summary>
		/// <c>Least()</c>: the smaller of two values in the same row, ignoring a null. For the smallest value in a
		/// collection, use <see cref="MinAggregateFunction"/>.
		/// </summary>
		public const string MathMin = "Least";

		/// <summary><c>ToUpper()</c>: a string in upper case.</summary>
		public const string StringToUpper = "ToUpper";
		/// <summary><c>ToLower()</c>: a string in lower case.</summary>
		public const string StringToLower = "ToLower";
		/// <summary><c>Trim()</c>: a string without leading and trailing white space.</summary>
		public const string StringTrim = "Trim";
		/// <summary><c>TrimStart()</c>: a string without leading white space.</summary>
		public const string StringTrimStart = "TrimStart";
		/// <summary><c>TrimEnd()</c>: a string without trailing white space.</summary>
		public const string StringTrimEnd = "TrimEnd";
		/// <summary><c>Substring()</c>: part of a string, from a start index and optionally for a length.</summary>
		public const string StringSubstring = "Substring";
		/// <summary><c>IndexOf()</c>: the index of the first occurrence of a string, or -1.</summary>
		public const string StringIndexOf = "IndexOf";
		/// <summary><c>Replace()</c>: a string with every occurrence of one string replaced by another.</summary>
		public const string StringReplace = "Replace";
		/// <summary><c>Contains()</c>: whether a string contains another.</summary>
		public const string StringContains = "Contains";
		/// <summary><c>StartsWith()</c>: whether a string starts with another.</summary>
		public const string StringStartsWith = "StartsWith";
		/// <summary><c>EndsWith()</c>: whether a string ends with another.</summary>
		public const string StringEndsWith = "EndsWith";
		/// <summary><c>Concat()</c>: strings joined end to end.</summary>
		public const string StringConcat = "Concat";
		/// <summary><c>Join()</c>: values joined with a separator. It takes no piped value.</summary>
		public const string StringJoin = "Join";
		/// <summary><c>Compare()</c>: a negative number, 0 or a positive number, by how two strings sort.</summary>
		public const string StringCompare = "Compare";
		/// <summary><c>IsNullOrEmpty()</c>: whether a string is null or empty.</summary>
		public const string StringIsNullOrEmpty = "IsNullOrEmpty";
		/// <summary><c>IsNullOrWhiteSpace()</c>: whether a string is null, empty or only white space.</summary>
		public const string StringIsNullOrWhiteSpace = "IsNullOrWhiteSpace";

		/// <summary><c>AddYears()</c>: a date plus a number of years. Takes <see cref="DateTime"/>, <see cref="DateTimeOffset"/> and <see cref="DateOnly"/>.</summary>
		public const string DateAddYears = "AddYears";
		/// <summary><c>AddMonths()</c>: a date plus a number of months. Takes <see cref="DateTime"/>, <see cref="DateTimeOffset"/> and <see cref="DateOnly"/>.</summary>
		public const string DateAddMonths = "AddMonths";
		/// <summary><c>AddDays()</c>: a date plus a number of days. Takes <see cref="DateTime"/>, <see cref="DateTimeOffset"/> and <see cref="DateOnly"/>.</summary>
		public const string DateAddDays = "AddDays";
		/// <summary><c>AddHours()</c>: a date or time plus a number of hours. Takes <see cref="DateTime"/>, <see cref="DateTimeOffset"/> and <see cref="TimeOnly"/>.</summary>
		public const string DateAddHours = "AddHours";
		/// <summary><c>AddMinutes()</c>: a date or time plus a number of minutes. Takes <see cref="DateTime"/>, <see cref="DateTimeOffset"/> and <see cref="TimeOnly"/>.</summary>
		public const string DateAddMinutes = "AddMinutes";
		/// <summary><c>AddSeconds()</c>: a date plus a number of seconds. Takes <see cref="DateTime"/> and <see cref="DateTimeOffset"/>.</summary>
		public const string DateAddSeconds = "AddSeconds";
		/// <summary><c>AddMilliseconds()</c>: a date plus a number of milliseconds. Takes <see cref="DateTime"/> and <see cref="DateTimeOffset"/>.</summary>
		public const string DateAddMilliseconds = "AddMilliseconds";
		/// <summary><c>Now()</c>: the current local date and time. It takes no piped value.</summary>
		public const string DateNow = "Now";
		/// <summary><c>UtcNow()</c>: the current UTC date and time. It takes no piped value.</summary>
		public const string DateUtcNow = "UtcNow";
		/// <summary><c>NowOffset()</c>: the current local date and time as a <see cref="DateTimeOffset"/>. It takes no piped value.</summary>
		public const string DateNowOffset = "NowOffset";
		/// <summary><c>UtcNowOffset()</c>: the current UTC date and time as a <see cref="DateTimeOffset"/>. It takes no piped value.</summary>
		public const string DateUtcNowOffset = "UtcNowOffset";
		/// <summary>
		/// <c>DiffDays()</c>: the days elapsed from a start to an end, as a <see cref="double"/> (<c>End|DiffDays(Start)</c>).
		/// Takes two <see cref="DateTime"/>, <see cref="DateTimeOffset"/> or <see cref="DateOnly"/> values of the same type.
		/// </summary>
		public const string DateDiffDays = "DiffDays";
		/// <summary><c>DiffHours()</c>: the hours elapsed from a start to an end, as a <see cref="double"/>. Takes the same types as <see cref="DateDiffDays"/>.</summary>
		public const string DateDiffHours = "DiffHours";
		/// <summary><c>DiffMinutes()</c>: the minutes elapsed from a start to an end, as a <see cref="double"/>. Takes the same types as <see cref="DateDiffDays"/>.</summary>
		public const string DateDiffMinutes = "DiffMinutes";
		/// <summary><c>DiffSeconds()</c>: the seconds elapsed from a start to an end, as a <see cref="double"/>. Takes the same types as <see cref="DateDiffDays"/>.</summary>
		public const string DateDiffSeconds = "DiffSeconds";
		/// <summary><c>DiffWeeks()</c>: the weeks elapsed from a start to an end, as a <see cref="double"/> (days / 7). Takes the same types as <see cref="DateDiffDays"/>.</summary>
		public const string DateDiffWeeks = "DiffWeeks";
		/// <summary>
		/// <c>DiffMonths()</c>: the complete months from a start to an end, as an <see cref="int"/>: a month counts once the
		/// end's day of the month and time of day have reached the start's (a <see cref="DateTimeOffset"/> is read in UTC).
		/// Takes the same types as <see cref="DateDiffDays"/>.
		/// </summary>
		public const string DateDiffMonths = "DiffMonths";
		/// <summary><c>DiffYears()</c>: the complete years from a start to an end, as an <see cref="int"/> (complete months / 12), such as an age. Takes the same types as <see cref="DateDiffDays"/>.</summary>
		public const string DateDiffYears = "DiffYears";
		/// <summary><c>Today()</c>: the current local date, at midnight. It takes no piped value.</summary>
		public const string DateToday = "Today";
		/// <summary><c>DateTime()</c>: a <see cref="DateTime"/> literal from a quoted string, read in the invariant culture, such as <c>"2024-01-31T08:30:00Z"</c>.</summary>
		public const string DateTimeLiteral = "DateTime";
		/// <summary>
		/// <c>DateTimeOffset()</c>: a <see cref="DateTimeOffset"/> literal from a quoted string with <c>Z</c> or an offset, read
		/// in the invariant culture, such as <c>"2024-01-31T08:30:00+02:00"</c>. The offset is kept.
		/// </summary>
		public const string DateTimeOffsetLiteral = "DateTimeOffset";
		/// <summary><c>DateOnly()</c>: a <see cref="DateOnly"/> literal from a quoted string, read in the invariant culture, such as <c>"2024-01-31"</c>.</summary>
		public const string DateOnlyLiteral = "DateOnly";
		/// <summary><c>TimeOnly()</c>: a <see cref="TimeOnly"/> literal from a quoted string, read in the invariant culture, such as <c>"08:30"</c>.</summary>
		public const string TimeOnlyLiteral = "TimeOnly";

		/// <summary>
		/// <c>ToInt()</c>: a number as an <see cref="int"/>. A <see cref="double"/> or <see cref="decimal"/> is truncated, the same on
		/// every provider; a value out of range is an error (an <see cref="OverflowException"/> in memory). Text isn't converted.
		/// </summary>
		public const string ToInt = "ToInt";
		/// <summary><c>ToLong()</c>: a number as a <see cref="long"/>, truncated and checked as <see cref="ToInt"/>.</summary>
		public const string ToLong = "ToLong";
		/// <summary><c>ToDouble()</c>: a number as a <see cref="double"/>.</summary>
		public const string ToDouble = "ToDouble";
		/// <summary>
		/// <c>ToDecimal()</c>: an integer as a <see cref="decimal"/>. Not a <see cref="double"/>: SQL Server would keep two
		/// decimals and SQLite would give text.
		/// </summary>
		public const string ToDecimal = "ToDecimal";
		/// <summary>
		/// <c>ToText()</c>: an integer, a <see cref="decimal"/> or a <see cref="bool"/> as text. A decimal keeps the scale the
		/// database stores (<c>"10.50"</c> on a <c>decimal(18, 2)</c> column). Not a <see cref="double"/>: SQL Server keeps six
		/// significant digits.
		/// </summary>
		public const string ToText = "ToText";
		/// <summary>
		/// <c>ToDateOnly()</c>: a <see cref="DateTime"/>'s date, as a <see cref="DateOnly"/> (<see cref="DateOnly.FromDateTime"/>).
		/// Translated on SQLite, SQL Server and PostgreSQL.
		/// </summary>
		public const string ToDateOnly = "ToDateOnly";

		/// <summary><c>Coalesce()</c>: the piped value, or else the first of its arguments that isn't null, like C#'s <c>??</c>.</summary>
		public const string Coalesce = "Coalesce";

		/// <summary>
		/// <c>If()</c>: the value of the first condition that is true, like SQL's <c>CASE WHEN</c>. The arguments are pairs of a
		/// <see cref="bool"/> condition and its value, optionally followed by a value for when no condition is true:
		/// <c>If(Price &lt; 10, "Cheap", Price &lt; 100, "Mid", "Premium")</c>. Without that last value, the result is null when
		/// no condition is true. A piped value is the first condition.
		/// </summary>
		public const string If = "If";
		/// <summary>
		/// <c>Switch()</c>: the value paired with the first match that equals the piped value, like SQL's <c>CASE x WHEN</c>.
		/// The arguments are pairs of a match and its value, optionally followed by a value for when nothing matches:
		/// <c>Status|Switch("Open", 1, "Pending", 2, 3)</c>. A match is compared with <c>==</c>'s rules. Without that last
		/// value, the result is null when nothing matches, and a null piped value matches nothing.
		/// </summary>
		public const string Switch = "Switch";

		internal const string ArithmeticOperation = "$ARITH_OPERATION";
		internal const string ConditionOperation = "$CONDITION";
		/// <summary>The character <c>:</c>, reserved for future syntax. It can appear only inside a quoted string.</summary>
		public const char ReservedCharacter = ':';
		/// <summary>The property-name escape, <c>@</c>: <c>@True</c> names a property called <c>True</c> instead of the literal.</summary>
		public const char PropertyNameEscape = '@';
	}
}
