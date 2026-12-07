namespace Steverzag.PropertySelectors.Tests.MetaData;

/// <summary>
/// Tests that read every registered function, such as completing and then parsing each one, run on their own: other
/// test classes register functions in the process-wide registry, and a set can take one out of it between the two reads.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class WholeRegistryCollection
{
    public const string Name = "Whole function registry";
}
