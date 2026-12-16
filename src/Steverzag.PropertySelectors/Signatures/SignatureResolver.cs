using System.Linq.Expressions;

namespace Steverzag.PropertySelectors
{
	internal sealed record FunctionCall(FunctionSignature? Signature, Type? DeclaredType, Func<Expression?, Expression> PropertyAccess)
	{
		internal static FunctionCall Resolve(string token, IReadOnlyList<FunctionSignature> signatures,
			IReadOnlyList<PropertySelector> arguments, Type? targetType, ArgumentScope scope)
		{
			var argumentTypes = arguments.Select(a => a.Type).ToList();
			var signature = SignatureResolver.Resolve(token, signatures, arguments, targetType, argumentTypes);

			if (signature?.AdaptLiterals is { } adapt)
			{
				arguments = adapt(arguments, targetType, argumentTypes);
				argumentTypes = arguments.Select(a => a.Type).ToList();
			}

			if (signature is not null && SignatureResolver.IsFullyKnown(signature, arguments, targetType, argumentTypes))
				return new(signature, signature.ResultType(targetType, argumentTypes), signature.Bind(arguments));

			var parsedBinding = signature?.Bind(arguments);

			return new(signature, signature?.ResultType(targetType, argumentTypes), target =>
			{
				var built = arguments;
				var builtTypes = built.Select(a => BuiltType(target, a, scope)).ToList();
				FunctionSignature resolved;
				try
				{
					resolved = SignatureResolver.Resolve(token, signatures, built, target?.Type, builtTypes)
						?? throw new InvalidOperationException($"{token} could not be resolved from the built argument types.");
					if (resolved.AdaptLiterals is { } late)
					{
						var lateArguments = late(built, target?.Type, builtTypes);
						if (!lateArguments.Select((a, i) => ReferenceEquals(a, arguments[i])).All(same => same))
							built = lateArguments;
						builtTypes = built.Select(a => BuiltType(target, a, scope)).ToList();
					}
					resolved.ResultType(target?.Type, builtTypes);
				}
				catch (Exception e) when (e is InvalidOperationException or ArgumentException && e is not SelectorParseException)
				{
					throw SignatureResolver.BuildError(token, arguments, e);
				}
				var binding = parsedBinding is not null && ReferenceEquals(resolved, signature) && ReferenceEquals(built, arguments) ? parsedBinding : resolved.Bind(built);
				return binding(target);
			});
		}

		private static Type? BuiltType(Expression? target, PropertySelector argument, ArgumentScope scope)
		{
			if (scope == ArgumentScope.TargetElement)
			{
				return target is not null && SelectorExpressions.TryGetEnumerableElementType(target.Type, out var element) && element is not null
					? SelectorExpressions.CreateMemberAccess(Expression.Parameter(element, "x"), argument).Type
					: null;
			}

			return SelectorExpressions.ResolveArgument(target, argument).Type;
		}
	}

	internal static class SignatureResolver
	{
		internal static FunctionSignature? Resolve(string token, IReadOnlyList<FunctionSignature> signatures,
			IReadOnlyList<PropertySelector> arguments, Type? targetType, IReadOnlyList<Type?> argumentTypes)
		{
			var byCount = signatures.Where(s => s.Accepts(arguments.Count)).ToList();
			if (byCount.Count == 0)
				throw new ArgumentException(FunctionSelectorFormatter.ArgumentCountMessage(token, arguments, signatures));

			var candidates = new List<(FunctionSignature Signature, ConstraintMatch[] Matches)>();
			foreach (var signature in byCount)
			{
				var matches = Match(signature, arguments, targetType, argumentTypes);
				if (!matches.Contains(ConstraintMatch.None))
					candidates.Add((signature, matches));
			}

			if (candidates.Count == 0)
				throw new InvalidOperationException(MismatchMessage(token, byCount, arguments, targetType, argumentTypes));

			if (candidates.Count == 1)
				return candidates[0].Signature;

			if (DependsOnAnUnknownType(candidates, arguments.Count))
				return null;

			var best = candidates.Where(c => candidates.All(other => ReferenceEquals(c.Signature, other.Signature) || IsBetter(c, other))).ToList();
			if (best.Count == 1)
				return best[0].Signature;

			throw new InvalidOperationException(
				$"{Written(token, arguments)} is ambiguous between {string.Join(" and ", candidates.Select(c => c.Signature))}.");
		}

		internal static bool IsFullyKnown(FunctionSignature signature, IReadOnlyList<PropertySelector> arguments, Type? targetType, IReadOnlyList<Type?> argumentTypes)
			=> !Match(signature, arguments, targetType, argumentTypes).Contains(ConstraintMatch.Unknown);

		internal static SelectorParseException BuildError(string token, IReadOnlyList<PropertySelector> arguments, Exception error)
		{
			var function = FunctionSelectorFormatter.Format(token, arguments);
			var position = arguments.Count > 0 && arguments[0] is PipedValueSelector piped ? piped.PipedText.Length + 1 : 0;

			return new SelectorParseException(error.Message, Written(token, arguments), position, function, error);
		}

		private static ConstraintMatch[] Match(FunctionSignature signature, IReadOnlyList<PropertySelector> arguments, Type? targetType, IReadOnlyList<Type?> argumentTypes)
		{
			var matches = new ConstraintMatch[arguments.Count + 1];
			matches[0] = signature.Target.Match(null, targetType);
			for (var i = 0; i < arguments.Count; i++)
				matches[i + 1] = signature.ConstraintAt(i).Match(arguments[i], argumentTypes[i]);
			return matches;
		}

		private static bool DependsOnAnUnknownType(List<(FunctionSignature Signature, ConstraintMatch[] Matches)> candidates, int argumentCount)
		{
			for (var position = 0; position <= argumentCount; position++)
			{
				if (!candidates.Any(c => c.Matches[position] == ConstraintMatch.Unknown))
					continue;

				var constraints = candidates.Select(c => position == 0 ? c.Signature.Target : c.Signature.ConstraintAt(position - 1)).Distinct().Count();
				if (constraints > 1)
					return true;
			}

			return false;
		}

		private static bool IsBetter((FunctionSignature Signature, ConstraintMatch[] Matches) candidate, (FunctionSignature Signature, ConstraintMatch[] Matches) other)
		{
			var strictlyBetter = false;
			for (var i = 0; i < candidate.Matches.Length; i++)
			{
				var order = candidate.Matches[i].CompareTo(other.Matches[i]);
				if (order == 0 && i > 0 && candidate.Matches[i] == ConstraintMatch.Implicit
					&& candidate.Signature.ParameterTypes is { } types && other.Signature.ParameterTypes is { } otherTypes)
					order = CompareConversions(types[i - 1], otherTypes[i - 1]);
				if (order > 0)
					return false;
				if (order < 0)
					strictlyBetter = true;
			}
			return strictlyBetter;
		}

		private static int CompareConversions(Type left, Type right)
		{
			if (left == right)
				return 0;
			if (ArgumentConstraint.ConvertsImplicitly(left, right))
				return -1;
			if (ArgumentConstraint.ConvertsImplicitly(right, left))
				return 1;
			return (left == typeof(decimal)).CompareTo(right == typeof(decimal));
		}

		private static string MismatchMessage(string token, List<FunctionSignature> byCount, IReadOnlyList<PropertySelector> arguments,
			Type? targetType, IReadOnlyList<Type?> argumentTypes)
		{
			var written = Written(token, arguments);

			if (byCount.Count > 1)
			{
				var types = arguments.Select((_, i) => argumentTypes[i] is { } t ? TypeNames.Describe(t) : "?");
				return $"{token} has no overload for ({string.Join(", ", types)}): '{written}'. It takes {string.Join(" or ", byCount)}.";
			}

			var signature = byCount[0];
			if (signature.Target.Match(null, targetType) == ConstraintMatch.None)
				return $"{token} must be applied to {signature.Target.Description}, not {TypeNames.WithArticle(targetType!)}: '{written}'." +
					ScalarAlternative(token, arguments, targetType!);

			var offset = arguments.Count > 0 && arguments[0] is PipedValueSelector ? 1 : 0;
			for (var i = 0; i < arguments.Count; i++)
			{
				var constraint = signature.ConstraintAt(i);
				if (constraint.Match(arguments[i], argumentTypes[i]) != ConstraintMatch.None)
					continue;

				var subject = arguments[i] is PipedValueSelector piped
					? $"the piped value '{piped.PipedText}'"
					: $"argument {i + 1 - offset} ('{arguments[i]}')";
				var actual = constraint.IsLiteral || argumentTypes[i] is null ? "" : $", not {TypeNames.WithArticle(argumentTypes[i]!)}";
				return $"{token}: {subject} must be {constraint.Description}{actual}: '{written}'.";
			}

			return $"{token} can't be called with these arguments: '{written}'.";
		}

		private static string ScalarAlternative(string token, IReadOnlyList<PropertySelector> arguments, Type targetType)
		{
			if (token == SelectorDefaults.ToDateOnly && (Nullable.GetUnderlyingType(targetType) ?? targetType) == typeof(DateTimeOffset))
				return $" For the date at the value's own offset, write '.Date{SelectorDefaults.PropertyDelimiter}{token}()'.";

			var (alternative, what) = token switch
			{
				SelectorDefaults.MaxAggregateFunction => (SelectorDefaults.MathMax, "larger"),
				SelectorDefaults.MinAggregateFunction => (SelectorDefaults.MathMin, "smaller"),
				_ => (null, null),
			};

			if (alternative is null || SelectorExpressions.TryGetEnumerableElementType(targetType, out _))
				return string.Empty;

			var acceptsTarget = Metadata.FunctionCatalog.Find(alternative)?.Signatures
				.Any(s => s.Parameters.Count > 0 && s.Parameters[0].Match(null, targetType) != ConstraintMatch.None) ?? false;
			if (!acceptsTarget)
				return string.Empty;

			var call = arguments.Count == 0 ? $"{alternative}(…)" : FunctionSelectorFormatter.Format(alternative, arguments);
			return $" For the {what} of two values, write '{call}'.";
		}

		internal static string Written(string token, IReadOnlyList<PropertySelector> arguments)
		{
			var text = FunctionSelectorFormatter.Format(token, arguments);
			return arguments.Count > 0 && arguments[0] is PipedValueSelector piped
				? $"{piped.PipedText}{SelectorDefaults.PropertyDelimiter}{text}"
				: text;
		}
	}
}
