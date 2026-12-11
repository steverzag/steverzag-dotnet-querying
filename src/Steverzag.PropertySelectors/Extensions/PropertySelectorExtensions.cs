using System.Diagnostics.CodeAnalysis;
﻿namespace Steverzag.PropertySelectors
{
	/// <summary>Extension methods for <see cref="PropertySelector"/>.</summary>
	[RequiresUnreferencedCode(TrimmingMessages.Unreferenced), RequiresDynamicCode(TrimmingMessages.Dynamic)]
	public static class PropertySelectorExtensions
	{
		/// <summary>
		/// Converts a non-generic selector to the generic form by parsing its text again against <typeparamref name="T"/>,
		/// which resolves its property types.
		/// </summary>
		/// <typeparam name="T">The type the selector starts from.</typeparam>
		/// <param name="selector">The selector to convert.</param>
		/// <returns>The selector in the generic form.</returns>
		/// <exception cref="SelectorParseException">The selector isn't valid for <typeparamref name="T"/>, for example because a property doesn't exist on it.</exception>
		public static PropertySelector<T> ToGeneric<T>(this PropertySelector selector)
		{
			return (PropertySelector<T>)selector.ToString();
		}

		/// <summary>
		/// Converts a non-generic selector to the generic form, resolving each <c>:name</c> it uses from
		/// <paramref name="names"/>.
		/// </summary>
		/// <typeparam name="T">The type the selector starts from.</typeparam>
		/// <param name="selector">The selector to convert.</param>
		/// <param name="names">The names the selector may use.</param>
		/// <returns>The selector in the generic form.</returns>
		/// <exception cref="SelectorParseException">The selector isn't valid for <typeparamref name="T"/>, or it uses a name <paramref name="names"/> doesn't have.</exception>
		public static PropertySelector<T> ToGeneric<T>(this PropertySelector selector, SelectorNames names)
		{
			ArgumentNullException.ThrowIfNull(selector);
			return names.Parse<T>(selector.ToString());
		}
	}
}
