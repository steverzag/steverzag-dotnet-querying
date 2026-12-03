using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors.StringSelectors;

internal static class StringJoin
{
	internal const string PipedHint = "Its first argument is the separator. To join the piped value, pass it as one of the values after the separator.";

	internal static readonly IReadOnlyList<FunctionSignature> Table =
	[
		new([ArgumentConstraint.String, ArgumentConstraint.String], ResultTypes.Fixed(typeof(string)),
			p => target => target.CreateStringJoinFunction(p[0], [.. p.Skip(1)]))
		{ Rest = ArgumentConstraint.String },
	];

	internal static readonly BuiltInFunction Function = new(SelectorDefaults.StringJoin, Table,
		new() { Piped = PipedForm.Rejected, PipedHint = StringJoin.PipedHint, Category = FunctionCategory.String });
}
