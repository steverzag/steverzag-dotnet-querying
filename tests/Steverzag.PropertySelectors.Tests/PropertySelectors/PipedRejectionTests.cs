using System.Linq.Expressions;

namespace Steverzag.PropertySelectors.Tests;

public class PipedRejectionTests
{
    public class Item
    {
        public string Name { get; set; } = "Ann";
        public DateTime Created { get; set; } = new(2000, 1, 1);
        public InnerItem Inner { get; set; } = new();
    }

    public class InnerItem
    {
        public int A { get; set; }
    }

    public static TheoryData<string, string> RejectedFunctions => new()
    {
        { "Created", "Now()" },
        { "Created", "UtcNow()" },
        { "Created", "Today()" },
        { "Name", "DateTime(\"2024-01-01T08:30:00\")" },
        { "Name", "DateOnly(\"2024-01-01\")" },
        { "Name", "TimeOnly(\"08:30\")" },
        { "Name", "Join(\",\", \"x\")" },
        { "Name|Trim()", "Now()" },
    };

    [Theory]
    [MemberData(nameof(RejectedFunctions))]
    public void FunctionWithoutASubject_RejectsThePipedForm(string piped, string function)
    {
        var text = $"{piped}|{function}";
        var token = function.Split('(')[0];
        var expected = $"{token} takes no piped value, but '{piped}' is piped into it. Write it at the start of a chain: '{function}'.";

        foreach (var parse in BothParsers)
        {
            var exception = Assert.Throws<SelectorParseException>(() => parse(text));
            Assert.StartsWith(expected, exception.Message);
        }
    }

    [Theory]
    [MemberData(nameof(RejectedFunctions))]
    public void FunctionWithoutASubject_StillWorksAtTheStartOfAChain(string _, string function)
    {
        foreach (var parse in BothParsers)
            Assert.NotNull(Evaluate(parse(function)));
    }

    [Fact]
    public void StringJoin_ExplainsWhereThePipedValueGoes()
    {
        foreach (var parse in BothParsers)
        {
            var exception = Assert.Throws<SelectorParseException>(() => parse("Name|Join(\",\", \"x\")"));
            Assert.EndsWith(
                "Its first argument is the separator. To join the piped value, pass it as one of the values after the separator.",
                exception.Detail);
        }
    }

    [Fact]
    public void PipedForm_WithTheSubjectRepeated_ExplainsThePipedRule()
    {
        foreach (var parse in BothParsers)
        {
            var exception = Assert.Throws<SelectorParseException>(() => parse("Inner|Greatest(A, 1)"));
            Assert.Equal(
                "Greatest can't be called with 2 arguments besides the piped value: 'Inner|Greatest(A, 1)'. " +
                "It takes 1 argument besides the piped value. " +
                "The piped value is its first argument, so 'Inner|Greatest(…)' means 'Greatest(Inner, …)'.",
                exception.Detail);
        }
    }

    [Theory]
    [InlineData("Greatest(1)", "Greatest can't be called with 1 argument: 'Greatest(1)'. It takes 2 arguments.")]
    [InlineData("Round()", "Round can't be called with no arguments: 'Round()'. It takes 1 or 2 arguments.")]
    [InlineData("Round(1, 2, 3)", "Round can't be called with 3 arguments: 'Round(1, 2, 3)'. It takes 1 or 2 arguments.")]
    [InlineData("Name|Trim(1)", "Trim can't be called with 1 argument: 'Trim(1)'. It takes no arguments.")]
    public void WrongArgumentCount_SaysWhatWasWritten(string text, string expected)
    {
        foreach (var parse in BothParsers)
            Assert.Equal(expected, Assert.Throws<SelectorParseException>(() => parse(text)).Detail);
    }

    private static readonly Func<string, PropertySelector>[] BothParsers =
    [
        text => (PropertySelector)text,
        text => (PropertySelector<Item>)text,
    ];

    private static object? Evaluate(PropertySelector selector)
    {
        var root = Expression.Parameter(typeof(Item), "p");
        var body = SelectorExpressions.CreateMemberAccess(root, selector);
        return Expression.Lambda<Func<Item, object?>>(Expression.Convert(body, typeof(object)), root).Compile()(new Item());
    }
}
