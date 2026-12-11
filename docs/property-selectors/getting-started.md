# Getting started with PropertySelectors

This page takes you from the install to a selector running in an EF Core query, then shows how to guard selectors
that come from clients. If you want filtering, ordering and paging from a client request, start with
[QueryShaper](../query-shaper/getting-started.md) instead: it uses PropertySelectors for you.

## Install

```shell
dotnet add package Steverzag.PropertySelectors
```

The package has no dependencies. Everything in this page is in the `Steverzag.PropertySelectors` namespace.

## Parse a selector

A selector is a string. Convert it to `PropertySelector<T>`, where `T` is the type the selector reads from:

```csharp
using Steverzag.PropertySelectors;

PropertySelector<Order> customer = "Customer.Name";                 // o => o.Customer.Name
PropertySelector<Order> total    = "Lines|Sum(Quantity * UnitPrice)"; // o => o.Lines.Select(l => l.Quantity * l.UnitPrice).Sum()
PropertySelector<Order> rounded  = "Total|Round(2)";                // o => Math.Round(o.Total, 2, MidpointRounding.AwayFromZero)
PropertySelector<Order> late     = "ShippedAt == null && PlacedAt < DateTime(\"2026-01-01\")";
```

Parsing checks everything it can: syntax, property names, function names, argument types. A mistake is a
`SelectorParseException` with a message a person can read and the position of the fault:

```csharp
PropertySelector<Order> broken = "Lines|Sum(Quantity * Price)";
// SelectorParseException: Property 'Price' was not found on type 'OrderLine'. Position 21 in 'Lines|Sum(Quantity * Price)'.
```

Each selector knows the type it produces, so you can check it before building anything:

```csharp
total.Type;   // decimal
late.Type;    // bool
```

## Use it in a query

`SelectorExpressions.CreateMemberAccess` builds the expression on a parameter of your choice. Wrap it in a lambda and
hand it to LINQ:

```csharp
using System.Linq.Expressions;

var order = Expression.Parameter(typeof(Order), "o");
var body = SelectorExpressions.CreateMemberAccess(order, total);
var byTotal = Expression.Lambda<Func<Order, decimal>>(body, order);

var biggest = await db.Orders.OrderByDescending(byTotal).Take(10).ToListAsync();
```

EF Core translates the expression to SQL as if you had written the lambda yourself. The same expression runs on a
`List<Order>` through LINQ to Objects.

## Guard selectors from clients

A plain conversion (`PropertySelector<Order> s = text`) lets the text reach every public property and every function.
When the text comes from a client, parse it through a `SelectorPolicy` that says what the client may use:

```csharp
var policy = SelectorPolicy.All
    .Hide<Customer>(c => c.PasswordHash, c => c.CreditLimit)
    .ExceptFunctions(f => f.Name == "Now");

PropertySelector<Order> selector = policy.Parse<Order>(clientText);
```

A hidden member is reported exactly like a missing one, so a client can't learn that it exists. Catch
`SelectorParseException` (it derives from `ArgumentException`) and answer 400 with its `Detail`: the libraries write
their messages for clients, and never include your data.

Length and nesting are capped by `SelectorLimits` (2,000 characters, 32 levels by default), so a hostile selector can't
exhaust the stack.

## Next

- The [grammar](reference/grammar.md) and the [functions](reference/functions.md) list what a selector can say.
- [Selector policies](guides/selector-policies.md) cover the rules in depth, including what a database can run.
- [Metadata for UIs](guides/ui-metadata.md) shows how to build field pickers and completion on top.
