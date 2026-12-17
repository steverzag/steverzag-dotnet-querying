using System.Diagnostics;
using System.Linq.Expressions;
using CsCheck;

namespace Steverzag.PropertySelectors.Tests;

/// <summary>
/// Property tests for the parser (decision 123.2): whatever the text, a parse gives a selector or a
/// <see cref="SelectorParseException"/> within a time budget, what parses round-trips through <c>ToString()</c>, and the
/// generic and non-generic forms agree on validity.
/// </summary>
public class ParserPropertyTests
{
    private const long Iterations = 300;
    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(1);

    public enum Status { Open, Paid, Shipped }

    public class Address
    {
        public string City { get; set; } = "";
    }

    public class Customer
    {
        public string Name { get; set; } = "";
        public int Age { get; set; }
        public Address? Address { get; set; }
    }

    public class Product
    {
        public string Name { get; set; } = "";
        public decimal Cost { get; set; }
    }

    public class Line
    {
        public int Qty { get; set; }
        public decimal Price { get; set; }
        public Product Product { get; set; } = new();
    }

    public class Order
    {
        public int Id { get; set; }
        public int? Quantity { get; set; }
        public decimal Price { get; set; }
        public double Ratio { get; set; }
        public long Big { get; set; }
        public string Name { get; set; } = "";
        public string? Note { get; set; }
        public bool Paid { get; set; }
        public bool? Flagged { get; set; }
        public DateTime Created { get; set; }
        public DateTime? Shipped { get; set; }
        public DateOnly Day { get; set; }
        public TimeOnly Time { get; set; }
        public TimeSpan Wait { get; set; }
        public DateTimeOffset At { get; set; }
        public Guid Code { get; set; }
        public Status Status { get; set; }
        public Customer? Customer { get; set; }
        public List<Line> Lines { get; set; } = [];
        public List<int> Scores { get; set; } = [];
        public List<string> Tags { get; set; } = [];
    }

    // ---- generators

    private static readonly string[] Paths =
    [
        "Id", "Quantity", "Price", "Ratio", "Big", "Name", "Note", "Paid", "Flagged", "Created", "Shipped", "Day", "Time",
        "Wait", "At", "Code", "Status", "Customer.Name", "Customer.Age", "Customer.Address.City", "Lines", "Lines.Qty",
        "Lines.Price", "Lines.Product.Cost", "Lines.Product.Name", "Scores", "Tags", "Created.Month", "Missing", "@null",
    ];

    private static readonly string[] Literals =
    [
        "0", "1", "-7", "2.5", "2.7m", "1e3", "9999999999", "99999999999999999999999", "\"x\"", "\"Paid\"", "\"\"",
        "true", "false", "null", "DateTime(\"2025-01-31T08:30:00\")", "DateOnly(\"2025-01-31\")",
        "TimeOnly(\"10:30\")", "DateTimeOffset(\"2025-01-31T00:00:00+02:00\")", "Today()", "Now()",
    ];

    private static readonly string[] Functions =
    [
        "Count", "LongCount", "CountDistinct", "Sum", "Average", "Min", "Max", "First", "Last", "ElementAt", "OrderBy",
        "OrderByDescending", "ThenBy", "Ceiling", "Floor", "Round", "Truncate", "Sign", "Pow", "Sqrt", "Exp", "Log", "Sin",
        "Greatest", "Least", "ToUpper", "ToLower", "Trim", "Substring", "IndexOf", "Replace", "Contains", "StartsWith",
        "Concat", "Join", "Compare", "IsNullOrEmpty", "AddYears", "AddDays", "AddHours", "DiffDays", "DiffMonths",
        "DiffYears", "ToInt", "ToLong", "ToDouble", "ToDecimal", "ToText", "ToDateOnly", "Coalesce", "If", "Switch",
        "Unknown",
    ];

    private static readonly string[] Operators = ["+", "-", "*", "/", "==", "!=", "<", ">", "<=", ">=", "&&", "||"];

    private static readonly string[] Tokens =
    [
        .. Paths, .. Literals, .. Functions, .. Operators, "(", ")", "|", ".", ",", "\"", "@", "$", ":", ":n", "!", "=",
        "&", " ", "  ", "\t", "\\", "[", "]", "{", "}", "'", "?", "#", "%", "^", "~", "é", "€", "\0", "\uD800",
    ];

    private static Gen<string> Grammar(int depth)
    {
        var atom = Gen.Frequency((3, Gen.OneOf(Paths)), (2, Gen.OneOf(Literals)));
        if (depth == 0)
            return atom;

        var sub = Grammar(depth - 1);
        var arguments = sub.Array[0, 3].Select(a => string.Join(", ", a));
        return Gen.Frequency(
            (4, atom),
            (3, Gen.Select(sub, Gen.OneOf(Functions), arguments, (x, f, a) => $"{x}|{f}({a})")),
            (2, Gen.Select(Gen.OneOf(Functions), arguments, (f, a) => $"{f}({a})")),
            (3, Gen.Select(sub, Gen.OneOf(Operators), sub, (x, op, y) => $"{x} {op} {y}")),
            (1, Gen.Select(sub, Gen.OneOf(Operators), sub, (x, op, y) => $"{x}{op}{y}")),
            (1, sub.Select(x => $"({x})")),
            (1, sub.Select(x => $"!{x}")),
            (1, sub.Select(x => $"-{x}")));
    }

    private static readonly Gen<string> GrammarShaped = Grammar(3);

    /// <summary>Grammar-shaped text with one edit: a token put in, a piece taken out or repeated, or the text cut short.</summary>
    private static readonly Gen<string> Mutated = Gen.Select(GrammarShaped, Gen.Int[0, 4], Gen.Int[0, 10_000], Gen.Int[1, 8], Gen.OneOf(Tokens),
        (text, kind, at, length, token) =>
        {
            var position = text.Length == 0 ? 0 : at % (text.Length + 1);
            var count = Math.Min(length, text.Length - position);
            return kind switch
            {
                0 => text.Insert(position, token),
                1 => text.Remove(position, count),
                2 => text.Insert(position, text.Substring(position, count)),
                3 => text[..position],
                _ => text.Insert(position, token).Insert(0, token),
            };
        });

    private static readonly Gen<string> TokenSoup = Gen.OneOf(Tokens).Array[0, 12].Select(t => string.Concat(t));

    private static readonly Gen<string> RandomText = Gen.Frequency(
        (2, Gen.String[Gen.Char["abzAZ09_.|()\"@$:,+-*/<>=!& \\"], 0, 40]),
        (1, Gen.String[0, 40]));

    /// <summary>Text nested past the depth limit, or long, where a recursive parser could overflow its stack.</summary>
    private static readonly Gen<string> Deep = Gen.Select(Gen.Int[0, 9], Gen.Int[1, 3_000], (kind, n) => kind switch
    {
        0 => new string('(', n) + "Id" + new string(')', n),
        1 => new string('(', n),
        2 => new string('-', n) + "Id",
        3 => new string('!', n) + "Paid",
        4 => "Id" + string.Concat(Enumerable.Repeat("|Round(0)", n)),
        5 => string.Join(" + ", Enumerable.Repeat("Id", n)),
        6 => string.Concat(Enumerable.Repeat("Coalesce(", n)) + "Quantity" + string.Concat(Enumerable.Repeat(", 1)", n)),
        7 => string.Concat(Enumerable.Repeat("First(", n % 32)) + "Missing" + new string(')', n % 32),
        8 => string.Concat(Enumerable.Repeat("Coalesce(Lines|Count(), ", n % 32)) + "Lines" + new string(')', n % 32),
        _ => "Lines" + string.Concat(Enumerable.Repeat(".Product", n)),
    });

    private static readonly Gen<string> AnyText = Gen.Frequency((3, GrammarShaped), (4, Mutated), (2, TokenSoup), (2, RandomText), (1, Deep));

    // ---- parsing

    private static (T? Value, Exception? Error) Parse<T>(Func<string, T> parse, string text) where T : class
    {
        var watch = Stopwatch.StartNew();
        try
        {
            return (parse(text), null);
        }
        catch (Exception ex)
        {
            return (null, ex);
        }
        finally
        {
            if (watch.Elapsed > Budget)
                throw new TimeoutException($"Parsing took {watch.Elapsed.TotalMilliseconds:0} ms.");
        }
    }

    private static (PropertySelector<Order>? Value, Exception? Error) Generic(string text) => Parse(t => (PropertySelector<Order>)t, text);

    private static (PropertySelector? Value, Exception? Error) NonGeneric(string text) => Parse(t => (PropertySelector)t, text);

    private static void AssertParseOrRefuse(Exception? error)
    {
        if (error is not null && error is not SelectorParseException)
            throw new Exception($"Expected a selector or a {nameof(SelectorParseException)}, got {error.GetType().Name}.", error);
    }

    private static void Check(Gen<string> gen, long iterations, Action<string> property)
        => gen.Sample(property, iter: iterations, threads: 1, print: text => text.Length > 300 ? $"{text[..300]}… ({text.Length} chars)" : text);

    internal static void GenericParsesOrRefuses(long iterations)
        => Check(AnyText, iterations, text => AssertParseOrRefuse(Generic(text).Error));

    internal static void NonGenericParsesOrRefuses(long iterations)
        => Check(AnyText, iterations, text => AssertParseOrRefuse(NonGeneric(text).Error));

    internal static void DeepParsesOrRefuses(long iterations)
        => Check(Deep, iterations, text =>
        {
            AssertParseOrRefuse(Generic(text).Error);
            AssertParseOrRefuse(NonGeneric(text).Error);
        });

    internal static void GenericRoundTrips(long iterations)
        => Check(Gen.Frequency((1, GrammarShaped), (1, Mutated)), iterations, text =>
        {
            if (Generic(text).Value is not { } selector)
                return;

            var written = selector.ToString();
            var (again, error) = Generic(written);
            if (again is null)
                throw new Exception($"'{written}', written from '{text}', doesn't parse: {error!.Message}", error);
            Assert.Equal(written, again.ToString());
            Assert.Equal(Built(selector), Built(again));
        });

    internal static void NonGenericRoundTrips(long iterations)
        => Check(Gen.Frequency((1, GrammarShaped), (1, Mutated)), iterations, text =>
        {
            if (NonGeneric(text).Value is not { } selector)
                return;

            var written = selector.ToString();
            var (again, error) = NonGeneric(written);
            if (again is null)
                throw new Exception($"'{written}', written from '{text}', doesn't parse: {error!.Message}", error);
            Assert.Equal(written, again.ToString());
        });

    internal static void FormsAgree(long iterations)
        => Check(Gen.Frequency((1, GrammarShaped), (1, Mutated)), iterations, text =>
        {
            if (Generic(text).Value is null)
                return;

            var (value, error) = NonGeneric(text);
            if (value is null)
                throw new Exception($"The generic form takes '{text}', the non-generic form doesn't: {error!.Message}", error);
        });

    [Fact]
    public void TheGenericForm_ParsesOrRefuses() => GenericParsesOrRefuses(Iterations);

    [Fact]
    public void TheNonGenericForm_ParsesOrRefuses() => NonGenericParsesOrRefuses(Iterations);

    [Fact]
    public void DeepText_ParsesOrRefuses() => DeepParsesOrRefuses(Iterations);

    [Fact]
    public void WhatParses_RoundTripsThroughToString() => GenericRoundTrips(Iterations);

    [Fact]
    public void WhatTheNonGenericFormWrites_RoundTrips() => NonGenericRoundTrips(Iterations);

    [Fact]
    public void WhatTheGenericFormTakes_TheNonGenericFormTakes() => FormsAgree(Iterations);

    [Fact]
    public void GrammarShapedText_OftenParses()
    {
        // Guards the round-trip properties: they only check text that parses.
        var parsed = GrammarShaped.Array[1000].Single().Count(text => Generic(text).Value is not null);

        Assert.True(parsed >= 150, $"Only {parsed} of 1,000 grammar-shaped texts parse.");
    }

    private static string Built(PropertySelector<Order> selector)
    {
        try
        {
            return SelectorExpressions.CreateMemberAccess(Expression.Parameter(typeof(Order), "o"), selector).ToString();
        }
        catch (Exception ex)
        {
            return $"{ex.GetType().Name}: {ex.Message}";
        }
    }

    // ---- failures the properties found, kept as regular tests (decision 123.4)

    [Theory]
    [InlineData("(-7)|Round()", "(-7)|Round()")]
    [InlineData("(-2.7m)|ToText()", "(-2.7m)|ToText()")]
    [InlineData("-(7)|Round()", "-7|Round()")]
    [InlineData("-(0)", "0")]
    [InlineData("-(-7)", "7")]
    [InlineData("--7", "7")]
    [InlineData("--(1)", "1")]
    [InlineData("-(1e3) == 2.5", "-1000.0 == 2.5")]
    [InlineData("Quantity * -(2)", "Quantity * -2")]
    public void APipedNegativeLiteral_KeepsItsParentheses(string text, string written)
    {
        PropertySelector<Order> selector = text;
        PropertySelector nonGeneric = text;

        Assert.Equal(written, selector.ToString());
        Assert.Equal(written, nonGeneric.ToString());
        Assert.Equal(Built(selector), Built(written));
    }

    [Theory]
    [InlineData("Id == (null)|ToText()")]
    [InlineData("Id > (null)|Compare(Name)")]
    [InlineData("(null)|Compare(Name) == Id")]
    public void APipedNullLiteral_IsRefused(string text)
    {
        Assert.Contains("'null' can only be compared", Assert.Throws<SelectorParseException>(() => (PropertySelector<Order>)text).Message);
        Assert.Contains("'null' can only be compared", Assert.Throws<SelectorParseException>(() => (PropertySelector)text).Message);
    }

    [Theory]
    [InlineData("1e30|Sign()", "1E+30|Sign()")]
    [InlineData("1E+30|Sign()", "1E+30|Sign()")]
    [InlineData("1e-5|Sign()", "1E-05|Sign()")]
    [InlineData("Id + 1e+30|Sign()", "Id + 1E+30|Sign()")]
    [InlineData("1e+30|Sign() > 0", "1E+30|Sign() > 0")]
    public void ANumberWithASignedExponent_CanBePiped(string text, string written)
    {
        PropertySelector<Order> selector = text;
        PropertySelector nonGeneric = text;

        Assert.Equal(written, selector.ToString());
        Assert.Equal(written, nonGeneric.ToString());
        Assert.Equal(Built(selector), Built(written));
    }

    [Theory]
    [InlineData("Pow(2.7m, 2) / 1e33 > 0")]
    [InlineData("Ratio / 1e300")]
    public void ADivisionByALiteralPastDecimal_Parses(string text)
    {
        PropertySelector<Order> selector = text;
        PropertySelector nonGeneric = text;

        Assert.Equal(selector.ToString(), nonGeneric.ToString());
    }

    [Theory]
    [InlineData("0 >= (9999999999)|Round()", "0 >= 9999999999L|Round()")]
    [InlineData("Created.Month >= (0)|Exp()", "Created.Month >= 0|Exp()")]
    [InlineData("Id > (-7)|Sign()", "Id > (-7)|Sign()")]
    public void APipedLiteralInACondition_IsAConstant(string text, string written)
    {
        PropertySelector<Order> selector = text;

        Assert.Equal(written, selector.ToString());
        Assert.Equal(Built(selector), Built(written));
    }
}

[Trait("Category", "Fuzz")]
public class ParserFuzzTests
{
    [FuzzFact]
    public void TheGenericForm_ParsesOrRefuses() => ParserPropertyTests.GenericParsesOrRefuses(FuzzFactAttribute.Iterations);

    [FuzzFact]
    public void TheNonGenericForm_ParsesOrRefuses() => ParserPropertyTests.NonGenericParsesOrRefuses(FuzzFactAttribute.Iterations);

    [FuzzFact]
    public void DeepText_ParsesOrRefuses() => ParserPropertyTests.DeepParsesOrRefuses(FuzzFactAttribute.Iterations / 10);

    [FuzzFact]
    public void WhatParses_RoundTripsThroughToString() => ParserPropertyTests.GenericRoundTrips(FuzzFactAttribute.Iterations);

    [FuzzFact]
    public void WhatTheNonGenericFormWrites_RoundTrips() => ParserPropertyTests.NonGenericRoundTrips(FuzzFactAttribute.Iterations);

    [FuzzFact]
    public void WhatTheGenericFormTakes_TheNonGenericFormTakes() => ParserPropertyTests.FormsAgree(FuzzFactAttribute.Iterations);
}
