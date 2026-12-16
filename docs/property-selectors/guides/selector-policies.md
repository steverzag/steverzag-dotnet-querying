# Selector policies

A `SelectorPolicy` decides what a selector may use: which members, which functions and operators. The same policy hides
them from the [UI metadata](ui-metadata.md) and rejects them when a selector is parsed, so what a client is offered and
what it may send agree. A policy also carries what a database needs: members that may be null, values written into the
query, and its own versions of some built-ins.

```csharp
var policy = SelectorPolicy.All
    .Hide<User>(u => u.PasswordHash)
    .ExceptFunctions(f => f.Name == "Now");

PropertySelector<Order> selector = policy.Parse<Order>(clientText);
```

- `SelectorPolicy.All` allows everything. A plain conversion (`PropertySelector<T> s = text`) and the non-generic form
  don't check a policy; only `policy.Parse<T>`, `policy.Complete<T>` and the metadata calls that take one do.
- Every method returns a new policy; a policy never changes. Rules compose and the strictest wins.
- In QueryShaper, set yours on `QueryShaperOptions.SelectorPolicy`. The shaper combines it with its preset's
  (`QueryPreset.Policy`), so you write only your app's rules.

## Members

### Typed rules

Typed rules name members with lambdas, so they can't hit another type by accident:

- `Hide<T>(x => x.A, …)` hides members of `T`. `Only<T>(x => x.A, …)` makes them the only members reachable on `T`.
  Other types are left alone.
- `For<T>(r => r.Hide(…).Only(…))` groups several rules for one type.
- A rule on `T` also covers types derived from `T`, but not `T`'s base types.
- The lambda reads one property of its parameter directly (`x => x.Name`). For a nested type, write a rule for that
  type: `For<Address>(…)`, not `x => x.Home.Street`.
- Hiding a navigation hides everything behind it.
- `Hide`s add up, and two `Only` lists on one type intersect.

For many entities, put one rules class next to each and collect them at startup:

```csharp
public sealed class CustomerRules : MemberRules<Customer>
{
    public override void Configure(MemberRulesBuilder<Customer> rules) => rules
        .Hide(c => c.PasswordHash)
        .Hide(c => c.CreditLimit);
}

SelectorPolicy.All.WithRules(new CustomerRules(), new AuditLogRules());   // explicit, no reflection
SelectorPolicy.All.WithRulesFromAssembly(typeof(Program).Assembly);       // every concrete MemberRules<T> with a public parameterless constructor
```

### Predicate rules

`Except(hide)` and `Only(allow)` take a predicate, for rules no lambda can name:

```csharp
SelectorPolicy.All.Except((type, property) => property.IsDefined(typeof(SensitiveAttribute)));
SelectorPolicy.All.Except(c => c.Source?.Name == "Address");   // everything read through any Address property
```

- The two-argument form receives the type the member is read on and the `PropertyInfo`. That type is the underlying
  type for a nullable (`DateTime`, not `DateTime?`) and the element for a collection projection (`Line` in
  `Lines.When`). A predicate that only checks `property.Name` applies to every type with a member of that name.
- The `MemberContext` form also sees where the value came from: `Source` and `SourceType` are the property the value
  was read from and the type it was read on, `null` on the root, on a function result or on a literal. The source
  carries across `|` and out of a group, so `Main.When`, `Main|When` and `(Main)|When` all see `Main`.

### How a hidden member is reported

Exactly like a missing one: "Property 'PasswordHash' was not found on type 'User'.", so a client can't tell that it
exists. The case hint ("Property names are case-sensitive: …") never names a hidden member. The real reason ("Property
'PasswordHash' on 'User' is not allowed.") is the exception's `InnerException`, for logs.

`policy.Parse<T>` checks every path in the selector: the head, after a pipe, in a function argument, in arithmetic and
inside an ordering argument. Other parse errors are reported first.

## Functions and operators

`ExceptFunctions` and `OnlyFunctions` hide functions and operators, per the type of the value they work on:

```csharp
SelectorPolicy.All.ExceptFunctions(f => f.Name == "AddDays" && f.PipedType == typeof(DateTimeOffset));
SelectorPolicy.All.OnlyFunctions(f => f.Name is "Round" or "Sum" or "+" or "-");
```

- The rule receives a `FunctionContext`: the `Name`, the `PipedType` (the type of the value the function works on) and
  `IsBuiltIn`.
- Operators go through the same rules, named by their symbol (`"/"`, `"=="`), with the left operand's type as
  `PipedType`.
- A hidden function is reported as not available for that type: "'AddDays' isn't available for a DateTimeOffset
  value." Completion, `FunctionCatalog.After(type, policy)`, `OperatorCatalog.After(type, policy)` and QueryShaper's
  descriptions leave it out.
- A rule that checks only the name hides your own function of that name too; check `IsBuiltIn` to hide the built-in
  alone.

## Members that may be null

`MayBeNull` marks members whose value can be null whatever their type and annotation say, for code compiled without
nullable annotations, such as an EF Core model's optional navigations:

```csharp
policy.MayBeNull((type, property) => type == typeof(Order) && property.Name == nameof(Order.Shipment));
// "Shipment.ShippedAt" now declares DateTime?, as SQL already returns it
```

It hides nothing. See [null propagation](../concepts/null-propagation.md). QueryShaper's `preset.MappedOnly<TDbContext>()`
fills it from the EF model.

## Values written into the query

A client's values (literals in a condition, QueryShaper's filter values) are query parameters, so requests that differ
only by a value share one compiled query. Some databases give a parameter a fixed precision and round the value: SQL
Server sends a `decimal` parameter as `decimal(18,2)`, so `Amount < 10.504` would compare with `10.50`.
`InlineValuesOf` writes the values of the named types into the query as constants instead:

```csharp
policy.InlineValuesOf(typeof(decimal));
```

Each distinct value then compiles its own query. Only the types in `SelectorPolicy.InlinableTypes` (`decimal`) can be
named. `SqlServerPresets.Default` does this for you.

## A database's version of a built-in

`RewriteBuiltIn` replaces what a built-in builds, for the piped types you choose, with an equivalent expression the
database can run:

```csharp
SelectorPolicy.All.RewriteBuiltIn("Round", type => type == typeof(decimal), e => new DecimalAsDouble().Visit(e));
```

- The rewrite gets the expression the built-in built for one call, arguments included, and must return one of the
  same type.
- It applies when a selector is parsed under the policy, so the parsed selector keeps it wherever it's built.
- Your own function of the same name isn't rewritten: use
  [`OverrideFunction`](custom-functions.md#a-database-that-needs-something-else) for one written as lambdas. Several rewrites of one function run in the order they were
  added.

This is how the QueryShaper provider presets make `Round` on a `decimal` run on SQLite and `DiffDays` run on SQL Server
(see the [function notes](../reference/function-notes.md)). Most apps don't write one.

## Combining policies

`a.And(b)` allows what both allow: members and functions pass only where both policies allow them, the `MayBeNull`
marks of both apply, and the rewrites of both run, `a`'s first. A preset's policy and the app's are combined this way.

## Members a type doesn't declare

`WithMembers(members)` adds members built from the row by an expression you supply. See
[names and members the caller supplies](names-and-members.md#members).
