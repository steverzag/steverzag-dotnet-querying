namespace Steverzag.PropertySelectors
{
	internal static class TrimmingMessages
	{
		internal const string Unreferenced = "PropertySelectors reads the members of the types it parses selectors against by reflection; trimming can remove them. Trimmed and native AOT apps aren't supported (decision 128).";
		internal const string Dynamic = "PropertySelectors builds generic methods and types for types chosen at run time, which native AOT can't compile ahead of time (decision 128).";
	}
}
