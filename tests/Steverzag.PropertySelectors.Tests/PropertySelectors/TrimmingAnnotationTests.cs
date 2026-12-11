using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Steverzag.PropertySelectors.Metadata;
using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors.Tests;

/// <summary>
/// The entry points carry <see cref="RequiresUnreferencedCodeAttribute"/> and <see cref="RequiresDynamicCodeAttribute"/>,
/// so a trimmed or native AOT app gets a warning at its call (decision 128.2). <c>lab/TrimCheck</c> shows the warnings.
/// </summary>
public class TrimmingAnnotationTests
{
    public static TheoryData<Type> Classes() =>
    [
        typeof(SelectorExpressions), typeof(PropertySelectorExtensions), typeof(MemberExplorer<>), typeof(FunctionCatalog),
        typeof(OperatorCatalog), typeof(SelectorRegistry),
    ];

    public static TheoryData<string> Methods() =>
    [
        "PropertySelector`1.op_Implicit", "PropertySelector.op_Implicit", "SelectorPolicy.WithRulesFromAssembly",
    ];

    private static void AssertAnnotated(MemberInfo member)
    {
        Assert.NotNull(member.GetCustomAttribute<RequiresUnreferencedCodeAttribute>());
        Assert.NotNull(member.GetCustomAttribute<RequiresDynamicCodeAttribute>());
    }

    [Theory]
    [MemberData(nameof(Classes))]
    public void AnEntryClass_IsAnnotated(Type type) => AssertAnnotated(type);

    [Theory]
    [MemberData(nameof(Methods))]
    public void AnEntryMethod_IsAnnotated(string name)
    {
        var (typeName, methodName) = (name[..name.LastIndexOf('.')], name[(name.LastIndexOf('.') + 1)..]);
        var type = typeof(PropertySelector).Assembly.GetTypes().Single(t => t.IsPublic && t.Name == typeName);
        var methods = type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => m.Name == methodName && (methodName != "op_Implicit" || m.GetParameters()[0].ParameterType == typeof(string)))
            .ToList();

        Assert.NotEmpty(methods);
        methods.ForEach(AssertAnnotated);
    }

    [Theory]
    [InlineData(typeof(PropertySelector<>))]
    [InlineData(typeof(MemberExplorer<>))]
    public void AReflectedTypeParameter_NamesTheMembersRead(Type type)
    {
        var attribute = type.GetGenericArguments()[0].GetCustomAttribute<DynamicallyAccessedMembersAttribute>();

        Assert.Equal(DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicFields, attribute?.MemberTypes);
    }
}
