namespace Steverzag.PropertySelectors.Registration
{
	/// <summary>
	/// How a function registered from a table of overloads behaves, the same settings
	/// <see cref="SelectorTokenAttribute"/> gives a function written as selector types.
	/// </summary>
	public sealed record FunctionOptions
	{
		/// <summary>What a value piped into the function means for it. <see cref="PipedForm.Target"/> by default.</summary>
		public PipedForm Piped { get; init; }

		/// <summary>
		/// An extra sentence for the error when <see cref="Piped"/> is <see cref="PipedForm.Rejected"/> and a value is
		/// piped into the function anyway.
		/// </summary>
		public string? PipedHint { get; init; }

		/// <summary>
		/// What the arguments are typed against in the generic form. It must match where the function resolves them.
		/// <see cref="ArgumentScope.Root"/> by default.
		/// </summary>
		public ArgumentScope Arguments { get; init; }

		/// <summary>The group the function belongs to, for UIs. <see cref="FunctionCategory.Other"/> by default.</summary>
		public FunctionCategory Category { get; init; }

		/// <summary>
		/// Whether the function deals with a null piped value itself, like <c>$FN_COALESCE</c>. <see langword="false"/> by
		/// default: a null piped value gives null without calling the function, and the result type is made nullable.
		/// </summary>
		public bool HandlesNull { get; init; }
	}
}
