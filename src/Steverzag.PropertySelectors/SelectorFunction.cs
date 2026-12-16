using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Steverzag.PropertySelectors.ArithmeticSelectors;
using Steverzag.PropertySelectors.Metadata;
using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors
{
	/// <summary>
	/// A function of your own, written as one lambda per overload. A policy carries it
	/// (<see cref="SelectorPolicy.WithFunctions"/>), and selectors parsed under that policy call it like a built-in, piped
	/// (<c>Price|RoundAway(1)</c>) or not (<c>RoundAway(Price, 1)</c>).
	/// </summary>
	/// <remarks>
	/// <para>The overload is the one whose parameter types are the arguments' types, or else the one C#'s implicit numeric
	/// conversions reach; between <see cref="double"/> and <see cref="decimal"/>, <see cref="double"/>. A number written in
	/// the selector (<c>12.5</c>) also fits a <see cref="decimal"/>; a <see cref="double"/> property doesn't.</para>
	/// <para>Write plain parameter types: a <see langword="null"/> argument gives <see langword="null"/> without running the
	/// lambda. A nullable value type (<c>decimal?</c>) receives the <see langword="null"/> instead.</para>
	/// <para>Under a built-in's name, it shadows the built-in for the first arguments it accepts. Declare a function once, in
	/// a static field. For a function over collections, over any type, or with any number of arguments, write a table of
	/// signatures (<see cref="SelectorRegistry.Register(string, IReadOnlyList{FunctionSignature}, FunctionOptions?)"/>).</para>
	/// </remarks>
	/// <example>
	/// <code>
	/// public static readonly SelectorFunction RoundAway = SelectorFunction
	///     .Define("RoundAway", (decimal value, int digits) => Math.Round(value, digits, MidpointRounding.AwayFromZero))
	///     .Overload((double value, int digits) => Math.Round(value, digits, MidpointRounding.AwayFromZero));
	///
	/// var policy = SelectorPolicy.All.WithFunctions(RoundAway);
	/// policy.Parse&lt;Product&gt;("Price|RoundAway(1)");
	/// </code>
	/// </example>
	public sealed class SelectorFunction
	{
		private readonly ImmutableArray<LambdaExpression> _overloads;

		private SelectorFunction(string name, ImmutableArray<LambdaExpression> overloads)
		{
			Name = name;
			_overloads = overloads;
			Registration = new(null, null, new FunctionTable(name, [.. overloads.Select(TypedSignatures.Create)], new FunctionOptions
			{
				Piped = PipedForm.FirstArgument,
				HandlesNull = overloads.Any(TypedSignatures.TakesNullFirst),
			}) { IsTyped = true });
		}

		/// <summary>The function's name, as a selector writes it.</summary>
		public string Name { get; }

		internal SelectorRegistration Registration { get; }

		/// <summary>Defines a function from its first overload.</summary>
		/// <param name="name">The name, an identifier such as <c>RoundAway</c>.</param>
		/// <param name="body">A lambda with typed parameters, such as <c>(decimal value, int digits) => …</c>.</param>
		/// <returns>The function.</returns>
		/// <exception cref="ArgumentException">
		/// The name isn't an identifier, or the lambda returns nothing or takes a collection or an <see cref="object"/>.
		/// </exception>
		public static SelectorFunction Define(string name, LambdaExpression body)
		{
			SelectorRegistry.ValidateToken(name);
			TypedSignatures.Validate(name, body);
			return new(name, [body]);
		}

		/// <summary>Returns the function with one more overload.</summary>
		/// <param name="body">A lambda with typed parameters.</param>
		/// <returns>A new function; this one is unchanged.</returns>
		/// <exception cref="ArgumentException">
		/// The lambda isn't valid (see <see cref="Define"/>), the function already has an overload with these parameter types,
		/// or only one of them takes a nullable value first.
		/// </exception>
		public SelectorFunction Overload(LambdaExpression body)
		{
			TypedSignatures.Validate(Name, body);

			if (_overloads.Any(other => TypedSignatures.SameParameters(other, body)))
				throw new ArgumentException($"{Name} already has an overload for {TypedSignatures.ParametersOf(body)}.", nameof(body));

			if (body.Parameters.Count > 0
				&& _overloads.FirstOrDefault(other => other.Parameters.Count > 0 && TypedSignatures.TakesNullFirst(other) != TypedSignatures.TakesNullFirst(body)) is { } mixed)
			{
				throw new ArgumentException(
					$"{Name}: the first parameter must be nullable in every overload or in none: {TypedSignatures.ParametersOf(mixed)} and {TypedSignatures.ParametersOf(body)}.",
					nameof(body));
			}

			return new(Name, _overloads.Add(body));
		}

		internal FunctionOverride Override(LambdaExpression body)
		{
			ArgumentNullException.ThrowIfNull(body);

			var types = body.Parameters.Select(p => p.Type).ToList();
			if (types.Count == 0)
				throw new ArgumentException($"{Name}() can't be overridden: it reads no row, so it's computed in .NET on every database.", nameof(body));
			if (_overloads.FirstOrDefault(o => o.Parameters.Select(p => p.Type).SequenceEqual(types)) is not { } overload)
				throw new ArgumentException($"{Name} has no overload for {TypedSignatures.ParametersOf(body)}. It has {this}.", nameof(body));
			if (body.ReturnType != overload.ReturnType)
			{
				throw new ArgumentException(
					$"The override of {Name}{TypedSignatures.ParametersOf(body)} returns {TypeDisplay.Name(body.ReturnType)}; it must return {TypeDisplay.Name(overload.ReturnType)}, as the function does.",
					nameof(body));
			}

			return new(overload, body);
		}

		/// <summary>Returns the name and the overloads' parameter types, such as <c>RoundAway(decimal, int)</c>.</summary>
		public override string ToString() => string.Join(", ", _overloads.Select(o => Name + TypedSignatures.ParametersOf(o)));
	}

	internal sealed record FunctionOverride(LambdaExpression Overload, LambdaExpression Body);

	internal static class TypedSignatures
	{
		[ThreadStatic]
		private static IReadOnlyList<FunctionOverride>? _overrides;

		internal static Func<Expression?, Expression> Under(IReadOnlyList<FunctionOverride>? overrides, Func<Expression?, Expression> build) => target =>
		{
			var previous = _overrides;
			_overrides = overrides;
			try
			{
				return build(target);
			}
			finally
			{
				_overrides = previous;
			}
		};

		internal static void Validate(string name, LambdaExpression body)
		{
			ArgumentNullException.ThrowIfNull(body);

			if (body.ReturnType == typeof(void))
				throw new ArgumentException($"{name}: the lambda must return a value.", nameof(body));

			foreach (var parameter in body.Parameters)
			{
				if (parameter.IsByRef || parameter.Type == typeof(object) || NullPropagation.IsCollection(parameter.Type))
				{
					throw new ArgumentException(
						$"{name}: the parameter '{parameter.Name}' can't be {TypeNames.WithArticle(parameter.Type)}. For a function over collections or over any type, register a table of signatures.",
						nameof(body));
				}
			}
		}

		internal static bool TakesNullFirst(LambdaExpression body) => body.Parameters.Count > 0 && NullPropagation.IsNullableValue(body.Parameters[0].Type);

		internal static bool SameParameters(LambdaExpression left, LambdaExpression right)
			=> left.Parameters.Select(p => NullPropagation.Unwrap(p.Type)).SequenceEqual(right.Parameters.Select(p => NullPropagation.Unwrap(p.Type)));

		internal static string ParametersOf(LambdaExpression body) => $"({string.Join(", ", body.Parameters.Select(p => TypeDisplay.Name(p.Type)))})";

		internal static FunctionSignature Create(LambdaExpression body)
		{
			Type[] types = [.. body.Parameters.Select(p => p.Type)];

			return new FunctionSignature(
				[.. types.Select(type => ArgumentConstraint.Parameter(NullPropagation.Unwrap(type)))],
				(_, arguments) => NullPropagation.LiftIfAnyNullable(body.ReturnType, arguments.Where((_, i) => !NullPropagation.IsNullableValue(types[i]))),
				arguments => target => Build(body, arguments, target))
			{
				ParameterTypes = [.. types.Select(NullPropagation.Unwrap)],
				AdaptLiterals = (arguments, _, _) => [.. arguments.Select((argument, i) => Adapt(argument, NullPropagation.Unwrap(types[i])))],
			};
		}

		private static PropertySelector Adapt(PropertySelector argument, Type type)
			=> ArithmeticUtils.NumericLiteral(argument) is { } literal && literal.Value.GetType() != type && ArithmeticUtils.Fit(literal.Value, type) is { } value
				? literal.WithValue(value)
				: argument;

		internal static bool MayBeNull(PropertySelector argument)
		{
			if (argument is PipedValueSelector)
				return false;
			while (argument.ChildSelector is { } child)
				argument = child;
			return argument.MayBeNull;
		}

		private static Expression Build(LambdaExpression body, IReadOnlyList<PropertySelector> arguments, Expression? target)
		{
			var replacement = _overrides?.LastOrDefault(o => ReferenceEquals(o.Overload, body))?.Body;
			var values = new Expression[arguments.Count];
			Expression? anyNull = null;
			for (var i = 0; i < values.Length; i++)
			{
				var type = body.Parameters[i].Type;
				var input = SelectorExpressions.ResolveArgument(target, arguments[i]);
				var guarded = input.Type.IsValueType
					? NullPropagation.IsNullableValue(input.Type) && !NullPropagation.IsNullableValue(type)
					: arguments[i].Type is null ? arguments[i] is not PipedValueSelector && NullPropagation.CanBeNull(input) : MayBeNull(arguments[i]);

				if (guarded)
				{
					var isNull = Expression.Equal(input, Expression.Constant(null, input.Type));
					anyNull = anyNull is null ? isNull : Expression.OrElse(anyNull, isNull);
				}

				var value = guarded && input.Type.IsValueType ? Expression.Property(input, nameof(Nullable<int>.Value)) : input;
				values[i] = value.Type == type ? value : Expression.Convert(value, type);
			}

			if (replacement is not null && values.Any(RowRead.In))
				body = replacement;

			var built = new ParameterReplacer(body.Parameters, values).Visit(body.Body);
			if (anyNull is null || NullPropagation.IsCollection(built.Type))
				return built;

			var lifted = SelectorExpressions.LiftToNullable(built.Type);
			return Expression.Condition(anyNull, Expression.Constant(null, lifted), built.Type == lifted ? built : Expression.Convert(built, lifted));
		}

		private sealed class RowRead : ExpressionVisitor
		{
			private bool _found;

			internal static bool In(Expression expression)
			{
				var visitor = new RowRead();
				visitor.Visit(expression);
				return visitor._found;
			}

			protected override Expression VisitParameter(ParameterExpression node)
			{
				_found = true;
				return node;
			}
		}

		private sealed class ParameterReplacer(IReadOnlyList<ParameterExpression> parameters, Expression[] values) : ExpressionVisitor
		{
			protected override Expression VisitParameter(ParameterExpression node)
			{
				for (var i = 0; i < values.Length; i++)
				{
					if (ReferenceEquals(parameters[i], node))
						return values[i];
				}
				return node;
			}
		}
	}

	internal sealed class SelectorFunctions
	{
		private readonly ImmutableDictionary<string, SelectorFunction> _functions;

		private SelectorFunctions(ImmutableDictionary<string, SelectorFunction> functions, ImmutableArray<FunctionOverride> overrides)
		{
			_functions = functions;
			Overrides = overrides;
		}

		internal ImmutableArray<FunctionOverride> Overrides { get; }

		internal static SelectorFunctions Empty { get; } = new(ImmutableDictionary.Create<string, SelectorFunction>(StringComparer.Ordinal), []);

		internal bool IsEmpty => _functions.IsEmpty && Overrides.IsEmpty;

		internal IEnumerable<SelectorFunction> All => _functions.Values;

		internal SelectorFunctions With(FunctionOverride replacement) => new(_functions, Overrides.Add(replacement));

		internal SelectorFunctions And(SelectorFunctions other)
		{
			var merged = With(other.All);
			var added = other.Overrides.Where(o => !Overrides.Contains(o)).ToList();
			return added.Count == 0 ? merged : new(merged._functions, Overrides.AddRange(added));
		}

		internal SelectorFunctions With(IEnumerable<SelectorFunction> functions)
		{
			var result = _functions;
			foreach (var function in functions)
			{
				if (result.TryGetValue(function.Name, out var same) && ReferenceEquals(same, function))
					continue;
				if (result.Keys.FirstOrDefault(name => string.Equals(name, function.Name, StringComparison.OrdinalIgnoreCase)) is { } taken)
				{
					throw new ArgumentException(taken == function.Name
						? $"The policy already has another function '{taken}'."
						: $"'{function.Name}' differs from the policy's function '{taken}' only by case.", nameof(functions));
				}
				result = result.Add(function.Name, function);
			}
			return ReferenceEquals(result, _functions) ? this : new(result, Overrides);
		}

		internal bool TryGet(string name, [NotNullWhen(true)] out SelectorRegistration? registration)
		{
			registration = _functions.GetValueOrDefault(name)?.Registration;
			return registration is not null;
		}

		internal SelectorRegistry.SnapshotCache? Snapshot;
	}
}
