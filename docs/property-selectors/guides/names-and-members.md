# Names and members the caller supplies

Sometimes a selector needs a value the row doesn't have. PropertySelectors offers two ways to supply one: a **name**
(`:total`) for a value the selector refers to, and a **member** (`Visits`) that a type doesn't declare but reads like a
property. QueryShaper builds its request variables on names and its relations between sources on members.

## Names: `:name`

A selector can use a value it can't compute itself, the way a spreadsheet formula refers to a total kept in one cell:
`Quantity / :total * 100`. The caller says what each name stands for when it parses, and the selector builds that
expression where the name appears.

```csharp
var names = SelectorNames.Empty
    .AddValue("total", 2500m)                              // the same for every row, sent as a query parameter
    .Add("average", averageExpression)                     // any expression that doesn't depend on the row
    .Add<Product, int>("reviews", p => p.Reviews.Count);   // computed from each row

PropertySelector<OrderLine> share = names.Parse<OrderLine>("Quantity / :total * 100");
PropertySelector<OrderLine> shareUnderPolicy = policy.Parse<OrderLine>("Quantity / :total * 100", names);
```

- **Where a name can be written:** wherever a chain can start: on its own (`:total`), as an operand (`Price > :budget`,
  `-:total`), as a function argument (`Round(:share, 2)`), and piped onward (`:total|Round(2)`, `:label|Length`). Not
  after a `|`, and a member after a name goes after a pipe: `:start.Year` is "A member can't follow a name with '.'.
  Write it after a pipe: ':start|Year'."
- **Names** are identifiers, given without the `:`, and case-sensitive: `:Total` when only `total` is defined is
  "Unknown name ':Total'. Names are case-sensitive: ':total'." A set of names is immutable (each `Add` returns a new
  one); adding a name twice, or an invalid one, is an `ArgumentException`.
- **Three kinds:**
  - `AddValue(name, value)`: a value sent as a query parameter, so requests that differ only by the value share EF's
    compiled query.
  - `Add(name, expression)`: any expression that doesn't depend on the row, such as a subquery over another table.
  - `Add<TRow, TValue>(name, row => …)`: built on the row the selector reads. Where the row is another type (inside an
    ordering function's argument, the row is the element) it's "':reviews' is computed from a Product row; here the row
    is a Review."
- **Types:** a name declares its value's type. A name that can be null lifts what's piped after it, as an optional
  navigation does: with a `string` name, `:label|Length` is `int?`.
- **Only the generic form resolves names.** The non-generic form keeps `:total` as text, so a request DTO can carry it;
  building it is a `SelectorParseException` that points at the name. Convert it with `selector.ToGeneric<T>(names)`. A
  plain parse has no names: a reference is "Unknown name ':total'.", and names given to one parse don't leak into the
  next.
- **Policies** check the selector, not what a name stands for: the caller supplied that expression.
- **Completion:** `policy.Complete<OrderLine>("Quantity / :total|", names)` completes what follows a name by its type, and
  lists the names in `Names`, with their types, wherever a selector can start.

## Members

A type can be given members it doesn't declare, each built from the row by an expression you supply, such as a
contact's visits from a table the model doesn't relate to contacts. Unlike a name, a member is written like a property,
on any type, at any depth, and can be followed with `.` as well as `|`. Members are attached to a
[selector policy](selector-policies.md):

```csharp
var members = SelectorMembers.Empty
    .Add<Contact, IQueryable<WebVisit>>("Visits", c => visits.Where(v => v.ContactId == c.Id))
    .Add<WebVisit, Contact>("Contact", v => contacts.Where(c => (int?)c.Id == v.ContactId).FirstOrDefault()!);

var policy = SelectorPolicy.All.WithMembers(members);
policy.Parse<Contact>("Visits|Count()");                // visits.Where(v => v.ContactId == c.Id).Count()
policy.Parse<WebVisit>("Contact.Email");                // null when the visit has no contact
policy.Parse<Contact>("Visits|First()|Contact.Email");  // members keep working mid-chain
```

- **Where a member applies:** on its row type and on types derived from it. A property the type declares wins over a
  member of a base type with the same name; a member of a derived type wins over one of its base.
- **Names** are identifiers and case-sensitive. `Add` rejects, as an `ArgumentException`: an invalid name, a name
  `TRow` already has as a property (or one that differs only by case), and a second member of `TRow` with that name.
- **Types and nulls:** a member declares its value's type. A reference that isn't a collection may be null, so what
  follows it is [null-propagated](../concepts/null-propagation.md): `Contact.CreatedAt` is `DateTime?`. A collection
  projects through `.` as a navigation does: `Visits.Page` is `IEnumerable<string>`.
- **Policy rules** see a member as a read-only property declared on its row type, so rules apply as to any member:
  `Except(c => c.Property.Name == "Visits")` hides it, and
  `Except(c => c.Property.Name == "IpAddress" && c.Source?.Name == "Visits")` hides a field read through it. Lambda
  rules (`Hide<Contact>(x => x.Visits)`) can't name one, since it isn't a C# member.
- **`WithMembers`** returns a new policy with the members added to those it already has; the policy's rules keep them.
  `Complete` and `MemberExplorer` list members, and what's behind them, under that policy.
- **Depth cap.** `members.WithMaxDepth(n)` caps how many members one selector nests, counted along a chain with a
  function's arguments nested in the chain they're piped from: `Visits|First()|Contact|Visits` and
  `Visits|Sum(Contact|Visits|Count())` are 3 deep, `Visits|Count() + Tours|Count()` is 1. The member past the cap is
  "'Visits' is nested 3 members deep; at most 2 can be nested in one selector." Merging two sets keeps the smaller cap.
- **Only the generic form resolves members.** The non-generic form keeps `Visits|Count()` as text; parse it with the
  policy once the type is known.
- **Unavailable members.** `members.AddUnavailable<Contact, IQueryable<WebVisit>>("Visits", reason)` declares a member
  a selector can't read, with the reason a client should see. Reading it is a `SelectorParseException` at its position
  whose `Detail` is `reason`; a rule that hides it wins, with the usual "not found". Completion and the explorer still
  list it, with nothing behind it, so a client can show it and learn why when it's used.
