namespace Steverzag.PropertySelectors.Tests.Docs;

public class FunctionReferenceTests
{
    [Fact]
    public void FunctionsPage_MatchesTheCatalog()
    {
        var path = Path.Combine(RepositoryRoot(), FunctionReference.RelativePath);
        var generated = FunctionReference.Generate();

        if (Environment.GetEnvironmentVariable("UPDATE_DOCS") is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, generated);
            return;
        }

        Assert.True(File.Exists(path), $"{FunctionReference.RelativePath} is missing. Run the generator: $env:UPDATE_DOCS=1; dotnet test --filter FunctionReferenceTests");
        var committed = File.ReadAllText(path).Replace("\r\n", "\n");
        Assert.True(committed == generated,
            $"{FunctionReference.RelativePath} is stale: the function catalog changed. Run the generator: $env:UPDATE_DOCS=1; dotnet test --filter FunctionReferenceTests. {FirstDifference(committed, generated)}");
    }

    private static string FirstDifference(string committed, string generated)
    {
        var a = committed.Split('\n');
        var b = generated.Split('\n');
        for (var i = 0; i < Math.Max(a.Length, b.Length); i++)
        {
            var left = i < a.Length ? a[i] : "(end)";
            var right = i < b.Length ? b[i] : "(end)";
            if (left != right)
                return $"First difference at line {i + 1}: the page has '{left}', the catalog gives '{right}'.";
        }
        return string.Empty;
    }

    private static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Steverzag.Lab.sln")))
                return dir.FullName;
        }
        throw new InvalidOperationException("The repository root (Steverzag.Lab.sln) wasn't found above the test's folder.");
    }
}
