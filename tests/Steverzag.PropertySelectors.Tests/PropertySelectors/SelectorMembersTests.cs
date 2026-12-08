using System.Linq.Expressions;
using Steverzag.PropertySelectors.Metadata;

namespace Steverzag.PropertySelectors.Tests;

// Decision 090.7 and its amendments: members a type doesn't declare, attached to a filter with WithMembers, written like
// properties at any depth, and seen by filter rules as stand-in properties.
public class SelectorMembersTests
{
    public class Contact
    {
        public int Id { get; set; }
        public string Email { get; set; } = "";
        public DateTime CreatedAt { get; set; }
    }

    public class VipContact : Contact
    {
        public string Tier { get; set; } = "gold";
    }

    public class Visit
    {
        public int Id { get; set; }
        public int? ContactId { get; set; }
        public string Page { get; set; } = "";
        public int Seconds { get; set; }
        public string IpAddress { get; set; } = "";
    }

    private static readonly Contact[] Contacts =
    [
        new() { Id = 1, Email = "ana@x.com", CreatedAt = new DateTime(2026, 1, 10) },
        new() { Id = 2, Email = "bo@x.com", CreatedAt = new DateTime(2026, 2, 20) },
    ];

    private static readonly Visit[] Visits =
    [
        new() { Id = 1, ContactId = 1, Page = "home", Seconds = 30, IpAddress = "10.0.0.1" },
        new() { Id = 2, ContactId = 1, Page = "pricing", Seconds = 90, IpAddress = "10.0.0.2" },
        new() { Id = 3, ContactId = null, Page = "home", Seconds = 5, IpAddress = "10.0.0.3" },
        new() { Id = 4, ContactId = 9, Page = "blog", Seconds = 12, IpAddress = "10.0.0.4" },
    ];

    private static readonly SelectorMembers Members = SelectorMembers.Empty
        .Add<Contact, IQueryable<Visit>>("Visits", c => Visits.AsQueryable().Where(v => v.ContactId == c.Id))
        .Add<Visit, Contact>("Contact", v => Contacts.AsQueryable().Where(c => (int?)c.Id == v.ContactId).FirstOrDefault()!);

    private static readonly MemberFilter Filter = MemberFilter.All.WithMembers(Members);

    private static object? Evaluate<T>(PropertySelector<T> selector, T row)
    {
        var parameter = Expression.Parameter(typeof(T), "x");
        var body = SelectorExpressions.CreateMemberAccess(parameter, selector);
        return Expression.Lambda(body, parameter).Compile().DynamicInvoke(row);
    }

    public static TheoryData<string, int, object?, Type> OnAContact => new()
    {
        { "Visits|Count()", 0, 2, typeof(int) },
        { "Visits|Count()", 1, 0, typeof(int) },
        { "Visits|Sum(Seconds)", 0, 120, typeof(int) },
        { "Visits|Count() > 1", 0, true, typeof(bool) },
        { "Visits|Max(Page)", 0, "pricing", typeof(string) },
        { "Visits|First()|Page", 0, "home", typeof(string) },
        { "Visits|First()|Contact.Email", 0, "ana@x.com", typeof(string) },
        { "Visits|First()|Contact|Visits|Count()", 0, 2, typeof(int) },
        { "If(Visits|Count() > 0, Email, \"none\")", 1, "none", typeof(string) },
    };

    [Theory]
    [MemberData(nameof(OnAContact))]
    public void AManyMember_ReadsLikeACollection(string text, int contact, object? expected, Type type)
    {
        var selector = Filter.Parse<Contact>(text);

        Assert.Equal(expected, Evaluate(selector, Contacts[contact]));
        Assert.Equal(type, selector.Type);
    }

    [Fact]
    public void AManyMember_ProjectsThroughADot()
    {
        var selector = Filter.Parse<Contact>("Visits.Page");

        Assert.Equal(["home", "pricing"], (IEnumerable<string>)Evaluate(selector, Contacts[0])!);
        Assert.Equal(typeof(IEnumerable<string>), selector.Type);
    }

    public static TheoryData<string, int, object?, Type> OnAVisit => new()
    {
        { "Contact.Email", 0, "ana@x.com", typeof(string) },
        { "Contact.Email", 2, null, typeof(string) },
        { "Contact.Email", 3, null, typeof(string) },
        { "Contact.CreatedAt", 0, new DateTime(2026, 1, 10), typeof(DateTime?) },
        { "Contact.CreatedAt", 2, null, typeof(DateTime?) },
        { "Contact.CreatedAt.Year", 2, null, typeof(int?) },
        { "Contact|Email", 2, null, typeof(string) },
        { "Contact.Email|Length", 2, null, typeof(int?) },
        { "Contact.Visits|Count()", 1, 2, typeof(int) },
    };

    [Theory]
    [MemberData(nameof(OnAVisit))]
    public void AOneMember_ReadsLikeANavigation_AndIsNullSafe(string text, int visit, object? expected, Type type)
    {
        var selector = Filter.Parse<Visit>(text);

        Assert.Equal(expected, Evaluate(selector, Visits[visit]));
        Assert.Equal(type, selector.Type);
        Assert.Equal(type, SelectorExpressions.CreateMemberAccess(Expression.Parameter(typeof(Visit), "x"), selector).Type);
    }

    [Fact]
    public void AMember_IsBuiltOnTheRow_NotAsAPropertyRead()
    {
        var body = SelectorExpressions.CreateMemberAccess(Expression.Parameter(typeof(Contact), "c"), Filter.Parse<Contact>("Visits"));

        var call = Assert.IsAssignableFrom<MethodCallExpression>(body);
        Assert.Equal(nameof(Queryable.Where), call.Method.Name);
    }

    [Fact]
    public void AMember_AppliesToDerivedTypes()
    {
        var vip = new VipContact { Id = 1 };

        Assert.Equal(2, Evaluate(Filter.Parse<VipContact>("Visits|Count()"), vip));
    }

    [Fact]
    public void ADeclaredProperty_WinsOverAMemberOfABaseType()
    {
        var filter = MemberFilter.All.WithMembers(SelectorMembers.Empty.Add<Contact, string>("Tier", c => "member"));

        Assert.Equal("gold", Evaluate(filter.Parse<VipContact>("Tier"), new VipContact()));
        Assert.Equal("member", Evaluate(filter.Parse<Contact>("Tier"), new Contact()));
    }

    [Fact]
    public void AMemberOfADerivedType_WinsOverOneOfItsBase()
    {
        var filter = MemberFilter.All.WithMembers(SelectorMembers.Empty
            .Add<Contact, string>("Label", c => "contact")
            .Add<VipContact, string>("Label", c => "vip"));

        Assert.Equal("vip", Evaluate(filter.Parse<VipContact>("Label"), new VipContact()));
        Assert.Equal("contact", Evaluate(filter.Parse<Contact>("Label"), new Contact()));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WithoutMembers_AMemberIsNotFound(bool plain)
    {
        var exception = Assert.Throws<SelectorParseException>(() => plain ? (PropertySelector<Contact>)"Visits|Count()" : MemberFilter.All.Parse<Contact>("Visits|Count()"));

        Assert.Equal("Property 'Visits' was not found on type 'Contact'.", exception.Detail);
    }

    [Fact]
    public void Members_DontLeakIntoALaterParse()
    {
        Filter.Parse<Contact>("Visits|Count()");

        Assert.Throws<SelectorParseException>(() => (PropertySelector<Contact>)"Visits|Count()");
    }

    [Fact]
    public void AMember_IsCaseSensitive_WithAHint()
    {
        var exception = Assert.Throws<SelectorParseException>(() => Filter.Parse<Contact>("visits|Count()"));

        Assert.Equal("Property 'visits' was not found on type 'Contact'. Property names are case-sensitive: 'Visits'.", exception.Detail);
    }

    [Fact]
    public void AFilterRule_HidesAMember_ByName()
    {
        var filter = Filter.Except(c => c.Property.Name == "Visits");

        var exception = Assert.Throws<SelectorParseException>(() => filter.Parse<Contact>("Visits|Count()"));

        Assert.Equal("Property 'Visits' was not found on type 'Contact'.", exception.Detail);
        Assert.Equal("Property 'Visits' on 'Contact' is not allowed.", Assert.IsType<SelectorParseException>(exception.InnerException).Detail);
    }

    [Fact]
    public void AnUnavailableMember_IsOffered_AndReadingItGivesTheReason_AtItsPosition()
    {
        var filter = MemberFilter.All.WithMembers(SelectorMembers.Empty
            .Add<Contact, IQueryable<Visit>>("Visits", c => Visits.AsQueryable().Where(v => v.ContactId == c.Id))
            .AddUnavailable<Visit, Contact>("Contact", "Contacts live elsewhere; blend them."));

        var exception = Assert.Throws<SelectorParseException>(() => filter.Parse<Contact>("Visits|First()|Contact.Email"));

        Assert.Equal("Contacts live elsewhere; blend them.", exception.Detail);
        Assert.Equal("Contact", exception.Token);
        Assert.Equal(15, exception.Position);
        Assert.Contains(filter.Complete<Visit>("").Members, m => m.Name == "Contact" && m.ChainType == typeof(Contact));
        Assert.Equal(2, Evaluate(filter.Parse<Contact>("Visits|Count()"), Contacts[0]));
    }

    [Fact]
    public void AnUnavailableMember_NeedsAReason()
    {
        Assert.Throws<ArgumentException>(() => SelectorMembers.Empty.AddUnavailable<Visit, Contact>("Contact", " "));
    }

    [Fact]
    public void AFilterRule_SeesTheMemberAsTheSource_OfAFieldReadThroughIt()
    {
        var filter = Filter.Except(c => c.Property.Name == "IpAddress" && c.Source?.Name == "Visits");

        Assert.Throws<SelectorParseException>(() => filter.Parse<Contact>("Visits.IpAddress"));
        filter.Parse<Contact>("Visits.Page");
        filter.Parse<Visit>("IpAddress");
    }

    [Fact]
    public void AFilterRule_SeesAStandInProperty_DeclaredOnTheRowType()
    {
        MemberContext? seen = null;
        var filter = Filter.Except(c =>
        {
            if (c.Property.Name == "Visits")
                seen = c;
            return false;
        });

        filter.Parse<Contact>("Visits|Count()");

        Assert.NotNull(seen);
        Assert.Equal(typeof(Contact), seen.Type);
        Assert.Equal(typeof(Contact), seen.Property.DeclaringType);
        Assert.Equal(typeof(IQueryable<Visit>), seen.Property.PropertyType);
        Assert.Null(seen.Property.GetGetMethod());
        Assert.Empty(seen.Property.GetCustomAttributes(true));
    }

    [Fact]
    public void FilterRules_KeepTheMembers()
    {
        var filter = Filter.Hide<Visit>(v => v.IpAddress).Except((_, p) => p.Name == "Seconds");

        Assert.Equal(2, Evaluate(filter.Parse<Contact>("Visits|Count()"), Contacts[0]));
    }

    [Fact]
    public void WithMembers_Adds_AndTheFilterIsNoLongerAll()
    {
        var filter = MemberFilter.All
            .WithMembers(SelectorMembers.Empty.Add<Contact, IQueryable<Visit>>("Visits", c => Visits.AsQueryable().Where(v => v.ContactId == c.Id)))
            .WithMembers(SelectorMembers.Empty.Add<Visit, int>("Twice", v => v.Seconds * 2));

        Assert.Equal(240, Evaluate(filter.Parse<Contact>("Visits|Sum(Twice)"), Contacts[0]));
        Assert.False(filter.IsAll);
        Assert.True(MemberFilter.All.WithMembers(SelectorMembers.Empty).IsAll);
    }

    [Fact]
    public void WithMembers_RejectsTheSameNameOnTheSameType()
    {
        var exception = Assert.Throws<ArgumentException>(() => Filter.WithMembers(SelectorMembers.Empty.Add<Contact, int>("visits", c => 1)));

        Assert.StartsWith("The set already has a member 'Visits' on 'Contact'.", exception.Message);
    }

    [Theory]
    [InlineData("Email", "'Contact' already has a property 'Email'.")]
    [InlineData("email", "'Contact' already has a property 'Email'.")]
    [InlineData("Visits", "The set already has a member 'Visits' on 'Contact'.")]
    [InlineData("VISITS", "The set already has a member 'Visits' on 'Contact'.")]
    [InlineData("1st", "'1st' isn't a valid member name: use a letter or '_', then letters, digits or '_'.")]
    [InlineData("Last Visit", "'Last Visit' isn't a valid member name: use a letter or '_', then letters, digits or '_'.")]
    public void Add_RejectsABadName(string name, string message)
    {
        var exception = Assert.Throws<ArgumentException>(() => Members.Add<Contact, int>(name, c => 1));

        Assert.StartsWith(message, exception.Message);
        Assert.Equal("name", exception.ParamName);
    }

    [Fact]
    public void Add_AllowsTheSameName_OnAnotherType()
    {
        var members = Members.Add<Visit, int>("Visits", v => 1);

        Assert.Equal(1, Evaluate(MemberFilter.All.WithMembers(members).Parse<Visit>("Visits"), Visits[0]));
    }

    [Fact]
    public void Complete_OffersMembers_AndTheirMembers()
    {
        Assert.Contains(Filter.Complete<Contact>("").Members, m => m.Name == "Visits" && m.ChainType == typeof(IQueryable<Visit>));
        Assert.Contains(Filter.Complete<Visit>("Contact.").Members, m => m.Name == "Email" && m.ChainType == typeof(string));
        Assert.Contains(Filter.Complete<Contact>("Visits|First()|").Members, m => m.Name == "Contact");
        Assert.DoesNotContain(MemberFilter.All.Complete<Contact>("").Members, m => m.Name == "Visits");
        Assert.DoesNotContain(Filter.Except(c => c.Property.Name == "Visits").Complete<Contact>("").Members, m => m.Name == "Visits");
    }

    [Fact]
    public void TheExplorer_ListsMembers_AndWhatIsBehindThem()
    {
        var tree = new PropertiesExplorer<Visit>().ExplorePropertiesTree(2, Filter);

        var contact = Assert.Single(tree.Selectors, s => s.Path == "Contact");
        Assert.Equal(typeof(Contact), contact.Type);
        Assert.Contains(contact.Selectors, s => s.Path == "Contact.Email");
        Assert.DoesNotContain(new PropertiesExplorer<Visit>().ExplorePropertiesTree(2).Selectors, s => s.Path == "Contact");
    }

    [Theory]
    [InlineData("Visits|First()|Contact|Visits|Count()", 2, 23, 3)]
    [InlineData("Visits|Sum(Contact|Visits|Count())", 2, 19, 3)]
    [InlineData("Visits|Count() + Visits|First()|Contact|Visits|Count()", 2, 40, 3)]
    [InlineData("Visits|First()|Contact", 1, 15, 2)]
    public void AMemberPastTheCap_IsRejected_AtItsPosition(string text, int cap, int position, int depth)
    {
        var filter = MemberFilter.All.WithMembers(Members.WithMaxDepth(cap));

        var exception = Assert.Throws<SelectorParseException>(() => filter.Parse<Contact>(text));

        Assert.Equal($"'{exception.Token}' is nested {depth} members deep; at most {cap} can be nested in one selector.", exception.Detail);
        Assert.Equal(position, exception.Position);
    }

    [Fact]
    public void AMemberPastTheCap_IsRejected_AfterADot()
    {
        var filter = MemberFilter.All.WithMembers(Members.WithMaxDepth(1));

        var exception = Assert.Throws<SelectorParseException>(() => filter.Parse<Visit>("Contact.Visits"));

        Assert.Equal("Visits", exception.Token);
        Assert.Equal(8, exception.Position);
    }

    [Theory]
    [InlineData("Visits|First()|Contact|Visits|Count()")]
    [InlineData("Visits|Sum(Contact|Visits|Count())")]
    [InlineData("Visits|Count() + Visits|Count() + Visits|First()|Contact|Id")]
    [InlineData("If(Visits|Count() > 0, Visits|First()|Contact|Visits|Count(), Visits|Count())")]
    public void SiblingMembers_DontAddUp(string text)
    {
        var filter = MemberFilter.All.WithMembers(Members.WithMaxDepth(3));

        filter.Parse<Contact>(text);
    }

    [Fact]
    public void TheCap_IsCounted_PerParse()
    {
        var filter = MemberFilter.All.WithMembers(Members.WithMaxDepth(2));

        for (var i = 0; i < 3; i++)
            filter.Parse<Contact>("Visits|First()|Contact");
    }

    [Fact]
    public void TheCap_LimitsWhatCompletionAndTheExplorerOffer()
    {
        var filter = MemberFilter.All.WithMembers(Members.WithMaxDepth(1));

        Assert.DoesNotContain(filter.Complete<Visit>("Contact.").Members, m => m.Name == "Visits");
        Assert.Contains(filter.Complete<Visit>("Contact.").Members, m => m.Name == "Email");

        var contact = Assert.Single(new PropertiesExplorer<Visit>().ExplorePropertiesTree(3, filter).Selectors, s => s.Path == "Contact");
        Assert.DoesNotContain(contact.Selectors, s => s.Path == "Contact.Visits");
        Assert.Contains(contact.Selectors, s => s.Path == "Contact.Email");
    }

    [Fact]
    public void WithMaxDepth_NeedsAtLeastOne_AndMergingKeepsTheSmallerCap()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Members.WithMaxDepth(0));
        Assert.Null(Members.MaxDepth);

        var filter = MemberFilter.All.WithMembers(Members.WithMaxDepth(3)).WithMembers(SelectorMembers.Empty.Add<Visit, int>("Twice", v => v.Seconds * 2).WithMaxDepth(1));

        Assert.Throws<SelectorParseException>(() => filter.Parse<Contact>("Visits|First()|Contact"));
    }

    [Fact]
    public void TheNonGenericForm_KeepsAMemberAsText_UntilConverted()
    {
        var selector = (PropertySelector)"Visits|Count()";

        Assert.Equal("Visits|Count()", selector.ToString());
        Assert.Equal(2, Evaluate(Filter.Parse<Contact>(selector.ToString()), Contacts[0]));
    }
}
