using Steverzag.PropertySelectors.MetaData;
using Steverzag.PropertySelectors.Registration;
using System.Linq.Expressions;

namespace Steverzag.PropertySelectors.Tests.Registration;

/// <summary>
/// A function registered with <c>SelectorRegistry.Register(token, signatures, options)</c>, without selector types:
/// it parses in both forms, builds, and shows in <see cref="FunctionCatalog"/> like a function written as types.
/// The table below is written against the public API only, as the docs' example is.
/// </summary>
public class TableRegistrationTests
{
    private const string Percent = "TestTablePercent";
    private const string Answer = "TestTableAnswer";

    public class TestItem
    {
        public int A { get; set; }
        public decimal B { get; set; }
        public int? Missing { get; set; }
        public string Name { get; set; } = "x";
    }

    private static readonly TestItem Item = new() { A = 15, B = 60m };

    private static readonly IReadOnlyList<FunctionSignature> PercentTable =
    [
        new([ArgumentConstraint.Numeric, ArgumentConstraint.Numeric],
            (_, arguments) => arguments.Any(a => a is not null && Nullable.GetUnderlyingType(a) is not null) ? typeof(double?) : typeof(double),
            p => target => BuildPercent(
                SelectorExpressions.ResolveArgument(target, p[0]),
                SelectorExpressions.ResolveArgument(target, p[1]))),
    ];

    private static readonly IReadOnlyList<FunctionSignature> AnswerTable =
    [
        new([], (_, _) => typeof(int), _ => _ => Expression.Constant(42)),
    ];

    public TableRegistrationTests()
    {
        SelectorRegistry.Register(Percent, PercentTable, new FunctionOptions { Piped = PipedForm.FirstArgument, Category = FunctionCategory.Math });
        SelectorRegistry.Register(Answer, AnswerTable, new FunctionOptions { Piped = PipedForm.Rejected, PipedHint = "Write it on its own." });
    }

    [Theory]
    [InlineData("A|TestTablePercent(B)", 25d)]
    [InlineData("TestTablePercent(A, B)", 25d)]
    [InlineData("B|TestTablePercent(A)", 400d)]
    public void BothForms_Evaluate(string text, double expected)
    {
        foreach (var selector in BothForms(text))
            Assert.Equal(expected, Evaluate<double>(selector));
    }

    [Fact]
    public void NullableArgument_GivesANullableResult()
    {
        foreach (var selector in BothForms("Missing|TestTablePercent(A)"))
            Assert.Null(Evaluate<double?>(selector));
    }

    [Fact]
    public void GenericForm_DeclaresTheResultType()
    {
        PropertySelector<TestItem> selector = "A|TestTablePercent(B)";

        Assert.Equal(typeof(double), selector.Type);
    }

    [Fact]
    public void FunctionWithoutArguments_NeedsItsParentheses()
    {
        foreach (var selector in BothForms(Answer + "()"))
            Assert.Equal(42, Evaluate<int>(selector));

        var bare = Assert.Throws<SelectorParseException>(() => (PropertySelector<TestItem>)Answer);
        Assert.EndsWith($"To call the function, write '{Answer}()'.", bare.Detail);
    }

    [Fact]
    public void ToString_WritesThePipedForm()
    {
        foreach (var selector in BothForms("A|TestTablePercent(B)"))
            Assert.Equal("A|TestTablePercent(B)", selector.ToString());
    }

    [Fact]
    public void WrongArgumentCount_SaysWhatTheFunctionTakes()
    {
        var error = Assert.Throws<SelectorParseException>(() => (PropertySelector<TestItem>)"TestTablePercent(A)");

        Assert.Contains("can't be called with 1 argument", error.Message);
        Assert.Contains("It takes 2 arguments", error.Message);
    }

    [Fact]
    public void WrongArgumentType_NamesTheArgument()
    {
        var error = Assert.Throws<SelectorParseException>(() => (PropertySelector<TestItem>)"TestTablePercent(A, Name)");

        Assert.Contains("argument 2", error.Message);
    }

    [Fact]
    public void PipedIntoARejectingFunction_UsesTheHint()
    {
        var error = Assert.ThrowsAny<ArgumentException>(() => (PropertySelector<TestItem>)"A|TestTableAnswer()");

        Assert.Contains("takes no piped value", error.Message);
        Assert.Contains("Write it on its own.", error.Message);
    }

    [Fact]
    public void Catalog_DescribesTheFunctionFromItsOptions()
    {
        var function = FunctionCatalog.Find(Percent);

        Assert.NotNull(function);
        Assert.Equal(FunctionCategory.Math, function.Category);
        Assert.Equal(PipedForm.FirstArgument, function.Piped);
        Assert.True(function.HasGenericForm);
        Assert.True(function.HasNonGenericForm);
        Assert.Equal(PercentTable, function.Signatures);
    }

    [Fact]
    public void Catalog_OffersTheFunctionAfterANumber()
    {
        var match = Assert.Single(FunctionCatalog.After(typeof(int)), m => m.Function.Token == Percent);

        Assert.Single(match.Parameters);
        Assert.Equal(typeof(double), match.ResultType);
        Assert.DoesNotContain(FunctionCatalog.After(typeof(int)), m => m.Function.Token == Answer);
    }

    [Fact]
    public void RegisteringTheSameTableAgain_DoesNothing()
    {
        SelectorRegistry.Register(Percent, [.. PercentTable], new FunctionOptions { Piped = PipedForm.FirstArgument, Category = FunctionCategory.Math });

        Assert.Equal(25d, Evaluate<double>((PropertySelector<TestItem>)"A|TestTablePercent(B)"));
    }

    [Fact]
    public void RegisteringDifferentOptions_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => SelectorRegistry.Register(Percent, PercentTable));
    }

    [Fact]
    public void RegisteringDifferentSignatures_Throws()
    {
        Assert.Throws<InvalidOperationException>(() =>
            SelectorRegistry.Register(Answer, PercentTable, new FunctionOptions { Piped = PipedForm.Rejected, PipedHint = "Write it on its own." }));
    }

    [Fact]
    public void TokenTakenBySelectorTypes_Throws()
    {
        TestPipeSum.Register();

        Assert.Throws<InvalidOperationException>(() => SelectorRegistry.Register(TestPipeSumSelector<object>.Token, PercentTable));
    }

    [Fact]
    public void SelectorTypesForATableToken_Throw()
    {
        Assert.Throws<InvalidOperationException>(() =>
            SelectorRegistry.Register(Percent, typeof(TestPipeSumSelector<>), typeof(TestPipeSumSelector)));
    }

    [Fact]
    public void TheTableIsCopied()
    {
        List<FunctionSignature> table = [.. AnswerTable];
        SelectorRegistry.Register("TestTableCopied", table);

        table.Clear();

        Assert.Single(FunctionCatalog.Find("TestTableCopied")!.Signatures);
    }

    [Theory]
    [InlineData("Test Table")]
    [InlineData("1Answer")]
    [InlineData("Answer()")]
    [InlineData("$FN_TESTTABLE_BAD")]
    [InlineData("true")]
    [InlineData("")]
    public void ANameThatIsntAnIdentifier_Throws(string token)
    {
        Assert.Throws<ArgumentException>(() => SelectorRegistry.Register(token, AnswerTable));
    }

    [Fact]
    public void EmptyTable_Throws()
    {
        Assert.Throws<ArgumentException>(() => SelectorRegistry.Register("TestTableEmpty", []));
    }

    private static Expression BuildPercent(Expression value, Expression total)
    {
        var nullable = Nullable.GetUnderlyingType(value.Type) is not null || Nullable.GetUnderlyingType(total.Type) is not null;
        var type = nullable ? typeof(double?) : typeof(double);

        return Expression.Divide(
            Expression.Multiply(Expression.Convert(value, type), Expression.Constant(100d, type)),
            Expression.Convert(total, type));
    }

    private static PropertySelector[] BothForms(string text) =>
        [(PropertySelector)text, (PropertySelector<TestItem>)text];

    private static TResult Evaluate<TResult>(PropertySelector selector)
    {
        var parameter = Expression.Parameter(typeof(TestItem), "p");
        var body = SelectorExpressions.CreateMemberAccess(parameter, selector);
        return Expression.Lambda<Func<TestItem, TResult>>(Expression.Convert(body, typeof(TResult)), parameter).Compile()(Item);
    }
}
