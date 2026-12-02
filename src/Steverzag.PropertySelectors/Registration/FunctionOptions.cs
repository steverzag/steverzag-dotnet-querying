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
		/// Whether the function deals with a null piped value itself, like <c>Coalesce()</c>. <see langword="false"/> by
		/// default: a null piped value gives null without calling the function, and the result type is made nullable.
		/// </summary>
		public bool HandlesNull { get; init; }

		/// <summary>
		/// Whether this function takes over a built-in function's name. <see langword="false"/> by default, and then
		/// registering a built-in's name throws, also when a later version adds a built-in with a name you already use.
		/// Once taken over, the built-in can't be reached by that name in this process. It doesn't take over another
		/// registered function's name.
		/// </summary>
		public bool Replace { get; init; }
	}
}
