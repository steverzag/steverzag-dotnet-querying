# Custom functions

A function is a table of overloads registered under a name, an identifier such as `Percent`. Once registered it's
written like a built-in: `Discount|Percent(Total)` or `Percent(Discount, Total)`.

## Register a table

The quickest way is one call at startup:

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

A name belongs to one registration, whatever its signatures, because an overload added to someone else's function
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
// Rounding half away from zero for decimal only; Round on a double is still the built-in.
SelectorRegistry.Register("Round", awayFromZeroTable,
    new FunctionOptions { Piped = PipedForm.FirstArgument, Category = FunctionCategory.Math });
```

- To take the whole name, accept every type: `Target = ArgumentConstraint.Any`, or `Any` as the first argument of a
  `FirstArgument` function.
- In the non-generic form, where the piped type isn't known when parsed, your function is used.
- `FunctionCatalog.All` lists both, yours first; `FunctionDescriptor.IsBuiltIn` tells them apart.
  `FunctionCatalog.After(type)` lists the one that wins for that type and marks yours `ShadowsBuiltIn`.
- A database's [version of a built-in](selector-policies.md#a-databases-version-of-a-built-in) never applies to your
  function.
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

A function in the main registry can be used by any selector a client sends. Register only functions that are safe on
untrusted text, keep costly ones in a set, or hide them with a [policy rule](selector-policies.md#functions-and-operators)
where clients shouldn't reach them.
