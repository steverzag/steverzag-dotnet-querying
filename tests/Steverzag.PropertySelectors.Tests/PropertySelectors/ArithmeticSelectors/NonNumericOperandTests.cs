using System.Linq.Expressions;

namespace Steverzag.PropertySelectors.Tests.ArithmeticSelectors;

public class NonNumericOperandTests
{
    public class Item
    {
        public int Age { get; set; } = 30;
        public string Name { get; set; } = "Ann";
        public DateTime Created { get; set; } = new(2024, 1, 1);
        public DateTime? Deleted { get; set; }
        public List<int> Scores { get; set; } = [1, 2];
        public List<Line> Lines { get; set; } = [new()];
    }

    public class Line
    {
        public int Quantity { get; set; } = 1;
    }

    private static void ParseAndBuild(string text, bool generic)
    {
        PropertySelector selector = generic ? (PropertySelector<Item>)text : (PropertySelector)text;
        SelectorExpressions.CreateMemberAccess(Expression.Parameter(typeof(Item), "x"), selector);
    }

    private static string Needs(char op, string operand, string type) => $"'{op}' needs numeric operands: '{operand}' is {type}.";

    public static TheoryData<string, bool, string, string, int, string> Rejected
    {
        get
        {
            var data = new TheoryData<string, bool, string, string, int, string>();

            foreach (var generic in new[] { true, false })
            {
                data.Add("\"a\" + 1", generic, Needs('+', "\"a\"", "string"), "\"a\" + 1", 4, "+");
                data.Add("1 + \"a\"", generic, Needs('+', "\"a\"", "string"), "1 + \"a\"", 2, "+");
                data.Add("true * 2", generic, Needs('*', "true", "bool"), "true * 2", 5, "*");
                data.Add("Age - \"ab\"|$FN_STR_LENGTH * \"x\"", generic, Needs('*', "\"x\"", "string"), "Age - \"ab\"|$FN_STR_LENGTH * \"x\"", 26, "*");
                data.Add("-\"a\"", generic, "'-' needs a numeric operand: '\"a\"' is string.", "-\"a\"", 0, "-");
                data.Add("$FN_MATH_MAX(Age, \"a\" / 2)", generic, Needs('/', "\"a\"", "string"), "$FN_MATH_MAX(Age, \"a\" / 2)", 22, "/");
                data.Add("Scores * 2", generic, Needs('*', "Scores", "List<int>"), "Scores * 2", 7, "*");
                data.Add("Lines.Quantity * 2", generic, Needs('*', "Lines.Quantity", "IEnumerable<int>"), "Lines.Quantity * 2", 15, "*");
            }

            data.Add("Name + 1", true, Needs('+', "Name", "string"), "Name + 1", 5, "+");
            data.Add("Created * 2", true, Needs('*', "Created", "DateTime"), "Created * 2", 8, "*");
            data.Add("Deleted + 1", true, Needs('+', "Deleted", "DateTime?"), "Deleted + 1", 8, "+");
            data.Add("(Age + 1) * Name", true, Needs('*', "Name", "string"), "(Age + 1) * Name", 10, "*");
            data.Add("Age + Name * 2", true, Needs('*', "Name", "string"), "Age + Name * 2", 11, "*");
            data.Add("-Name", true, "'-' needs a numeric operand: 'Name' is string.", "-Name", 0, "-");

            data.Add("Name + 1", false, Needs('+', "Name", "string"), "Name + 1", 5, "+");
            data.Add("Created * 2", false, Needs('*', "Created", "DateTime"), "Created * 2", 8, "*");
            data.Add("Deleted + 1", false, Needs('+', "Deleted", "DateTime?"), "Deleted + 1", 8, "+");
            data.Add("(Age + 1) * Name", false, Needs('*', "Name", "string"), "(Age + 1) * Name", 10, "*");
            data.Add("Age + Name * 2", false, Needs('*', "Name", "string"), "Name * 2", 5, "*");
            data.Add("-Name", false, "'-' needs a numeric operand: 'Name' is string.", "-Name", 0, "-");

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Rejected))]
    public void ANonNumericOperand_IsASelectorParseException_AtTheOperator(string text, bool generic, string detail, string selector, int position, string token)
    {
        var exception = Assert.Throws<SelectorParseException>(() => ParseAndBuild(text, generic));

        Assert.Equal(detail, exception.Detail);
        Assert.Equal(selector, exception.Selector);
        Assert.Equal(position, exception.Position);
        Assert.Equal(token, exception.Token);
    }

    [Theory]
    [InlineData("\"a\" + 1", true)]
    [InlineData("\"a\" + 1", false)]
    [InlineData("Name + 1", true)]
    [InlineData("-\"a\"", false)]
    public void ALiteralOrTypedOperand_IsRejectedWhenParsed_NotWhenBuilt(string text, bool generic)
    {
        Assert.Throws<SelectorParseException>(() => generic ? (PropertySelector<Item>)text : (PropertySelector)text);
    }
}
