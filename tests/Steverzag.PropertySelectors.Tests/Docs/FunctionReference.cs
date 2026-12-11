using System.Text;
using Steverzag.PropertySelectors.Metadata;
using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors.Tests.Docs;

/// <summary>
/// Writes <c>docs/property-selectors/reference/functions.md</c> from <see cref="FunctionCatalog.All"/> (decision 130).
/// Regenerate with <c>$env:UPDATE_DOCS=1; dotnet test --filter FunctionReferenceTests</c>.
/// </summary>
public static class FunctionReference
{
    public const string RelativePath = "docs/property-selectors/reference/functions.md";

    private const string FollowsArguments = "follows the arguments";

    private static readonly Type[] Samples =
    [
        typeof(int), typeof(long), typeof(double), typeof(decimal), typeof(bool), typeof(string),
        typeof(DateTime), typeof(DateTimeOffset), typeof(DateOnly), typeof(TimeOnly),
        typeof(List<int>), typeof(List<long>), typeof(List<double>), typeof(List<decimal>), typeof(List<string>), typeof(List<DateTime>),
    ];

    private static readonly Type[] OrderedSamples = [typeof(IOrderedEnumerable<int>), typeof(IOrderedEnumerable<string>)];

    private static readonly FunctionCategory[] CategoryOrder =
    [
        FunctionCategory.Aggregation, FunctionCategory.Element, FunctionCategory.Ordering, FunctionCategory.Math,
        FunctionCategory.String, FunctionCategory.Date, FunctionCategory.Null, FunctionCategory.Conditional,
        FunctionCategory.Conversion, FunctionCategory.Other,
    ];

    public static string Generate()
    {
        var library = BuiltInFunctions.All.Select(f => f.Name).ToHashSet(StringComparer.Ordinal);
        var functions = FunctionCatalog.All.Where(f => f.IsBuiltIn && library.Contains(f.Name)).OrderBy(f => f.Name, StringComparer.Ordinal).ToList();
        var sb = new StringBuilder();

        sb.Append("""
            # Functions reference

            <!-- Generated from FunctionCatalog by tests/Steverzag.PropertySelectors.Tests/Docs/FunctionReference.cs.
                 Don't edit by hand: run `$env:UPDATE_DOCS=1; dotnet test --filter FunctionReferenceTests`. -->

            Every built-in function, read from `FunctionCatalog.All`. A test fails when this page and the catalog differ, so
            what's here is what the library accepts. What the functions mean, their edge cases and what each database
            translates are in [Function notes](function-notes.md); how a function call is written is in the
            [grammar](grammar.md#functions-and-arguments).

            How to read the tables:
            - **Forms.** *piped*: the function works on the value before `|` (`Name|Trim()`). *piped or static*: the piped
              value is the first argument, so `Price|Round(2)` and `Round(Price, 2)` are the same. *static*: the function
              starts a chain and takes no piped value (`Now()`).
            - **Piped value.** What the value before `|` must be (for a static call, the first argument).
            - **Arguments.** The arguments written inside the parentheses, after the piped value. `…` means any number more.
            - **Result.** The type the function gives for a sample of piped types; *same as the piped value* when it keeps
              the type, *follows the arguments* when the arguments decide it (see the notes). A nullable piped value gives
              the nullable result.
            - **Null.** *gives null*: a null piped value makes the result null (a value type becomes nullable). *handled*:
              the function deals with null itself.


            """.Replace("\r\n", "\n"));

        foreach (var category in CategoryOrder)
        {
            var inCategory = functions.Where(f => f.Category == category).ToList();
            if (inCategory.Count == 0)
                continue;

            sb.Append($"## {Title(category)}\n\n");
            sb.Append("| Function | Forms | Piped value | Arguments | Result | Null |\n");
            sb.Append("|---|---|---|---|---|---|\n");

            foreach (var function in inCategory)
            {
                var first = true;
                foreach (var signature in function.Signatures)
                {
                    sb.Append("| ")
                        .Append(first ? $"`{function.Name}`" : "")
                        .Append(" | ").Append(first ? Forms(function) : "")
                        .Append(" | ").Append(PipedValue(function, signature))
                        .Append(" | ").Append(ArgumentList(function, signature))
                        .Append(" | ").Append(Result(function, signature))
                        .Append(" | ").Append(first ? Null(function) : "")
                        .Append(" |\n");
                    first = false;
                }
            }

            sb.Append('\n');
        }

        return sb.ToString().TrimEnd('\n') + "\n";
    }

    private static string Title(FunctionCategory category) => category switch
    {
        FunctionCategory.Null => "Null handling",
        _ => category.ToString(),
    };

    private static string Forms(FunctionDescriptor function)
    {
        var forms = function.Piped switch
        {
            PipedForm.Target => "piped",
            PipedForm.FirstArgument => "piped or static",
            _ => "static",
        };
        if (!function.HasGenericForm)
            forms += " (non-generic only)";
        else if (!function.HasNonGenericForm)
            forms += " (generic only)";
        return forms;
    }

    private static string Null(FunctionDescriptor function) =>
        function.Piped == PipedForm.Rejected ? "—" : function.HandlesNull ? "handled" : "gives null";

    private static string PipedValue(FunctionDescriptor function, FunctionSignature signature) => function.Piped switch
    {
        PipedForm.Target => signature.Target.Description,
        PipedForm.FirstArgument when signature.Parameters.Count > 0 => signature.Parameters[0].Description,
        PipedForm.FirstArgument when signature.Rest is not null => signature.Rest.Description,
        _ => "—",
    };

    private static string ArgumentList(FunctionDescriptor function, FunctionSignature signature)
    {
        var parameters = signature.Parameters.Select(p => p.Description).ToList();
        if (function.Piped == PipedForm.FirstArgument && parameters.Count > 0)
            parameters.RemoveAt(0);
        if (signature.Rest is not null)
            parameters.Add($"{signature.Rest.Description}, …");
        return parameters.Count == 0 ? "none" : string.Join(", ", parameters);
    }

    private static string Result(FunctionDescriptor function, FunctionSignature signature)
    {
        if (function.Piped == PipedForm.Rejected)
            return Code(Compute(signature, null, ArgumentSamples(signature.Parameters, null, alternate: false))) ?? FollowsArguments;

        if (function.Arguments == ArgumentScope.TargetElement && function.Category == FunctionCategory.Aggregation && signature.Parameters.Count > 0)
            return ByArgument(signature);

        var pairs = new List<(Type Input, Type Output)>();
        var dependsOnArguments = false;
        var samples = Samples.Any(signature.Target.Accepts) ? Samples : OrderedSamples;
        foreach (var sample in samples)
        {
            Type? output;
            if (function.Piped == PipedForm.Target)
            {
                if (!signature.Target.Accepts(sample))
                    continue;
                output = Compute(signature, sample, ArgumentSamples(signature.Parameters, sample, alternate: false));
                dependsOnArguments |= output != Compute(signature, sample, ArgumentSamples(signature.Parameters, sample, alternate: true));
            }
            else
            {
                if ((signature.Parameters.Count == 0 && signature.Rest is null) || !signature.ConstraintAt(0).Accepts(sample))
                    continue;
                output = Compute(signature, sample, Arguments(signature, sample, alternate: false));
                dependsOnArguments |= output != Compute(signature, sample, Arguments(signature, sample, alternate: true));
            }

            if (output is not null)
                pairs.Add((sample, output));
        }

        if (pairs.Count == 0 || dependsOnArguments)
            return FollowsArguments;
        if (pairs.All(p => p.Output == p.Input))
            return "same as the piped value";
        if (pairs.Select(p => p.Output).Distinct().Count() == 1)
            return Code(pairs[0].Output)!;

        return Mapping(pairs);
    }

    private static string ByArgument(FunctionSignature signature)
    {
        var pairs = new List<(Type Input, Type Output)>();
        foreach (var sample in Samples.Where(s => !s.IsGenericType && signature.Parameters[0].Accepts(s)))
        {
            if (Compute(signature, typeof(List<int>), [sample]) is { } output)
                pairs.Add((sample, output));
        }

        if (pairs.All(p => p.Output == p.Input))
            return "the argument's type";
        return "by the argument:<br>" + Mapping(pairs);
    }

    private static string Mapping(List<(Type Input, Type Output)> pairs) => string.Join("<br>", pairs
        .GroupBy(p => p.Output)
        .Select(g => $"{string.Join(", ", g.Select(p => $"`{Name(p.Input)}`"))} → `{Name(g.Key)}`"));

    private static List<Type?> Arguments(FunctionSignature signature, Type piped, bool alternate)
    {
        var arguments = new List<Type?> { piped };
        arguments.AddRange(ArgumentSamples([.. signature.Parameters.Skip(1)], piped, alternate));
        if (signature.Rest is not null)
            arguments.Add(ArgumentSamples([signature.Rest], piped, alternate)[0]);
        return arguments;
    }

    private static List<Type?> ArgumentSamples(IReadOnlyList<ArgumentConstraint> parameters, Type? piped, bool alternate)
    {
        var types = new List<Type?>();
        foreach (var parameter in parameters)
        {
            if (ReferenceEquals(parameter, ArgumentConstraint.StringLiteral))
                types.Add(typeof(string));
            else if (ReferenceEquals(parameter, ArgumentConstraint.IntegerLiteral))
                types.Add(typeof(int));
            else if (!alternate && piped is not null && parameter.Accepts(piped))
                types.Add(piped);
            else
                types.Add(Samples.FirstOrDefault(s => parameter.Accepts(s) && (!alternate || s != piped)) ?? piped);
        }
        return types;
    }

    private static Type? Compute(FunctionSignature signature, Type? piped, IReadOnlyList<Type?> arguments)
    {
        try
        {
            return signature.ResultType(piped, arguments);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }

    private static string? Name(Type? type) => type is null ? null : TypeDisplay.Name(type);

    private static string? Code(Type? type) => type is null ? null : $"`{TypeDisplay.Name(type)}`";
}
