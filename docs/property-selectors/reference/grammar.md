# Grammar reference

This page specifies the selector language, **grammar 1.0**, first shipped in PropertySelectors `0.12.0-preview`. Both forms,
`PropertySelector<T>` and the non-generic `PropertySelector`, follow it.

What the grammar promises across versions: for any selector that parses, whether it parses, its value, its declared and
built types, its `ToString()` round trip and the type and position of its errors are contract. New overloads, and new
meanings for text that's rejected today, are additive. A new built-in function name ships only in a minor release and
is listed in the changelog.

The functions themselves are listed in the [functions reference](functions.md), and what they mean in the
[function notes](function-notes.md).

- [Syntax](#syntax)
- [Which rule applies](#which-rule-applies)
- [Precedence and associativity](#precedence-and-associativity)
- [Whitespace](#whitespace)
- [Constructs](#constructs)
- [Names](#names)
- [Reserved characters](#reserved-characters)
- [Functions and arguments](#functions-and-arguments)
- [Piped and static forms](#piped-and-static-forms)
- [Numbers](#numbers)
- [Conditions](#conditions)
- [Conditional values: `If` and `Switch`](#conditional-values-if-and-switch)
- [`Coalesce`: a default for null](#coalesce-a-default-for-null)
- [Casts](#casts)
- [Back to text: `ToString()`](#back-to-text-tostring)

## Syntax

In EBNF, with the whitespace rules [below](#whitespace). A selector is read in this order: an exact number literal
first, then an expression (arithmetic or a condition), then a chain (see [Which rule applies](#which-rule-applies)).

```ebnf
selector   = empty | number | expression | chain ;
empty      = "" ;                                   (* the root itself *)

chain      = part , { "|" , step } ;
part       = function | literal | reference | path ;
step       = function | path ;                      (* a literal or a reference can't follow "|" *)
reference  = ":" , identifier ;                     (* a name the caller supplies; no whitespace after ":" *)
path       = name , { "." , name } ;
name       = [ "@" ] , identifier ;                 (* matched exactly against a public instance property *)
identifier = ( letter | "_" ) , { letter | digit | "_" | mark | connector | format } ;
                                                    (* a C# identifier; Unicode letters count *)
function   = identifier , "(" , [ argument , { "," , argument } ] , ")" ;
                                                    (* no whitespace between the name and "(" *)
argument   = selector - empty ;                     (* resolved against the scope root *)

literal    = number | boolean | string ;
number     = [ "-" ] , digits , [ "." , digits ] , [ ( "e" | "E" ) , [ "+" | "-" ] , digits ] ,
             [ "L" | "l" | "m" | "M" ] ;
digits     = digit , { digit } ;
boolean    = "true" | "false" ;                     (* any case *)
string     = '"' , { character - '"' | '""' } , '"' ;

expression = or ;
or         = and , { "||" , and } ;
and        = equality , { "&&" , equality } ;
equality   = relational , [ ( "==" | "!=" ) , relational ] ;   (* not chained: a == b == c is rejected *)
relational = sum , [ ( "<" | ">" | "<=" | ">=" ) , sum ] ;  (* not chained: a < b < c is rejected *)
sum        = product , { ( "+" | "-" ) , product } ;
product    = unary , { ( "*" | "/" ) , unary } ;
unary      = ( "-" | "!" ) , unary | primary ;
primary    = group , { "|" , step } | operand ;
group      = "(" , or , ")" ;
operand    = chain | "null" ;                       (* no operator outside quotes and parentheses; "null" only
                                                       as an operand of "==" or "!=" *)
```

`||` is always OR, and a lone `|` is the pipe, as C# reads `|` and `||`. `| |` with a space is an empty step.

A function and a path both start with an identifier; the `(` right after it is what makes it a function. So the
parentheses are required even with no arguments: `Phones|First()` is the function, `Phones|First` is a property
named `First`. Date and time literals are functions (`DateTime("…")`), so they need no rule of their own.

## Which rule applies

1. **A selector that is exactly a number literal is that literal**, so `-3` and `1e-3` aren't arithmetic.
2. **A selector is an expression** (arithmetic or a condition) when it has a `+`, `-`, `*`, `/`, `<`, `>`, `=`, `!`,
   `&` or `||` outside quoted strings and parentheses, or when it starts with `(`. `AddDays(Created, -3)` isn't
   arithmetic: the `-` is inside parentheses.
3. **Otherwise it's a chain**, split at every `|` outside quoted strings and parentheses. Each part is, in order:
   a **function** if it's an identifier directly followed by `(` (an unregistered name is "Unknown function", never
   a property); a **reference** if it starts with `:` (see
   [names the caller supplies](../guides/names-and-members.md)); a **literal** if it's a whole string, boolean or
   number literal; otherwise a **path**. A leading `@` on a name makes it a path segment even when it reads as a
   literal (`@True`).
4. **A literal can only start a chain.** After `|` it's rejected, because it would discard the value before it:
   `Age|5` and `Name|"x"` are "A literal can't follow '|': it would discard the value before it." At the head it can be
   piped as usual (`5|Sqrt()`, `"ab"|Length`), and a property named like a literal is reached with `@`
   (`Inner|@True`). A reference follows the same rule: `Age|:total` is "A name can't follow '|': it would discard the
   value before it."
5. **A group can only start a selector.** `(Age + 1)|Round()` is allowed; `Age|(Age + 1)` is rejected.

## Precedence and associativity

| Binds | Construct | Notes |
|---|---|---|
| tightest | `.` | member access inside one path |
| | `\|` | `A + B\|Round()` is `A + (B\|Round())`; `-Age\|Sqrt()` is `-(sqrt(Age))` |
| | unary `-` `!` | `--3` is `3`; `!A && B` is `(!A) && B` |
| | `*` `/` | left-associative |
| | `+` `-` | left-associative: `Amount - 3 - 2` is `(Amount - 3) - 2` |
| | `<` `>` `<=` `>=` | not chained |
| | `==` `!=` | not chained; a comparison inside a comparison needs parentheses: `(A < 1) == B` |
| | `&&` | left-associative |
| loosest | `\|\|` | left-associative: `A \|\| B && C` is `A \|\| (B && C)` |

A `-` directly before a number, where an operand is expected, is part of the number: `2 * -3` and `- 3` hold the
literal `-3`. Anywhere else, a `-` where an operand is expected is negation.

## Whitespace

Allowed, and ignored, at both ends of a selector, around `|`, around operators, around `,` and inside a group's or a
function's parentheses. Not allowed inside a name or a number, or between a function's name and its `(`:
`Greatest (Age, 1)` is "No space is allowed between a function and its '(': write 'Greatest('." A selector made only of
whitespace is rejected (it's an empty part), while the empty string is the root itself.

## Constructs

| Construct | Form | Example |
|---|---|---|
| Property path | `Name(.Name)*`. Any public instance property works, including properties of value types, so date parts are plain paths. Fields aren't members, so a `ValueTuple`'s `Item1` or a struct's public field can't be selected. On a nullable struct, a member that `Nullable<T>` doesn't have is read from `T` and the result is lifted: `Deleted.Year` is `int?`, null when `Deleted` is. `Value` and `HasValue` keep their usual meaning. Over a collection, a path projects: `Phones.Number` is `IEnumerable<string>`. | `Address.City`, `Created.Year`, `Deleted.Year` |
| Pipe / chain | `part\|part\|…`. A pipe separates two selectors; each part applies to the previous result, resolved against its type as if that type were the root. A function, and a property after a function, go after a pipe. See [dot and pipe](../concepts/how-selectors-resolve.md#dot-and-pipe). | `Phones.Id\|Sum()`, `Phones\|First()\|Number`, `Created\|AddDays(3)\|Year` |
| Function | `Name(arg, …)`, or `Name()` with no arguments. Arguments are selectors themselves. A function gets its subject from the pipe or from its first argument; see [piped and static forms](#piped-and-static-forms). | `Substring(0, 3)`, `Price\|Round(2)`, `UtcNow()` |
| Number literal | Read with the invariant culture. An integer is `int`, or `long` if it doesn't fit. A `.` or an exponent makes it `double`. The suffix `L` gives `long` and `m` gives `decimal`. A minus sign in front of a number is part of it. A number that doesn't fit its type is rejected. Next to another value, a literal takes that value's type: see [numbers](#numbers). | `55`, `-3`, `1.5`, `1e-3`, `5L`, `9.99m` |
| Boolean literal | `true` / `false`, in any case. A property with one of these names is written `@True`. | `true` |
| String literal | `"quoted string"`. Everything between the quotes is text, including `\| + - * / ( ) , $ :`. Write a `"` inside as `""`. | `"Hi"`, `"n/a"`, `"say ""hi"""` |
| Date/time literal | A constructor function taking one quoted string, read with the invariant culture and checked when the selector is parsed. A date-time keeps its kind (a trailing `Z` stays UTC); on PostgreSQL write it with `Z`, since Npgsql only writes a UTC `DateTime` to a `timestamp with time zone`. A `DateTimeOffset` needs `Z` or an offset, and keeps the offset. | `DateTime("2025-01-31T08:30:00")`, `DateTimeOffset("2025-01-31T08:30:00+02:00")`, `DateOnly("2025-01-31")`, `TimeOnly("08:30")` |
| Arithmetic | `+ - * /`, unary `-`, parentheses. Operands are paths, literals, functions or chains; `\|` binds tighter than every operator. Any operand can be piped, a literal too (`Age + 2\|Pow(3)`). A parenthesized group can start a chain. A function's `(` is never a group: `Round(Price) * 2` multiplies the function's result. Operands must be numeric; dates go through the date functions. Types: see [numbers](#numbers). | `Amount - 3 - 2`, `(Age + 1)\|Round()` |
| Condition | Comparisons and logic, giving a `bool`. See [conditions](#conditions). | `Price > Cost && !IsArchived` |
| Reference | `:name`, a value the caller supplies when it parses. See [names the caller supplies](../guides/names-and-members.md). | `Quantity / :total * 100` |

`SelectorLiteral.Format(value)` writes any literal from a .NET value (`int`, `long`, `double`, `float`, `decimal`,
`bool`, `string`, `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly`). Use it instead of building literal text by
hand. Values typed by end users should travel as filter values (QueryShaper's `ConditionNode.Value`), not inside
selector text.

Every built-in function name is a constant on `SelectorDefaults` (`SelectorDefaults.ElementFirst` is `"First"`).

## Names

A path is checked when the selector is parsed, in both forms, before any property is looked up:

- Each name is an `identifier`, optionally escaped with `@`. Anything else is rejected at the character: `Age#` is
  "Unexpected character '#' in a property name.", `Inner . Value` is "A property name can't contain whitespace.",
  `@Age()` is "'(' can't follow a property name: an escaped name is never a function.", and `Inner.1st` is "A
  property name can't start with a digit."
- An empty name (`.Age`, `Inner.`, `Age..Age`) is "Empty property name: '.' must sit between two names."
- A part that starts like a number but isn't one is a malformed number, not a name: `1.` and `.5` are "'1.' isn't a
  valid number. A '.' needs a digit on both sides ('0.5', '1.0').", and `0x10` or `1_000` are "'0x10' isn't a valid
  number."

**Case.** Property names are case-sensitive in both forms: `age` doesn't find `Age`, and two properties that differ
only by case (`Code`, `code`) are two properties. A name that matches a public property except for case says so:
"Property 'age' was not found on type 'Item'. Property names are case-sensitive: 'Age'." Only public instance
properties are members; a property hidden with `new` resolves to the most derived one.

**Escaping a name.** A leading `@` makes a segment a property name, never a literal or a function, as with C#
verbatim identifiers. It's needed only for a property named like a boolean literal (`True`, `false`); on any other
name it changes nothing (`@Age` is `Age`). A property and a function can share a name without an escape, since only
the function has `(`. `@` works on any segment and anywhere a property can appear: `@True`, `Inner.@True`,
`Inner|@True`, `@True + 1`, `Greatest(@True, 1)`. `ToString()` keeps it. A `@` with no name after it (`@`, `@@True`,
`Inner.@`) is "'@' must be followed by a property name."

## Reserved characters

`$` and `:` are reserved outside quoted strings. An unquoted one is a `SelectorParseException`:

- `:`, except where it starts a reference: directly followed by a letter or `_`, at the start of the selector or after
  `(`, `,`, `|` or an operator. Anywhere else (`Age:a`, `First():a`, `: 1`, `:1`) it's "':' is reserved; write it
  inside a quoted string to use it as text."
- `$`, kept free for a later use: "'$' is reserved; write it inside a quoted string to use it as text."

Inside quotes both are ordinary text (`"a:b"`, `"$5"`, `TimeOnly("08:30")`).

## Functions and arguments

- A function is its name directly followed by `(`, and the **last** `)` of the part closes the arguments. Nothing
  but whitespace may follow it: `Greatest(Age, 1)x` is "Unexpected 'x' after the closing ')'".
- `()` is required, also when there are no arguments: `Items|Count()`. A function that takes no arguments and gets
  some is "First takes no arguments."; one that needs arguments and gets none is "Substring needs arguments."
- Arguments are split at `,` outside quoted strings and parentheses. An empty argument (`f(a,,b)`) is rejected.
- Each argument is a full selector, resolved against the **scope root**, except for the ordering functions and the
  aggregates with an argument, whose arguments resolve against the collection's element. See
  [argument scope](../concepts/how-selectors-resolve.md#argument-scope).
- **A function follows `|`, never `.`.** `Reviews.First()` is "A function can't follow '.'. Write it after a pipe:
  'Reviews|First()'.", and `First().Number` is "A member can't follow a function with '.'. Write it after a pipe:
  'First()|Number'."
- **Function names are case-sensitive.** A name that matches a registered one except for case says so: "Unknown
  function 'first'. Function names are case-sensitive: 'First'."
- **A missing `()` is reported with a hint** when the property isn't found and a function with that name exists:
  `Phones|First` on a `List<Phone>` is "Property 'First' was not found on type 'List<Phone>'. To call the function,
  write 'First()'." When the element type has a property with that name, the path projects to it, as in C#.
- **A property written as a call** is "Unknown function", with a hint when a property of that name exists: `Age()` is
  "Unknown function 'Age'. 'Age' is a property: write it without '()'."
- **An app's function may share a built-in's name.** It's used for the piped types its overloads accept, and the
  built-in keeps the rest. See [custom functions](../guides/custom-functions.md#a-built-ins-name).

## Piped and static forms

A function gets the value it works on, its *subject*, in one of two ways:

- **Piped:** the subject is the value before the `|`. `Name|Trim()`, `Price|Round(2)`.
- **Static:** the subject is the first argument, and the function starts the chain. `Round(Price, 2)`.

**The rule: the piped value is the first argument.** `Price|Round(2)` and `Round(Price, 2)` build the same
expression. To turn one into the other, move the first argument in front of the `|`. The [functions
reference](functions.md) gives each function's forms:

| Forms | Functions |
|---|---|
| piped only | the aggregates, `First`, `Last`, `ElementAt`, the orderings, the instance string functions (`ToUpper`, `ToLower`, `Trim…`, `Substring`, `IndexOf`, `Replace`, `Contains`, `StartsWith`, `EndsWith`), `Coalesce`, the casts |
| piped or static | every math function, `Concat`, `Compare`, `IsNullOrEmpty`, `IsNullOrWhiteSpace`, every `Add…` and `Diff…`, `If`, `Switch` |
| static only | `Now`, `UtcNow`, `NowOffset`, `UtcNowOffset`, `Today`, the date and time literals, `Join` |

```csharp
"Created|AddDays(3)"                            // p.Created.AddDays(3)
"Name|Trim()|Concat(\"!\")"                     // string.Concat(p.Name.Trim(), "!")
"Reviews.Stars|Max()|Coalesce(0)|Greatest(3)"
"Price|Round(2) * 3"                            // inside arithmetic
```

- **Don't repeat the subject.** `Inner|Greatest(A, 1)` is `Greatest(Inner, A, 1)`, one argument too many: "…can't be
  called with 2 arguments besides the piped value… The piped value is its first argument, so 'Inner|Greatest(…)' means
  'Greatest(Inner, …)'."
- **Functions without a subject reject the pipe** when parsed: "Now takes no piped value, but 'Created' is piped
  into it. Write it at the start of a chain: 'Now()'." `Join` is static only too, because its first argument is the
  separator: write `Join(", ", Name, Nickname)`.
- A piped function used at the head of a chain gets the root as its subject (`Count()` on a group).
- `ToString()` writes the form that was parsed.

## Numbers

Numbers combine as in C#:

- **Promotion.** `byte`, `sbyte`, `short` and `ushort` operands are promoted to `int` in arithmetic (`Tiny + Tiny` is
  `int`). `int` with `long` gives `long`, an integer with `double` gives `double`, and so on. `uint` with a signed type
  gives `long`, whichever comes first.
- **Refused pairs.** A `decimal` with a `double` or `float` is an error with a hint: "Cast the decimal one:
  'Price|ToDouble()'." So is a `ulong` with a signed type (`Huge|ToLong()`), and `-` on a `ulong`.
- **A literal takes the other value's type.** `Price * 1.1` on a `decimal` is `Price * 1.1m`, `Unsigned + 1` is `uint`,
  and `Count() * 2.5` stays `double`. Only two non-literal values of different families need a cast. A literal that
  doesn't fit the other type (`Price * 1e30`) is an error at the literal. `ToString()` keeps the literal as written.
- **The value functions** (`Coalesce`, `If`, `Switch`, `Greatest`, `Least`) follow the same rules across their values,
  but values of one type keep it (`If(c, Tiny, Tiny)` is `byte`), as C#'s `??`, `?:` and `Math.Max` do.
- **Comparisons** widen both sides to a common type (`Quantity == Views` compares `long`s); a literal adapts as in
  arithmetic (`Amount < 10.504` compares decimals).
- **Integer division** stays as in C# and SQL: `7 / 2` is `3`.
- **Division by zero gives `null`**, in memory and in every database: one zero row gives one empty value, not a
  failed query. So a division's type is nullable (`Price / Quantity` is `decimal?`), unless it divides by a literal
  other than zero (`Quantity / 2` stays `int`). Write `(Price / Quantity)|Coalesce(0)` for a default. It covers `double`
  too, where C# gives `Infinity` or `NaN`: SQL Server and PostgreSQL fail the query there, and JSON can't carry either.

## Conditions

A condition is an expression whose result is `bool`: comparisons `==`, `!=`, `<`, `>`, `<=`, `>=`, logic `&&`, `||` and
unary `!`, mixed freely with arithmetic and groups. It's an ordinary `bool` selector, so it can be piped, passed as an
argument, mapped, ordered and filtered like any other.

```csharp
"Price > Cost"
"Price * 1.21 > Cost + 5"
"Status == \"Active\" && Lines|Count() > 2"
"ShippedAt == null || !IsPaid"
"IsGift|Coalesce(Total > 100)"
```

**Types.** Both operands are checked when the selector is parsed (generic form) or built (non-generic form):

| Operands | Operators | Notes |
|---|---|---|
| numbers | all six comparisons | widened to a common type, see [numbers](#numbers) |
| the same date or time type: `DateTime`, `DateOnly`, `TimeOnly`, `DateTimeOffset`, `TimeSpan` | all six | `CreatedAt == Day` (`DateTime` with `DateOnly`) is rejected |
| the same enum | all six | ordered by the underlying value |
| an enum and a string literal | all six | the literal is a member name, case-sensitive, or comma-separated names for a `[Flags]` enum: `Status == "Active"`. An unknown name, a number in quotes or a bare number is rejected |
| `string`, `bool`, `Guid` | `==`, `!=` | ordering strings is rejected with a hint: "'<' doesn't order strings: write 'Compare(Name, "B") < 0'." |
| anything else | none | an entity is compared with `null` only |

`&&`, `||` and `!` take `bool` operands only.

**Nulls.** A nullable operand compares as in C#: `Rating > 3` is `false` when `Rating` is null, and `==` is true when
both sides are null; EF keeps these semantics in SQL. `null` is a literal in a condition, as an operand of `==` or `!=`
only, against a nullable value or a reference: `ShippedAt == null`, `Customer != null`. `Quantity == null` is
rejected ("'Quantity' is int, which is never null."), and so are `null == null` and `null` with any other operator.
Outside a condition, and as `@null` inside one, `null` is a property name.

**A `bool?` in logic is rejected, with the fix in the message.** A nullable `bool`, including one lifted by
[null propagation](../concepts/null-propagation.md) (`Customer.IsVip` through an optional `Customer`), has no truth
value when it's null, so `IsGift && IsActive` gives "'&&' needs bool operands, and 'IsGift' is bool?. Write 'IsGift ==
true' (null counts as false) or 'IsGift != false' (null counts as true)." The result of a condition is always `bool`.

**Not chained.** `a < b < c` and `a == b == c` are rejected: "Comparisons can't be chained: join them with '&&', as in
'a < b && b < c', or group one in parentheses." A single `=` is "'=' isn't an operator: write '==' to compare.", and a
single `&` is "'&' isn't an operator: write '&&'."

**Literals are parameters.** In a selector with a comparison or a logical operator, each literal that is an operand
(`137` in `Price > 137`, the enum name in `Status == "Active"`) is built as a value EF sends as a query parameter, so
`Price > 137` and `Price > 138` share one compiled query and one database plan. Function arguments keep their constants
(`Round(Price, 2) > 1`: the `2` stays inline, as some databases require), and so do literals in a selector without a
condition and date literals. `null` is a constant. A policy can write the values of some types inline instead; see
[selector policies](../guides/selector-policies.md#values-written-into-the-query).

String equality is ordinal in memory and follows the column's collation in SQL.

## Conditional values: `If` and `Switch`

Two functions pick a value by condition, like SQL's `CASE`. EF translates both to `CASE WHEN … END`.

```csharp
"If(Price < 10, \"Cheap\", Price < 100, \"Mid\", \"Premium\")"  // searched form: the first true condition wins
"If(IsActive, Name, \"-\")"
"IsActive|If(\"Yes\", \"No\")"                                  // the piped value is the first condition
"Status|Switch(\"Open\", 1, \"Pending\", 2, 3)"                 // simple form: the first match equal to the subject wins
"Lines|Sum(If(Returned, 0, Quantity))"                          // a conditional aggregate, read on each line
```

- **`If(condition1, value1, condition2, value2, …, [else])`.** Each condition must be `bool`; a `bool?` is rejected
  with the fix in the message, as in [conditions](#conditions).
- **`Value|Switch(match1, value1, …, [else])`**, or `Switch(Value, match1, value1, …)`. Each match is compared with
  the subject by `==`'s rules: numbers widen, an enum matches a member name in quotes, and a match can be a property or
  a chain. A literal match is a query parameter. A null subject matches nothing and goes to the else, and a collection
  can't be a subject. To match null, write `If(X == null, …)`.
- **The else is optional.** Without one the result is null when nothing matches, as in SQL, and a value type becomes
  nullable: `If(Price > 100, 1)` is `int?`. Add an else, or `|Coalesce(0)`, for a non-nullable result.
- **The values unify like `Coalesce`'s:** numbers follow [numbers](#numbers), other types must match exactly. A
  string with a number, or a collection, is rejected. The result is nullable if any value is nullable or there's no
  else.
- **Errors quote the argument:** "If: condition 2 ('Name') must be a bool, not a string.", "Switch: match 1 ('"Shut"')
  doesn't fit. 'Shut' is not a member of Status. Member names are case-sensitive."
- **Values are function arguments,** so literal values stay constants in the SQL. A condition inside `If` is a
  condition, so its literals are parameters.
- A long `If` is one function with many arguments, so `SelectorLimits.MaxLength` bounds it, not `MaxDepth`.

## `Coalesce`: a default for null

`Coalesce()` takes its first operand from the pipe, and its arguments are the fallbacks in order:

```csharp
PropertySelector<Product> stars   = "Reviews.Stars|Max()|Coalesce(0)";  // p.Reviews.Select(r => (int?)r.Stars).Max() ?? 0  → int
PropertySelector<Product> touched = "DeletedAt|Coalesce(CreatedAt)";     // p.DeletedAt ?? p.CreatedAt                   → DateTime
PropertySelector<Item>    first   = "First|Coalesce(Second, Third, 0)";  // x.First ?? x.Second ?? x.Third ?? 0
```

- Every argument is a selector (a literal, a property, a chain, a function), resolved against the scope root. EF
  translates the result to SQL `COALESCE`.
- Every operand except the last must be able to be null (`Nullable<>` or a reference type). Otherwise the selector is
  rejected, including a non-nullable piped value (`Quantity|Coalesce(0)` on an `int`).
- Types unify like C#'s `??`: numbers follow [numbers](#numbers) (`decimal? ?? 0` is `decimal`, `int? ?? long` is
  `long`), and other types must match exactly (`DateTime?` with `DateTime`, an enum with the same enum). The result is
  nullable only if the last operand is.
- Collections can't be coalesced, and the function needs a piped value: `Coalesce(a, 0)` at the head of a chain is
  rejected.
- A quoted default can hold any character (`Nickname|Coalesce("n/a")`), and a date default is a date literal
  (`DeletedAt|Coalesce(DateTime("2024-01-01"))`).

## Casts

The casts convert the piped value to another type, translated by the database. They're piped only:
`Quantity|ToDecimal()`, `Price|ToInt()`.

| Cast | Takes | Gives |
|---|---|---|
| `ToInt()` | any number | `int`; a `double`, `float` or `decimal` is truncated (`2.7` and `-2.7` give 2 and -2) |
| `ToLong()` | any number | `long`, truncated as `ToInt()` |
| `ToDouble()` | any number | `double` |
| `ToDecimal()` | an integer | `decimal` |
| `ToText()` | an integer, a `decimal` or a `bool` | `string` |
| `ToDateOnly()` | a `DateTime` | `DateOnly`, its date; for a `DateTimeOffset`, write `CreatedAt.Date\|ToDateOnly()` |

- **Truncated,** as C#'s cast, in memory and through each database's preset (PostgreSQL's cast rounds, so its preset
  truncates first).
- **Out of range is an error,** never a wrapped value: a database error, or an `OverflowException` in memory (C#'s
  `checked` cast; its default unchecked cast would give a wrong number).
- `ToText()` on a `decimal` keeps the scale the database stores: `"10.50"` from a SQL Server `decimal(18, 2)` column,
  `"10.5"` from SQLite. A `bool` gives `"True"` or `"False"` everywhere.
- What isn't offered, and why, is in the [function notes](function-notes.md#casts).

## Back to text: `ToString()`

`ToString()` returns selector text that parses back to an equivalent selector, in either form. Both forms give the
same text. The text is normalized, not echoed:

- Function arguments are separated by `, `.
- Arithmetic and conditions get one space around each operator and only the parentheses their structure needs:
  `(A * B) + C` becomes `A * B + C`, `A - (B - C)` keeps its parentheses, and `Quantity>1&&(A||B)` becomes
  `Quantity > 1 && (A || B)`.
- Literals are written the way `SelectorLiteral.Format` writes them: `42`, `-3`, `5L`, `9.99m`, `true`,
  `"say ""hi"""`. A double always has a `.` or an exponent (`2.0`, `1E+20`), so it reads back as a double.
- Date literals keep the text they were written with (`DateOnly("2025-01-31")`).
- A function keeps the form it was written in: `Price|Round(2)` stays piped, `Round(Price, 2)` stays static.
- `.` and `|` stay as written: `Address|City` and `Address.City` are different text, even where they build the same
  expression.
