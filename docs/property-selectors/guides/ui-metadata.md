# Metadata for UIs

A UI that lets people write selectors (a column picker, a report builder, a formula box) needs to know what can be
written. PropertySelectors answers from the same rules the parser uses, under the same [policy](selector-policies.md),
so what's offered always parses:

- [`MemberExplorer<T>`](#the-member-tree): the tree of members a path can reach, for pickers.
- [`FunctionCatalog`](#functions) and [`OperatorCatalog`](#operators): what can follow a value of a given type.
- [`policy.Complete<T>(text)`](#completing-a-selector-as-its-typed): what can follow the text typed so far.

They're in the `Steverzag.PropertySelectors.Metadata` namespace.

## The member tree

```csharp
MemberTree tree = new MemberExplorer<Person>().Explore(maxDepth: 4, policy);
```

- Each node has its `Name`, its `Path` (the selector text, `""` for the root, with `@` added to a name that reads as a
  literal, such as `Phones.@True`) and its `Type`, which is the type that path declares: `Deleted.Year` is `int?` and
  `Phones.Number` is `IEnumerable<string>`. Its children are in `Members`.
- Under a collection the children are the element's properties (`Phones.Number`), never the collection's own
  (`Count`, `Capacity`). Under a nullable value they're the underlying type's (`Deleted.Year`, not `HasValue`).
  Indexers and fields aren't listed.
- A node whose type is a collection has `IsCollection` and its `ElementType`, which is where aggregates apply.
- A type already on the way down from the root ends as a leaf, so `Friends` on a `Person` is listed without children.
- `TypeName` and `ElementTypeName` give C#-style names (`int?`, `List<Phone>`) for a UI or a DTO;
  `TypeDisplay.Name(type)` formats any other type the same way.
- A member the policy hides isn't listed, nor anything behind it. Members the policy adds
  ([`WithMembers`](names-and-members.md#members)) are.

## Functions

`FunctionCatalog` reads the registry, so it includes functions registered from your assemblies:

- `FunctionCatalog.All` lists every registered function, ordered by name. `Find(name)` returns one, or `null`. Each
  `FunctionDescriptor` has the `Name`, the `Category`, the piped form (`Piped`, `PipedHint`), the argument scope
  (`Arguments`), which forms exist (`HasGenericForm`, `HasNonGenericForm`), the `Signatures`, `HandlesNull` and
  `IsBuiltIn`. The [functions reference](../reference/functions.md) is generated from it.
- `FunctionCatalog.After(type, policy)` answers "what can follow a value of this type with `|`?" under a policy. It
  returns one `FunctionMatch` per overload that accepts the type. A match carries the arguments still to write
  (`Parameters` and `Rest`, without the piped one), the `ResultType` (with `ResultTypeName`), and the `Text` to write
  after the `|`: `Round()` when nothing is left to write, `Round(` when arguments follow. The result type is `null`
  when it depends on an argument, as for `Greatest`. Functions that reject the pipe (`Now`, `Join`) are never listed.
  `After(type)` without a policy lists the whole grammar.

```csharp
FunctionCatalog.After(typeof(decimal), policy);                 // Round() → decimal, Round(an integer) → decimal, Greatest(a number) → ?, …
FunctionCatalog.After(typeof(List<int>), policy);               // Sum() → int, Average() → double?, First() → int, OrderBy(…), …
FunctionCatalog.After(typeof(IOrderedEnumerable<int>), policy); // … and ThenBy(…), ThenByDescending(…)
```

A UI combines the two: pick a node from the tree, ask `After(node.Type, policy)`, and repeat with the result type. To
offer values for an argument, filter the properties with `match.Parameters[i].Accepts(propertyType)`. A literal-only
argument (`IsLiteral`, as `ElementAt`'s index) accepts no type: the UI asks for a value instead.

With valid arguments, a match parses and declares the result type it reports.

## Operators

`OperatorCatalog.After(type, policy)` lists the binary operators that can follow a value of that type, each an
`OperatorMatch` with its `Text` and `Kind` (`Arithmetic`, `Comparison`, `Logical`):

```csharp
OperatorCatalog.After(typeof(decimal), policy);   // + - * /  == != < > <= >=
OperatorCatalog.After(typeof(string), policy);    // == !=
```

## Completing a selector as it's typed

The tree starts at the root and `After` knows only a type, so neither says what follows a function whose result is an
object (`Reviews|First()|`). `policy.Complete<T>(text)` answers that for any text typed so far. It answers one step:
what can be written next.

```csharp
var next = policy.Complete<Product>("Reviews|First()|St");
// next.Prefix    "Reviews|First()"   (parsed under the policy)
// next.Separator SelectorSeparator.Pipe
// next.Partial   "St"                (not used to narrow: match it against Members[i].Name in the UI)
// next.ChainType ProductReview
// next.Members   Stars (MemberType int, ChainType int), Customer, CreatedAt, …
// next.Functions Coalesce, …         (FunctionMatch, as After returns them; Text "Coalesce(")

policy.Complete<Product>("Reviews.");  // Stars: MemberType int, ChainType IEnumerable<int>, IsCollection; no functions
policy.Complete<Product>("");          // the root's members (and Count(), Sum(… when the root is a collection)
```

- The text is split at its last `|` or `.` outside parentheses and string literals. After `|` come members and
  functions, after `.` members only, and with no separator the root's members.
- The half-typed word comes back as `Partial`. The library doesn't narrow the lists by it: the UI matches it against
  the names and replaces it with the chosen `Text`.
- The chain's type comes from parsing the prefix, so it's known even when a function's catalog `ResultType` is `null`:
  after `Deleted|Coalesce(Created)|` the members of `DateTime` follow.
- A member is listed only when the prefix with it parses under the policy, so a rule that depends on the source
  (`MemberContext.Source`) gives the same answer as a request. `Text` is what to write (`@True` for a name that reads as
  a literal); `MemberType` is the property's own type, `ChainType` the type of the whole chain with it. A function's
  `Text` is `Name()` or `Name(`, so a UI inserts it as is.
- A prefix that doesn't parse throws `SelectorParseException`; a hidden member in it reads as "not found".
- **Inside arguments, arithmetic and groups,** the selector being completed is the one the text ends in: the current
  argument (after the last `(` or `,`) or operand (after the last operator).
  - An operand, or a group's content, is read against the root.
  - An argument is read against the function's [argument scope](../concepts/how-selectors-resolve.md#argument-scope):
    the root for most functions, the elements of the piped collection for the orderings and aggregates.
  - `Argument` names the innermost function: its descriptor, the argument's `Index` as written, the `ScopeType`, and
    the `Constraints` at that position (the piped value counted).
  - Where only a literal fits (`Reviews|ElementAt(`), or the scope isn't known (`Price|Sum(`), nothing is offered.

  ```csharp
  var next = policy.Complete<Product>("Reviews|OrderByDescending(Cre");
  // next.Partial "Cre"; next.Members Stars, CreatedAt, …;
  // next.Argument.Function.Name "OrderByDescending", Index 0, ScopeType ProductReview
  policy.Complete<Product>("Reviews|Sum(Stars * Cr");   // the review's members again
  policy.Complete<Product>("(Price + 1)|");             // functions after a decimal
  ```
- **Inside a string literal,** `InStringLiteral` is `true`, `Partial` is the text after the quote, and nothing is
  offered; `Argument` still names the function, so a UI can offer a date picker inside `DateTime("`.
- **Operators.** When the text ends with a whole operand whose type is known, `Operators` lists the operators that can
  follow it, adjusted to where the operand sits: after a comparison, no comparison is offered (`Price > 1` offers
  `+ - * /` and `&& ||`); `&&` and `||` are offered once the expression so far is a `bool`; nothing is offered while a
  name is half typed, after an operator, on a collection, or for an operand the policy hides.
- `policy.Complete(Type root, text)` is the same for a root known only at run time. `Complete` never sees a
  [function set](custom-functions.md#function-sets); `CompleteWith<T>(text, sets)` does.
