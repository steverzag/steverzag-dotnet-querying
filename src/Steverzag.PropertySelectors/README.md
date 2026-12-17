# Steverzag.PropertySelectors

Turns text such as `Address.City`, `Lines|Sum(Quantity * UnitPrice)` or `Price > Cost` into a LINQ `Expression`
that EF Core or LINQ to Objects can run. Use it when a value is chosen at run time: sort columns sent by a UI, saved
report definitions, dynamic filters. No dependencies.

```shell
dotnet add package Steverzag.PropertySelectors
```

```csharp
using System.Linq.Expressions;
using Steverzag.PropertySelectors;

PropertySelector<Order> total = "Lines|Sum(Quantity * UnitPrice)";
var parameter = Expression.Parameter(typeof(Order), "o");
var byTotal = Expression.Lambda<Func<Order, decimal>>(SelectorExpressions.CreateMemberAccess(parameter, total), parameter);

var biggest = db.Orders.OrderByDescending(byTotal).Take(10);

// Text from a client: check it against your rules first.
var policy = SelectorPolicy.All.Hide<Customer>(c => c.Email);
var selector = policy.Parse<Order>(clientText);   // SelectorParseException with a position if it's wrong
```

## Documentation

- [Getting started](https://github.com/steverzag/steverzag-dotnet-querying/blob/main/docs/property-selectors/getting-started.md)
- [Grammar](https://github.com/steverzag/steverzag-dotnet-querying/blob/main/docs/property-selectors/reference/grammar.md) and [functions](https://github.com/steverzag/steverzag-dotnet-querying/blob/main/docs/property-selectors/reference/functions.md)
- [All the docs](https://github.com/steverzag/steverzag-dotnet-querying/blob/main/docs/property-selectors/README.md)
- [Upgrading to 1.0](https://github.com/steverzag/steverzag-dotnet-querying/blob/main/docs/upgrading-to-1.0.md)

To filter, order, page and group whole queries from a client's request, see
[Steverzag.QueryShaper](https://www.nuget.org/packages/Steverzag.QueryShaper).
