# How a selector resolves

A selector is read against a **root type**, the `T` of `PropertySelector<T>`. This page explains what each part of a
selector is read against, and what type it declares.

## Dot and pipe

`.` and `|` mean different things:

- **`.` navigates** inside one path: `Address.City`, `Phones.Number`, `Created.Year`. It's plain member access, with
  projection over collections and lifting over nullable structs, so it always translates.
- **`|` separates two selectors.** The part after it is resolved against the value before it, exactly as it would be
  against a root of that type. You need it wherever the next step isn't a member of the previous one: a function
  (`Phones|Count()`), or a property after a function (`Phones|First()|Number`, `Created|AddDays(3)|Year`).

So `Address|City` builds the same expression as `Address.City`, and the database runs the same SQL. Write `.` for
navigation: it says what it does, and parsing it is a little cheaper. The two differ in two places:

- **On a collection.** At the start of a part after `|`, a collection's own members come first: a property is looked
  up on the value itself, and only if it isn't there, on its elements. Inside a dotted path a collection always
  projects. So `Names|Length` is the array's length, while `Names.Length` is each name's length
  (`IEnumerable<int>`); `Phones|Count` is the list's `Count` property, and `Phones|Count()` the aggregate. On an
  `IGrouping<K, T>`, `Key` is the group's key and `Quantity` projects its rows.
- **In the text.** `ToString()` keeps what you wrote, so the two are different strings to anything that compares them.

`.` before or after a function is rejected, with the piped form in the message: "A member can't follow a function
with '.'. Write it after a pipe: 'First()|Number'."

## Argument scope

The chain moves the subject; **a function's arguments stay on the root.** Each `|` step works on the value before it,
but the arguments are read from the scope root, the type the selector started from. On a `Person`,
`Phones|First()|Id|Least(Id)` is `Math.Min(p.Phones.First().Id, p.Id)`: the subject is the phone's `Id`, the argument
the person's. To use a value from the chain, put it in the chain (`…|Id|Least(5)`). The same holds wherever the chain
starts: `5|Greatest(Age)` is `Math.Max(5, x.Age)`, and `Now()|AddDays(Days)` is `DateTime.Now.AddDays(x.Days)`.

Two kinds of function read their arguments on the **element** of the collection they're piped from, because they build
a lambda over the elements:

- the orderings: `Lines|OrderBy(Weight)` reads `Weight` on a line;
- `Sum`, `Average`, `Min` and `Max` with an argument: `Lines|Sum(Quantity * UnitPrice)` reads both on a line.

Inside such an argument the element is the scope root, so functions nested in it resolve against the element too.

## Declared types

Each selector declares the type of the expression it builds, as `Type`. It's either that exact type or `null` when it
can't be known until the expression is built; it's never a different type.

```csharp
PropertySelector<Order> total = "Lines|Sum(Quantity * UnitPrice)";
total.Type;   // decimal
```

`Type` is the whole chain's type. Each part (the selector itself, then each `ChildSelector` after a `|`) also has a
`PartType`: the type that part alone declares. In `Phones|Count()` the first part's `PartType` is `List<Phone>` and
`Type` is `int`.

In the generic form every type is known when the selector is parsed, function arguments included:
`Greatest(Amount, 5.0)` declares `double`, and an unknown property inside an argument fails then ("Property 'Missing'
was not found on type 'Order'"). Structural errors are reported first: a wrong argument count or a rejected pipe gives
its own message even if an argument also names an unknown property.

## The two forms

- **`PropertySelector<T>`** knows its root type, so it resolves property types, function overloads and arithmetic
  when it parses, and checks members under a [policy](../guides/selector-policies.md). Use it whenever you can.
- **`PropertySelector`**, the non-generic form, is for DTOs and serialization, where `T` isn't known yet. It checks the
  syntax and the function names when it parses, and resolves properties when the expression is built, so an unknown
  property fails then, with the same `SelectorParseException` and message as the generic form. Anything that depends
  on a property's type declares `null`. Convert it with `selector.ToGeneric<T>()`, which reparses the text and gives
  you the types. Only the generic form resolves [names and members the caller supplies](../guides/names-and-members.md).

The non-generic form is also the one for a type known only at run time: build it against an `Expression` parameter of
a `System.Type`, with no reflection to make a generic call. The trade-off is that it's checked when built, not when
parsed, and has no names. Members are checked against a policy only through `policy.Parse<T>()`, in either form: a
plain parse doesn't check them.

Both forms follow the same grammar and give the same `ToString()`.

## Function overloads

A function is a table of overloads. When a selector calls it, the overloads are matched by argument count, then by
what each argument must be. If more than one fits, the one that is no worse for any argument and better for at least
one wins: an exact type beats an implicit conversion (C#'s implicit numeric conversions, or membership of a kind), which
beats "any value". A tie is an error that names the candidates. Resolution happens when the selector is parsed if the
known types settle it, and otherwise when the expression is built. A selector resolved from text exposes the overload
it picked as `Signature`.
