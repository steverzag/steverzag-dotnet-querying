# Null propagation

Null flows through a chain like C#'s `?.`. When a step's input can be null, the step gives null instead of failing, and
a value result becomes nullable. SQL already behaves this way, so the declared type, the built type, the value in
memory and the value from the database agree:

| Selector | Type | When the input is null |
|---|---|---|
| `MaybeAverage\|Round(2)` (a `double?`) | `double?` | null |
| `Deleted\|AddDays(1)` (a `DateTime?`) | `DateTime?` | null |
| `Pow(MaybeQuantity, 2)`, `Created\|AddDays(MaybeDays)` | `double?`, `DateTime?` | null if any operand is |
| `Description\|Length` (a `string?`) | `int?` | null |
| `Category.Parent.Id` (`Category? Parent`) | `int?` | null when there's no parent |
| `Reviews\|First()\|Stars` | `int?` | null when there are no reviews |

## What can be null

- a `Nullable<T>` value;
- a property declared with a nullable reference type (`Category? Parent`, `string? Description`), read from the C#
  nullable annotations;
- a property a [policy marks](../guides/selector-policies.md#members-that-may-be-null) with `MayBeNull`, for code
  without annotations (QueryShaper's `MappedOnly` marks optional navigations from the EF model);
- anything read through one of those;
- the result of `First`, `Last` or `ElementAt` on a collection of objects, null when there's no such element;
- a division, unless it divides by a literal other than zero (division by zero gives null).

Code compiled without nullable annotations is read as not null.

## What isn't

A required navigation (`Category Category`), a non-nullable string, a collection, and a value read element by element
inside a collection unless its own path can be null (`Parts.Next.Id` is `IEnumerable<int?>`). `First` on a collection
of values (`Numbers|First()`) gives the type's default, as `FirstOrDefault` does.

## Functions that handle null themselves

They're called with the null and keep their types: `Coalesce`, `IsNullOrEmpty`, `IsNullOrWhiteSpace`, `Concat`,
`Compare`, `Greatest`, `Least`, `If`, `Switch` and the `Diff…` family (which already gives a nullable result). The
[functions reference](../reference/functions.md) marks them *handled*. A custom function says so with
`HandlesNull = true`; by default a null piped value gives null without calling it.

## How it's built

A null check in front of the step: `x.Optional == null ? null : (int?)x.Optional.Id`. EF Core translates it on
SQLite, SQL Server and PostgreSQL.

`MemberExplorer`, `FunctionCatalog.After` and QueryShaper's descriptions report the nullable types, so a UI offers
"is empty" on these values. A `bool?` reached this way can't be used in `&&`, `||` or `!` as it is: write `X == true` or
`X != false` (see [conditions](../reference/grammar.md#conditions)).

Not covered: an argument that can be null in the string functions (`Name|Substring(MaybeIndex)`) still throws in
memory.
