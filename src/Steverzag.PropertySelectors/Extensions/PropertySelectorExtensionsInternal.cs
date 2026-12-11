using Steverzag.PropertySelectors.ArithmeticSelectors;
using Steverzag.PropertySelectors.ValueSelectors;
using System.Buffers;

namespace Steverzag.PropertySelectors
{
	internal readonly record struct SelectorPartText(string Text, int Offset);

	internal readonly record struct SelectorExpressionAnalysis(bool IsTopLevelArithmetic, List<SelectorPartText> Parts);

	internal static class PropertySelectorExtensionsInternal
	{
		private static readonly SearchValues<char> ArithmeticOperatorChars = SearchValues.Create("+-*/<>=!&");

		internal static SelectorExpressionAnalysis AnalyzePropertySelector(this string expression)
		{
			if (expression.Length == 0)
				return new SelectorExpressionAnalysis(false, []);

			if (ValueSelectorFactory.IsNumberLiteral(expression.Trim()))
				return new SelectorExpressionAnalysis(false, [Trimmed(expression, 0, expression.Length)]);

			var mayBeArithmetic = expression.AsSpan().ContainsAny(ArithmeticOperatorChars);

			var parts = new List<SelectorPartText>();
			var parenthesesDepth = 0;
			var lastOpenParenthesis = -1;
			var partStartIndex = 0;
			var selectorDelimiter = SelectorDefaults.PropertyDelimiter[0];

			for (int i = 0; i < expression.Length; i++)
			{
				var c = expression[i];

				if (c == '"')
				{
					i = expression.EndOfQuotedLiteralOrThrow(i);
					continue;
				}

				if (c == SelectorDefaults.ReservedCharacter && !StartsName(expression, i))
					throw ReservedCharacter(expression, i);

				if (c == SelectorDefaults.ReservedPrefix)
					throw ReservedSyntax.ReservedPrefix(expression, i);

				if (c == '(')
				{
					parenthesesDepth++;
					lastOpenParenthesis = i;
					continue;
				}
				if (c == ')')
				{
					if (parenthesesDepth == 0)
						throw new SelectorParseException("Unbalanced parentheses: unexpected ')'.", expression, i, ")");

					parenthesesDepth--;
					continue;
				}
				if (parenthesesDepth > 0)
					continue;

				if (c is '+' or '-' && IsExponentSign(expression, i))
					continue;

				if (mayBeArithmetic && (c is '+' or '-' or '*' or '/' || ArithmeticOperationTokenizer.IsConditionOperatorStart(c)))
					return new SelectorExpressionAnalysis(true, []);

				if (c == selectorDelimiter && i + 1 < expression.Length && expression[i + 1] == selectorDelimiter)
					return new SelectorExpressionAnalysis(true, []);

				if (c == selectorDelimiter)
				{
					parts.Add(Part(expression, partStartIndex, i));
					partStartIndex = i + 1;
				}
			}

			if (parenthesesDepth != 0)
				throw new SelectorParseException($"Unbalanced parentheses: {parenthesesDepth} unclosed '('.", expression, lastOpenParenthesis, "(");

			parts.Add(Part(expression, partStartIndex, expression.Length));

			if (parts[0].Text.StartsWith('('))
				return new SelectorExpressionAnalysis(true, []);

			foreach (var part in parts.Skip(1))
			{
				if (part.Text.StartsWith('('))
					throw new SelectorParseException($"A group can only start a selector, not follow '{SelectorDefaults.PropertyDelimiter}'.", expression, part.Offset, part.Text);
			}

			return new SelectorExpressionAnalysis(false, parts);
		}

		private static bool IsExponentSign(string text, int sign)
		{
			if (sign < 2 || text[sign - 1] is not ('e' or 'E') || sign + 1 >= text.Length || !char.IsDigit(text[sign + 1]))
				return false;

			var start = sign - 1;
			while (start > 0 && (char.IsDigit(text[start - 1]) || text[start - 1] == '.'))
				start--;

			return start < sign - 1 && char.IsDigit(text[start]) && (start == 0 || !(char.IsLetterOrDigit(text[start - 1]) || text[start - 1] is '_' or '@' or '.'));
		}

		internal static bool StartsName(string text, int colon)
		{
			if (colon + 1 >= text.Length || !(char.IsLetter(text[colon + 1]) || text[colon + 1] == '_'))
				return false;

			var previous = colon - 1;
			while (previous >= 0 && char.IsWhiteSpace(text[previous]))
				previous--;

			return previous < 0 || text[previous] is '(' or ',' or '|' or '+' or '-' or '*' or '/' or '<' or '>' or '=' or '!' or '&';
		}

		internal static SelectorParseException ReservedCharacter(string expression, int position)
			=> new($"'{SelectorDefaults.ReservedCharacter}' is reserved; write it inside a quoted string to use it as text.", expression, position, SelectorDefaults.ReservedCharacter.ToString());

		private static SelectorPartText Part(string expression, int start, int end)
		{
			var part = Trimmed(expression, start, end);
			if (part.Text.Length == 0)
				throw new SelectorParseException($"Empty part: '{SelectorDefaults.PropertyDelimiter}' must sit between two parts.", expression, start, SelectorDefaults.PropertyDelimiter);

			return part;
		}

		private static SelectorPartText Trimmed(string expression, int start, int end)
		{
			while (start < end && char.IsWhiteSpace(expression[start]))
				start++;
			while (end > start && char.IsWhiteSpace(expression[end - 1]))
				end--;

			return new SelectorPartText(expression[start..end], start);
		}

		internal static int EndOfQuotedLiteral(this string text, int openingQuoteIndex)
			=> text.TryFindEndOfQuotedLiteral(openingQuoteIndex, out var end) ? end : text.Length - 1;

		internal static int EndOfQuotedLiteralOrThrow(this string text, int openingQuoteIndex)
			=> text.TryFindEndOfQuotedLiteral(openingQuoteIndex, out var end)
				? end
				: throw new SelectorParseException("Unterminated string literal: a '\"' is never closed.", text, openingQuoteIndex, text[openingQuoteIndex..]);

		private static bool TryFindEndOfQuotedLiteral(this string text, int openingQuoteIndex, out int end)
		{
			var index = openingQuoteIndex + 1;

			while (true)
			{
				var closingQuoteIndex = text.IndexOf('"', index);
				if (closingQuoteIndex == -1)
				{
					end = -1;
					return false;
				}

				if (closingQuoteIndex + 1 < text.Length && text[closingQuoteIndex + 1] == '"')
				{
					index = closingQuoteIndex + 2;
					continue;
				}

				end = closingQuoteIndex;
				return true;
			}
		}
	}
}
