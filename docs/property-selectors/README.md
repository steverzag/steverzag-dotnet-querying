# PropertySelectors docs

PropertySelectors turns text such as `Address.City`, `Lines|Sum(Quantity * UnitPrice)` or `Price > Cost` into a LINQ
`Expression` that EF Core or LINQ to Objects can run. Use it when a value is chosen at run time: sort columns sent by
a UI, saved report definitions, dynamic filters. If the value is known when you compile, a plain lambda is the better
tool.

It doesn't run queries, filter or page: [QueryShaper](../query-shaper/README.md) does that on top of it. And it isn't
a general expression language: the grammar stays small and translatable to SQL.

## Start here

- [Getting started](getting-started.md): install, parse a selector, use it in a query, guard it for clients.

## Guides

- [Selector policies](guides/selector-policies.md): which members and functions a client may use, and what a database
  needs (`SelectorPolicy`).
- [Custom functions](guides/custom-functions.md): register your own functions, shadow a built-in, keep a library's
  functions in a set.
- [Names and members the caller supplies](guides/names-and-members.md): `:total` values and members a type doesn't
  declare.
- [Metadata for UIs](guides/ui-metadata.md): field pickers, the function catalog and completion as the user types.

## Reference

- [Grammar](reference/grammar.md): the selector language, construct by construct.
- [Functions](reference/functions.md): every built-in function, generated from the catalog.
- [Function notes](reference/function-notes.md): what the functions mean, their edge cases and what each database runs.
- [Errors and limits](reference/errors-and-limits.md): `SelectorParseException`, its messages and `SelectorLimits`.

## Concepts

- [How a selector resolves](concepts/how-selectors-resolve.md): dot and pipe, argument scope, declared types, the two
  forms.
- [Null propagation](concepts/null-propagation.md): how null flows through a chain, as C#'s `?.` does.

Moving from a preview? See [Upgrading to 1.0](../upgrading-to-1.0.md).
