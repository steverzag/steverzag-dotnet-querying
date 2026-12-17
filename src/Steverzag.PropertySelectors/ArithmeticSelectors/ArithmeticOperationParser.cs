using Steverzag.PropertySelectors.ConditionSelectors;
using Steverzag.PropertySelectors.ValueSelectors;

namespace Steverzag.PropertySelectors.ArithmeticSelectors
{
	internal class ArithmeticOperationParser
	{
		private sealed record NodeFactory(
			Func<string, PropertySelector> Operand,
			Func<PropertySelector, PropertySelector?, ArithmeticOperator, PropertySelector> Arithmetic,
			Func<PropertySelector, PropertySelector?, ConditionOperator, PropertySelector> Condition,
			Func<object, PropertySelector> Parameter,
			Func<PropertySelector> Null,
			Func<PropertySelector, string, ArithmeticOperationToken, PropertySelector> Chain);

		private readonly string _text;
		private readonly List<ArithmeticOperationToken> _tokens;
		private readonly HashSet<PropertySelector> _groups = new(ReferenceEqualityComparer.Instance);
		private readonly Dictionary<PropertySelector, ArithmeticOperationToken> _operands = new(ReferenceEqualityComparer.Instance);
		private int _pos;
		private bool _isCondition;
		private NodeFactory _create = null!;

		public ArithmeticOperationParser(string text, List<ArithmeticOperationToken> tokens)
		{
			_text = text;
			_tokens = tokens;
		}

		public PropertySelector<T> Parse<T>()
		{
			return (PropertySelector<T>)Parse(new NodeFactory(
				text => (PropertySelector<T>)text,
				(left, right, op) => new ArithmeticOperationSelector<T> { LeftExpression = left, RightExpression = right, Operator = op },
				(left, right, op) => new ConditionSelector<T> { LeftExpression = left, RightExpression = right, Operator = op },
				value => new LiteralSelector<T>(value, asParameter: true),
				() => new NullLiteralSelector<T>(),
				(head, groupText, tail) => PropertySelector<T>.Chain(_text, TailParts(tail), (PropertySelector<T>)head, groupText)));
		}

		public PropertySelector Parse()
		{
			return Parse(new NodeFactory(
				text => (PropertySelector)text,
				(left, right, op) => new ArithmeticOperationSelector { LeftExpression = left, RightExpression = right, Operator = op },
				(left, right, op) => new ConditionSelector { LeftExpression = left, RightExpression = right, Operator = op },
				value => new LiteralSelector(value, asParameter: true),
				() => new NullLiteralSelector(),
				(head, groupText, tail) => PropertySelector.Chain(_text, TailParts(tail), head, groupText)));
		}

		private PropertySelector Parse(NodeFactory create)
		{
			_pos = 0;
			_create = create;
			_groups.Clear();
			_isCondition = _tokens.Any(token => token.Type >= ArithmeticOperationTokenType.Equal);

			var expression = ParseOr();
			if (_pos < _tokens.Count)
			{
				var unexpected = _tokens[_pos];
				throw new SelectorParseException($"Unexpected '{unexpected.Value}': an operator is missing before it.", _text, unexpected.Position, unexpected.Value);
			}

			return expression;
		}

		private PropertySelector ParseOr()
		{
			var left = ParseAnd();

			while (Match(ArithmeticOperationTokenType.Or))
			{
				var op = Previous();
				left = CreateCondition(op, left, ParseAnd(), ConditionOperator.Or);
			}

			return left;
		}

		private PropertySelector ParseAnd()
		{
			var left = ParseEquality();

			while (Match(ArithmeticOperationTokenType.And))
			{
				var op = Previous();
				left = CreateCondition(op, left, ParseEquality(), ConditionOperator.And);
			}

			return left;
		}

		private PropertySelector ParseEquality()
		{
			var left = ParseRelational();

			while (Match(ArithmeticOperationTokenType.Equal) || Match(ArithmeticOperationTokenType.NotEqual))
			{
				var op = Previous();
				if (IsBareComparison(left))
					throw ChainedComparison(op);

				var right = ParseRelational();
				if (IsBareComparison(right))
					throw ChainedComparison(op);

				left = CreateCondition(op, left, right, op.Type == ArithmeticOperationTokenType.Equal ? ConditionOperator.Equal : ConditionOperator.NotEqual);
			}

			return left;
		}

		private PropertySelector ParseRelational()
		{
			var left = ParseAdditive();

			while (RelationalOperator() is { } @operator)
			{
				var op = Previous();
				if (IsBareComparison(left))
					throw ChainedComparison(op);

				left = CreateCondition(op, left, ParseAdditive(), @operator);
			}

			return left;
		}

		private ConditionOperator? RelationalOperator()
		{
			if (Match(ArithmeticOperationTokenType.Less)) return ConditionOperator.Less;
			if (Match(ArithmeticOperationTokenType.Greater)) return ConditionOperator.Greater;
			if (Match(ArithmeticOperationTokenType.LessOrEqual)) return ConditionOperator.LessOrEqual;
			if (Match(ArithmeticOperationTokenType.GreaterOrEqual)) return ConditionOperator.GreaterOrEqual;
			return null;
		}

		private bool IsBareComparison(PropertySelector node)
			=> node is IConditionSelector condition && ConditionUtils.IsComparison(condition.Operator)
				&& node.ChildSelector is null && !_groups.Contains(node);

		private SelectorParseException ChainedComparison(ArithmeticOperationToken op)
			=> new(ConditionUtils.ChainedComparisonDetail, _text, op.Position, op.Value);

		private PropertySelector ParseAdditive()
		{
			var left = ParseTerm();

			while (Match(ArithmeticOperationTokenType.Plus) || Match(ArithmeticOperationTokenType.Minus))
			{
				var op = Previous();
				var right = ParseTerm();

				left = CreateOperation(op, left, right, op.Type == ArithmeticOperationTokenType.Plus
					? ArithmeticOperator.Addition
					: ArithmeticOperator.Subtraction);
			}

			return left;
		}

		private PropertySelector ParseTerm()
		{
			var left = ParseFactor();

			while (Match(ArithmeticOperationTokenType.Multiply) || Match(ArithmeticOperationTokenType.Divide))
			{
				var op = Previous();
				var right = ParseFactor();

				left = CreateOperation(op, left, right, op.Type == ArithmeticOperationTokenType.Multiply
					? ArithmeticOperator.Multiplication
					: ArithmeticOperator.Division);
			}

			return left;
		}

		private PropertySelector ParseFactor()
		{
			if (Match(ArithmeticOperationTokenType.Minus))
			{
				var op = Previous();
				var operand = ParseNestedFactor();
				if (operand is ILiteralSelector literal && operand.ChildSelector is null && Negated(literal.Value) is { } negated)
				{
					var folded = _isCondition ? _create.Parameter(negated) : ParseOperand(SelectorLiteral.Format(negated));
					if (TokenOf(operand) is { } token)
						_operands[folded] = token;
					return folded;
				}
				return CreateOperation(op, operand, null, ArithmeticOperator.Negation);
			}

			if (Match(ArithmeticOperationTokenType.Not))
			{
				var op = Previous();
				var operand = ParseNestedFactor();
				return CreateCondition(op, operand, null, ConditionOperator.Not);
			}

			if (Match(ArithmeticOperationTokenType.Selector))
			{
				var operand = Previous();
				if (_isCondition && operand.Value == ConditionUtils.NullKeyword)
					return _create.Null();

				var mark = SelectorLimits.PathMark();
				Exception error;
				try
				{
					var selector = ParseOperand(operand.Value);
					SelectorLimits.ShiftPaths(mark, _text, operand.Position);
					var result = _isCondition && selector is ILiteralSelector literal && selector.ChildSelector is null
						? _create.Parameter(literal.Value)
						: selector;
					_operands[result] = operand;
					return result;
				}
				catch (Exception e) when (SelectorParseException.IsSelectorError(e))
				{
					error = e;
				}
				throw SelectorParseException.From(error, _text, operand.Position, operand.Value);
			}

			if (Match(ArithmeticOperationTokenType.LParen))
			{
				var open = Previous();
				var expr = open.Synthetic ? ParseOr() : ParseNestedExpression();
				if (!Match(ArithmeticOperationTokenType.RParen))
					throw new SelectorParseException("Unbalanced parentheses: 1 unclosed '('.", _text, open.Position, "(");

				var close = Previous();
				if (Match(ArithmeticOperationTokenType.Pipe))
				{
					var pipe = Previous();
					if (expr is INullLiteralSelector)
						throw new SelectorParseException(ConditionUtils.NullOutsideEqualityDetail, _text, pipe.Position, pipe.Value);
					if (!Match(ArithmeticOperationTokenType.Selector))
						throw new SelectorParseException($"Empty part: '{SelectorDefaults.PropertyDelimiter}' must sit between two parts.", _text, pipe.Position, pipe.Value);
					if (expr is ILiteralSelector && expr.ChildSelector is null)
						expr = ParseOperand(expr.ToString());

					expr = _create.Chain(expr, _text[open.Position..(close.Position + 1)], Previous());
				}

				_groups.Add(expr);
				return expr;
			}

			if (_pos < _tokens.Count)
			{
				var unexpected = _tokens[_pos];
				throw new SelectorParseException($"Unexpected '{unexpected.Value}': an operand is expected here.", _text, unexpected.Position, unexpected.Value);
			}

			throw new SelectorParseException("The expression ends where an operand is expected.", _text, _text.Length, null);
		}

		private PropertySelector CreateOperation(ArithmeticOperationToken op, PropertySelector left, PropertySelector? right, ArithmeticOperator @operator)
		{
			if ((ConditionUtils.CheckArithmeticOperand(left) ?? (right is null ? null : ConditionUtils.CheckArithmeticOperand(right))) is { } nullDetail)
				throw new SelectorParseException(nullDetail, _text, op.Position, op.Value);

			if (ArithmeticUtils.FindNonNumericOperand(left, LeafType(left), right, right is null ? null : LeafType(right)) is { } bad)
				throw new SelectorParseException(ArithmeticUtils.NonNumericDetail(@operator, bad.Operand, bad.Type, left, LeafType(left), right, right is null ? null : LeafType(right)), _text, op.Position, op.Value);

			CheckPolicy(op, left);

			if (right is not null)
			{
				var adapted = ArithmeticUtils.AdaptLiterals([left, right], [LeafType(left), LeafType(right)], [0, 1], [], (literal, target) => throw new SelectorParseException(
					ArithmeticUtils.DoesntFitDetail(TokenOf(literal)?.Value ?? literal.ToString(), target), _text, TokenOf(literal)?.Position ?? op.Position, TokenOf(literal)?.Value ?? literal.ToString()));
				(left, right) = (adapted[0], adapted[1]);
				if (LeafType(left) is { } leftType && LeafType(right) is { } rightType && ArithmeticUtils.IsNumericType(leftType) && ArithmeticUtils.IsNumericType(rightType)
					&& ArithmeticUtils.Promote(NullPropagation.Unwrap(leftType), NullPropagation.Unwrap(rightType)) is null)
				{
					throw new SelectorParseException(
						ArithmeticUtils.RefusedDetail($"'{ArithmeticOperationFormatter.Symbol(@operator)}'", left.ToString(), leftType, right.ToString(), rightType),
						_text, op.Position, op.Value);
				}
			}
			else if (LeafType(left) is { } operandType && ArithmeticUtils.IsNumericType(operandType) && ArithmeticUtils.NegationType(operandType) is null)
			{
				throw new SelectorParseException($"'-' can't negate a ulong: '{left}' is {Metadata.TypeDisplay.Name(operandType)}. Cast it: '{left}|{SelectorDefaults.ToLong}()'.",
					_text, op.Position, op.Value);
			}

			try
			{
				return _create.Arithmetic(left, right, @operator);
			}
			catch (Exception e) when (SelectorParseException.IsSelectorError(e))
			{
				throw SelectorParseException.From(e, _text, op.Position, op.Value);
			}
		}

		private PropertySelector CreateCondition(ArithmeticOperationToken op, PropertySelector left, PropertySelector? right, ConditionOperator @operator)
		{
			if (ConditionUtils.Check(@operator, left, left.Type, right, right?.Type) is { } detail)
				throw new SelectorParseException(detail, _text, op.Position, op.Value);

			CheckPolicy(op, left);

			if (right is not null && ConditionUtils.IsComparison(@operator) && (AdaptsTo(left, right) || AdaptsTo(right, left)))
			{
				var adapted = ArithmeticUtils.AdaptLiterals([left, right], [left.Type, right.Type], [0, 1], [], (literal, target) => throw new SelectorParseException(
					ArithmeticUtils.DoesntFitDetail(TokenOf(literal)?.Value ?? literal.ToString(), target), _text, TokenOf(literal)?.Position ?? op.Position, TokenOf(literal)?.Value ?? literal.ToString()));
				(left, right) = (adapted[0], adapted[1]);
			}

			try
			{
				return _create.Condition(left, right, @operator);
			}
			catch (Exception e) when (SelectorParseException.IsSelectorError(e))
			{
				throw SelectorParseException.From(e, _text, op.Position, op.Value);
			}
		}

		private static bool AdaptsTo(PropertySelector literal, PropertySelector other)
			=> ArithmeticUtils.NumericLiteral(literal) is { } value && other.Type is { } type
				&& value.Value.GetType() != (Nullable.GetUnderlyingType(type) ?? type);

		private static object? Negated(object value) => value switch
		{
			int number when number != int.MinValue => -number,
			long number when number != long.MinValue => -number,
			double number => -number,
			float number => -number,
			decimal number => -number,
			_ => null,
		};

		private ArithmeticOperationToken? TokenOf(PropertySelector operand) => _operands.TryGetValue(operand, out var token) ? token : null;


		private void CheckPolicy(ArithmeticOperationToken op, PropertySelector left)
		{
			if (SelectorPolicy.IsActive && SelectorPolicy.CheckOperator(op.Value, left.Type) is { } detail)
				throw new SelectorParseException(detail, _text, op.Position, op.Value);
		}

		private static Type? LeafType(PropertySelector operand)
			=> operand is IArithmeticOperationSelector && operand.ChildSelector is null ? null : operand.Type;

		private PropertySelector ParseNestedFactor()
		{
			SelectorLimits.Enter(SelectorLimits.MaxDepth);
			try
			{
				return ParseFactor();
			}
			finally
			{
				SelectorLimits.Exit();
			}
		}

		private PropertySelector ParseNestedExpression()
		{
			SelectorLimits.Enter(SelectorLimits.MaxDepth);
			try
			{
				return ParseOr();
			}
			finally
			{
				SelectorLimits.Exit();
			}
		}

		private PropertySelector ParseOperand(string text)
		{
			SelectorLimits.Exit();
			try
			{
				return _create.Operand(text);
			}
			finally
			{
				SelectorLimits.Resume();
			}
		}

		private static IEnumerable<SelectorPartText> TailParts(ArithmeticOperationToken tail)
			=> tail.Value.AnalyzePropertySelector().Parts.Select(part => part with { Offset = part.Offset + tail.Position });

		private bool Match(ArithmeticOperationTokenType type)
		{
			if (Check(type))
			{
				_pos++;
				return true;
			}
			return false;
		}

		private bool Check(ArithmeticOperationTokenType type)
		{
			if (_pos >= _tokens.Count) return false;
			return _tokens[_pos].Type == type;
		}

		private ArithmeticOperationToken Previous() => _tokens[_pos - 1];
	}
}
