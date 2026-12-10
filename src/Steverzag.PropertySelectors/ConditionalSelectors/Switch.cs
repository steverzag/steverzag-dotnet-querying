using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors.ConditionalSelectors;

internal static class Switch
{
	private static readonly ArgumentConstraint SingleValue = ArgumentConstraint.Family("a single value", type => !NullPropagation.IsCollection(type));

	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([SingleValue, ArgumentConstraint.Any, ArgumentConstraint.Any], (_, a) => Implementations.SwitchResultType(a), Implementations.BindSwitch)
		{ Rest = ArgumentConstraint.Any, AdaptLiterals = ArithmeticSelectors.ArithmeticUtils.LiteralsTakeTheValuesType(SelectorDefaults.Switch, Implementations.SwitchValueIndexes) },
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.Switch, Table,
		new() { Piped = PipedForm.FirstArgument, Category = FunctionCategory.Conditional, HandlesNull = true });
}
