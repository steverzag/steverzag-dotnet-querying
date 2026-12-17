# Custom functions

A function of your own is written like a built-in: `Discount|Percent(Total)` or `Percent(Discount, Total)`. There are
two ways to define one:

- **[C# lambdas](#write-it-as-lambdas)**, one per type. Start here.
- **[A table of signatures](#register-a-table)**, where you build the expression yourself: for what a lambda can't say,
  such as a function over any collection, over any type, or with any number of arguments.

## Write it as lambdas

```csharp
using Steverzag.PropertySelectors;

public static class AppFunctions
{
    public static readonly SelectorFunction RoundAway = SelectorFunction
        .Define("RoundAway", (decimal value, int digits) => Math.Round(value, digits, MidpointRounding.AwayFromZero))
        .Overload((double value, int digits) => Math.Round(value, digits, MidpointRounding.AwayFromZero));
}

var policy = SelectorPolicy.All.WithFunctions(AppFunctions.RoundAway);
var selector = policy.Parse<Order>("Total|RoundAway(1)");
```

With QueryShaper, add it once with `b.AddFunction(AppFunctions.RoundAway)` instead; see
[your own functions](../../query-shaper/guides/configuration.md#your-own-functions).

- **Only a policy that carries the function knows it.** It isn't in `SelectorRegistry`, so two parts of an app can have
  different ones.
- **The first parameter is the piped value**: `Total|RoundAway(1)` and `RoundAway(Total, 1)` are the same call.
- **The overload is chosen by type.** An exact match wins; otherwise C#'s implicit conversions apply: an `int` fits
  `decimal` and `double`, and a `double` property doesn't fit `decimal`. When `decimal` and `double` both fit, it's
  `double`, as for the built-in math. A number written as an argument fits a `decimal` too
  (`Price|Percent(12.5)`); a piped one doesn't (`2.5|Percent(10)` is a `double`; write `2.5m`).
- **Write plain types: a null argument gives null**, without running the lambda. An overload that handles null itself
  takes a nullable value type (`decimal? value`). The first parameter must be nullable in every overload or in none.
- **The lambda becomes part of the query**, so on a database it can use only what the database's provider translates.
- **Make it safe for any value.** Where it runs in .NET, an exception it throws isn't turned into a
  `SelectorParseException`: `text.Substring(0, 1)` fails on an empty text.

### A database that needs something else

Some lambdas don't translate. `MidpointRounding.AwayFromZero` doesn't with EF Core's SQLite, SQL Server or PostgreSQL
providers: a filter on `RoundAway` fails there. Their `ROUND` already rounds a half away from zero, so override the function
for that database:

```csharp
var sqlServer = policy
    .OverrideFunction(AppFunctions.RoundAway, (decimal value, int digits) => Math.Round(value, digits))
    .OverrideFunction(AppFunctions.RoundAway, (double value, int digits) => Math.Round(value, digits));
```

- An override replaces the overload with the same parameter types and must return the same type. The other overloads keep
  their own lambda.
- It applies only to a call that reads a row. `RoundAway(2.5, 0)` is computed in .NET, so it keeps the function's lambda.
- Skip it where the lambda runs as written.

## Register a table

A table of overloads is registered in `SelectorRegistry`, for the whole process, with one call at startup:

```csharp
using System.Linq.Expressions;
using Steverzag.PropertySelectors;
using Steverzag.PropertySelectors.Registration;

public static class AcmeFunctions
{
    public const string Percent = "Percent";

    // Percent(Discount, Total), or piped: Discount|Percent(Total)
    public static readonly IReadOnlyList<FunctionSignature> PercentTable =
    [
        new([ArgumentConstraint.Numeric, ArgumentConstraint.Numeric],
            // The result type, from the argument types. A type is null while it isn't known yet.
            (_, args) => args.Any(a => a is not null && Nullable.GetUnderlyingType(a) is not null) ? typeof(double?) : typeof(double),
            // The arguments, then the target: build the expression.
            p => target => BuildPercent(SelectorExpressions.ResolveArgument(target, p[0]),
                                        SelectorExpressions.ResolveArgument(target, p[1]))),
    ];

    public static void Register() =>
        SelectorRegistry.Register(Percent, PercentTable,
            new FunctionOptions { Piped = PipedForm.FirstArgument, Category = FunctionCategory.Math });

    private static Expression BuildPercent(Expression value, Expression total)
    {
        var nullable = Nullable.GetUnderlyingType(value.Type) is not null || Nullable.GetUnderlyingType(total.Type) is not null;
        var type = nullable ? typeof(double?) : typeof(double);

        return Expression.Divide(
            Expression.Multiply(Expression.Convert(value, type), Expression.Constant(100d, type)),
            Expression.Convert(total, type));
    }
}
```

`Register(name, signatures, options)` copies the table and makes the function parse in both the generic and the
non-generic form. Call it before the first parse. Registering the same table again does nothing, so startup code can
run twice.

### A signature

- **Parameter constraints**, one per argument: `Any`, `Numeric`, `Integer`, `String`, `Bool`, `DateLike`,
  `Collection`, `NumericCollection`, `Of(type)`, `Family(description, isMember)`, and the literal-only `StringLiteral`
  and `IntegerLiteral`. A nullable type matches like its underlying type. A constraint's `Description` ("a number") is
  what error messages and the [functions reference](../reference/functions.md) show.
- **`Target`** (default `Any`): what the piped value must be, for a function that works on it (`Collection` for the
  aggregates, `String` for `Trim`).
- **`Rest`** (optional): the constraint for any number of extra arguments, as in `Coalesce` and `Join`.
- **A result rule** `(targetType, argumentTypes) → Type?`. Either type may be `null` when it isn't known yet; return
  `null` then rather than guess.
- **`Bind`**, which receives the arguments and returns the function that builds the expression from the target. It
  runs when the overload is resolved, so it can validate the arguments; an exception it throws is a parse error.

How overloads are chosen is in [how a selector resolves](../concepts/how-selectors-resolve.md#function-overloads).

### Options

| `FunctionOptions` | Meaning |
|---|---|
| `Piped = PipedForm.Target` (default) | The piped value is the target the overload receives, as for `Trim` or the aggregates. |
| `Piped = PipedForm.FirstArgument` | The function takes its subject as argument 0, so it has a [static form](../reference/grammar.md#piped-and-static-forms) too. When piped, a placeholder for the piped value is inserted as argument 0. Resolve every argument with `SelectorExpressions.ResolveArgument(target, argument)`, which turns the placeholder into the piped value and resolves the others against the scope root. |
| `Piped = PipedForm.Rejected` | The function has no subject, and piping into it is an error. `PipedHint` adds a sentence to that error. |
| `Arguments = ArgumentScope.Root` (default) | Arguments are typed against the scope root, which is what `ResolveArgument` uses. |
| `Arguments = ArgumentScope.TargetElement` | Arguments are typed against the element of the target, for a function that builds a lambda over the elements, as the orderings do. |
| `Category` | The group a UI lists it under (`Math`, `String`, …); `Other` by default. |
| `HandlesNull` | The function deals with a null piped value itself. By default a null piped value gives null without calling it, and a value result becomes nullable ([null propagation](../concepts/null-propagation.md)). |

Call `SelectorRegistry.Initialize()` at startup if you want the one-time scan of the built-ins done before the first
request.

## Selector types

A function can also be written as two types, which an assembly scan registers:

1. Inherit `FunctionPropertySelector<T>` and the non-generic `FunctionPropertySelector`.
2. Expose public constructors `()` and `(List<PropertySelector>)`.
3. Decorate both with `[SelectorToken("Percent")]`; the attribute takes the same options as `FunctionOptions`.
4. Implement `IFunctionSignatures` in both, with a static `Signatures` property that returns the table.
5. At startup, call `SelectorRegistry.RegisterAssembly(typeof(MyFunction<>).Assembly)`.

## Names

In a registry, a name belongs to one registration, whatever its signatures, because an overload added to someone else's function
could change which overload an existing selector picks:

- A name already registered with a different table, or to selector types, throws.
- A name that differs from one of your functions only by case is rejected, so the "names are case-sensitive" hint
  always points at one function.
- A package that ships functions should expose its tables and let the app register them, so the app chooses the names
  and two packages can't lock each other out.

### A built-in's name

Your function may take a built-in's name. It **shadows** the built-in for the piped types its overloads accept, and
the built-in keeps the rest:

```csharp
// Round on a decimal is now yours; on any other number it's still the built-in.
public static readonly SelectorFunction Round = SelectorFunction
    .Define("Round", (decimal value) => Math.Round(value, MidpointRounding.AwayFromZero))
    .Overload((decimal value, int digits) => Math.Round(value, digits, MidpointRounding.AwayFromZero));
```

- Lambdas also take the types that convert to theirs: the `Round` above takes an `int` too, and gives a `decimal`.
- The built-in `Round` checks its digits (0 to 28, or 0 to 15). Yours does what its lambda does.
- On a database, this one needs an [override](#a-database-that-needs-something-else).

- For a table to take the whole name, accept every type: `Target = ArgumentConstraint.Any`, or `Any` as the first argument of a
  `FirstArgument` function.
- In the non-generic form, where the piped type isn't known when parsed, your function is used.
- For a registered function, `FunctionCatalog.All` lists both, yours first; `FunctionDescriptor.IsBuiltIn` tells them apart.
  `FunctionCatalog.After(type)` lists the one that wins for that type and marks yours `ShadowsBuiltIn`.
- A database's [version of a built-in](selector-policies.md#a-databases-version-of-a-built-in) never applies to your
  function: `OverrideFunction` does that.
- New built-in names ship only in minor releases, listed in the changelog under "New function names". If one is a name
  you already use, yours keeps shadowing it for the types it accepts.

## Function sets

A library built on PropertySelectors may have functions that mean something only in its own pipeline, such as
QueryShaper's in-memory functions, which run after the rows are read. In the main registry they'd be global: listed by
`FunctionCatalog`, offered by completion, parsed in every selector. A **function set** keeps them apart:

```csharp
public interface IAcmeReportFunction;            // the key: an interface the library defines

var set = SelectorRegistry.Set<IAcmeReportFunction>();  // created on first use, the same instance afterwards
set.Register("Rank", rankTable, new FunctionOptions { HandlesNull = true });
set.RegisterAssembly(typeof(AcmeReports).Assembly);     // only types that implement IAcmeReportFunction

var column = policy.Parse<Sale>("Amount|Rank()", SelectorNames.Empty, set);  // the set is on for this call
var next   = policy.CompleteWith<Sale>("Amount|", set);                      // plain and set functions
```

- **Turned on per call.** Only `policy.Parse<T>(text, names, sets)` and `policy.CompleteWith<T>(prefix, sets)` see a
  set. Elsewhere its function can't be used: "'Rank' can't be used here." A set's `Hint` adds the reason:
  "'Rank' can't be used here. It only ranks rows after they're read."
- **The key marks types.** `set.RegisterAssembly` takes only the `[SelectorToken]` types that implement the key, and
  `SelectorRegistry.RegisterAssembly` skips them. The key must be an interface.
- **Names.** A set's function may take a built-in's name, and shadows it where the set is on. Two sets may share a
  name, but turning both on in one call throws.
- **Completion** lists every function valid there; each `FunctionMatch.Set` says where it comes from (`null` for the
  main registry).
- Null handling is read when the text is parsed and kept on the selector, so building the expression later, outside
  the call, behaves the same.

## Keep it safe

A function in the main registry, or in the policy a client's selectors are parsed under, can be used by any selector a
client sends. Add only functions that are safe on
untrusted text, keep costly ones in a set, or hide them with a [policy rule](selector-policies.md#functions-and-operators)
where clients shouldn't reach them.
