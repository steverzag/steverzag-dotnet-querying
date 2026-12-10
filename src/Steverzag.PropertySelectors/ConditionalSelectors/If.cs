using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors.ConditionalSelectors;

internal static class If
{
	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([ArgumentConstraint.Bool, ArgumentConstraint.Any], (_, a) => Implementations.IfResultType(a), Implementations.BindIf)
		{ Rest = ArgumentConstraint.Any, AdaptLiterals = ArithmeticSelectors.ArithmeticUtils.LiteralsTakeTheValuesType(SelectorDefaults.If, Implementations.IfValueIndexes) },
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.If, Table,
		new() { Piped = PipedForm.FirstArgument, Category = FunctionCategory.Conditional, HandlesNull = true });
}
