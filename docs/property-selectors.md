# PropertySelectors

**Purpose:** describe *"which value of a `T`"* as a string, and get back a LINQ `Expression` that a
query provider (EF Core, LINQ-to-objects) can translate.

**Use it when** a property, computed value or aggregate is chosen at runtime: sort columns sent
by a UI, saved report definitions, dynamic filters, or mapping configuration. If the selection is
known at compile time, a plain lambda is the better tool.

**Non-goals:**
- Executing queries, filtering, or pagination. Those belong to QueryShaper.
- Being a general-purpose expression language. The grammar stays small and SQL-translatable.

## Quick look

```csharp
PropertySelector<Person> name   = "Name";                               // p => p.Name
PropertySelector<Person> city   = "Address.City";                       // p => p.Address.City
PropertySelector<Person> avgId  = "Phones.Id|Average()";                // p => p.Phones.Select(x => x.Id).Average()
PropertySelector<Person> calc   = "(Salary + 100) * 2";                 // arithmetic
PropertySelector<Person> adult  = "Age >= 18 && Phones|Count() > 0";    // condition: a bool
PropertySelector<Person> pow    = "Pow(2, 2)";                          // function with arguments
PropertySelector<Person> round  = "Salary|Round(2)";                    // piped: Math.Round(p.Salary, 2)
PropertySelector<Person> first  = "Phones|OrderBy(Number)|First()|Number"; // a property after a function
PropertySelector<Person> lit    = "42";                                 // literal value
PropertySelector<Person> since  = "DateOnly(\"2024-01-01\")";           // date literal

Expression body = avgId.PropertyAccess(parameter);
```

## Grammar

This section is the specification of the selector language, **grammar 0.8**, shipped with PropertySelectors `0.11.0-preview`. 0.8 adds the
`DateTimeOffset("…")` literal and the `ToDateOnly()` conversion, both additive; grammar 0.7, shipped with PropertySelectors `0.10.0-preview`, added the
[casts](#casts-toint-totext-and-the-like) (`ToInt()`, `ToText()` and the like, decision 093), additive; grammar 0.6, shipped with `0.7.0-preview` and unchanged in `0.8.0-preview` (whose function
sets are API only) and `0.9.0-preview` (whose [caller-supplied members](#caller-supplied-members) are written like
properties), added [caller-supplied names](#caller-supplied-names-name) (`:total`, decision 083), additive;
grammar 0.5 added [conditions](#conditions) (`==`, `<`, `&&`, `||`, `!`, `null`; decision 079) and
[`If` / `Switch`](#conditional-values-if-and-switch) (decision 080), both additive; grammar 0.4 wrote functions by name with `()` instead of `$FN_` tokens (decision 077); grammar 0.3 changed declared and built types through [null propagation](#null-propagation). What the
grammar promises across versions is set by decision 032: for any selector that parses, whether it parses, its value,
its declared and built types, its `ToString()` round trip and the type and position of its errors are contract; new
overloads and new meanings for text that's rejected today are additive, and a new built-in function name ships in a
minor release (077.8). Both forms (generic and non-generic) follow the same grammar.

### Syntax

In EBNF, with whitespace rules below. A selector is read in this order: an exact number literal first, then
an expression (arithmetic or a condition), then a chain (see "Which rule applies").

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

`||` is always OR, and a lone `|` is the pipe, as C# reads `|` and `||` (decision 079.2). `| |` with a space is an
empty step.

A function and a path both start with an identifier; the `(` right after it is what makes it a function. So the
parentheses are required even with no arguments: `Phones|First()` is the function, `Phones|First` is a property
named `First`. Date and time literals are functions (`DateTime("…")`), so they need no rule of their own.

### Which rule applies

1. **A selector that is exactly a number literal is that literal**, so `-3` and `1e-3` aren't arithmetic.
2. **A selector is an expression** (arithmetic or a condition) when it has a `+`, `-`, `*`, `/`, `<`, `>`, `=`, `!`,
   `&` or `||` outside quoted strings and parentheses, or when it starts with `(`. `AddDays(Created, -3)` isn't
   arithmetic: the `-` is inside parentheses.
3. **Otherwise it's a chain**, split at every `|` outside quoted strings and parentheses. Each part is, in order:
   a **function** if it's an identifier directly followed by `(` (an unregistered name is "Unknown function", never
   a property); a **reference** if it starts with `:` (see [Caller-supplied names](#caller-supplied-names-name));
   a **literal** if it's a whole string, boolean or number literal; otherwise a **path**. A leading `@`
   on a name makes it a path segment even when it reads as a literal (`@True`) or is followed by `(` (rejected, see
   [Names](#names)).
4. **A literal can only start a chain** (decision 033). After `|` it's rejected, because it would discard the value
   before it: `Age|5` and `Name|"x"` are "A literal can't follow '|': it would discard the value before it.",
   positioned at the literal. At the head it can be piped as usual (`5|Sqrt()`, `"ab"|Length`), and a property
   named like a literal is reached with `@` (`Inner|@True`). A reference follows the same rule: `Age|:total` is "A
   name can't follow '|': it would discard the value before it."
5. **A group can only start a selector.** `(Age + 1)|Round()` is allowed; `Age|(Age + 1)` is rejected.

### Precedence and associativity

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

### Whitespace

Allowed, and ignored, at both ends of a selector, around `|`, around operators, around `,` and inside a group's or a
function's parentheses. Not allowed inside a name or a number, or between a function's name and its `(`:
`Greatest (Age, 1)` is "No space is allowed between a function and its '(': write 'Greatest('.", at the space, also
inside arithmetic and arguments. A selector made only of whitespace is rejected (it's an empty part), while the empty
string is the root itself.

### Functions and arguments

- A function is its name directly followed by `(`, and the **last** `)` of the part closes the arguments. Nothing
  but whitespace may follow it: `Greatest(Age, 1)x` is "Unexpected 'x' after the closing ')'"; `First().Number` is
  "A member can't follow a function with '.'" (use `|`).
- `()` is required, also when there are no arguments: `Items|Count()`. A function that takes no arguments and gets
  some is "First takes no arguments."; one that needs arguments and gets none is "Substring needs arguments."
- Arguments are split at `,` outside quoted strings and parentheses. An empty argument (`f(a,,b)`) is rejected.
- Each argument is a full selector, resolved against the scope root (decision 031), except the ordering and
  aggregate functions, whose arguments resolve against the collection's element. The piped value is the first
  argument (decision 016): `Price|Round(2)` ≡ `Round(Price, 2)`.
- **A function follows `|`, never `.`.** `Reviews.First()` is "A function can't follow '.'. Write it after a pipe:
  'Reviews|First()'.", positioned at the function's name. `.` is only for navigation inside a path.
- **Function names are case-sensitive**, like property names. A name that matches a registered one except for case
  says so: "Unknown function 'first'. Function names are case-sensitive: 'First'."
- **A missing `()` is reported with a hint** when the property isn't found and a function with that name exists:
  `Phones|First` on a `List<Phone>` is "Property 'First' was not found on type 'List<Phone>'. To call the function,
  write 'First()'." When the element type has a property with that name, the path projects to it, as in C#; that
  case can't be told from a forgotten `()`.
- **A property written as a call** is "Unknown function", with a hint when a property of that name exists:
  `Age()` is "Unknown function 'Age'. 'Age' is a property: write it without '()'."

### Size and depth

A selector longer than `SelectorLimits.MaxLength` (default 2,000 characters) or deeper than `SelectorLimits.MaxDepth`
(default 32) is rejected before it's built; see [Limits](#limits).

### Names

A path is checked when the selector is parsed, in both forms, before any property is looked up:
- Each name is an `identifier` (above), optionally escaped with `@`. Anything else is rejected at the character:
  `Age#` is "Unexpected character '#' in a property name.", `Inner . Value` is "A property name can't contain
  whitespace.", `@Age()` is "'(' can't follow a property name: an escaped name is never a function.", and
  `Inner.1st` is "A property name can't start with a digit."
- An empty name (`.Age`, `Inner.`, `Age..Age`) is "Empty property name: '.' must sit between two names."
- A part that starts like a number but isn't one is a malformed number, not a name: `1.` and `.5` are "'1.' isn't a
  valid number. A '.' needs a digit on both sides ('0.5', '1.0').", `1e` names the missing exponent digits, and
  `0x10` or `1_000` are "'0x10' isn't a valid number."

### Constructs

| Construct | Form | Example |
|---|---|---|
| Property path | `Name(.Name)*`. Any public instance property works, including properties of value types, so date parts are plain paths. Fields are not members, in either form, so a `ValueTuple`'s `Item1` or a struct's public field can't be selected. On a nullable struct, a member that `Nullable<T>` doesn't have is read from `T` and the result is lifted to nullable: `Deleted.Year` is `int?`, and it's null when `Deleted` is (it builds `x.Deleted == null ? null : (int?)x.Deleted.Value.Year`). `Value` and `HasValue` keep their usual meaning. Through a nullable navigation (`Category? Parent`), a value is lifted the same way: `Category.Parent.Id` is `int?` (see [Null propagation](#null-propagation)). | `Address.City`, `Created.Year`, `Deleted.Year` |
| Pipe / chain | `part\|part\|…`. A pipe separates two selectors. Each part applies to the previous result: it's resolved against the piped value's type exactly as if that type were the root. A function, and a property after a function, go after a pipe, because `.` is only for navigation inside a path. See [Dot and pipe](#dot-and-pipe). | `Phones.Id\|Sum()`, `Phones\|First()\|Number`, `Created\|AddDays(3)\|Year` |
| Function | `Name(arg, …)`, or `Name()` with no arguments. The parentheses are what make it a function. Arguments are selectors themselves, resolved against the scope root. A function gets its subject from the pipe or from its first argument; see [Piped and static forms](#piped-and-static-forms). | `Substring(0, 3)`, `Price\|Round(2)`, `UtcNow()` |
| Number literal | Read with the invariant culture on every machine (decision 017). An integer is `int`, or `long` if it doesn't fit. A `.` or an exponent makes it `double`. The suffix `L` gives `long` and `m` gives `decimal`. A minus sign in front of a number is part of it. A number that doesn't fit its type is rejected. | `55`, `-3`, `1.5`, `1e-3`, `5L`, `9.99m` |
| Boolean literal | `true` / `false`, in any case. A property with one of these names is written with the `@` escape (`@True`). | `true` |
| String literal | `"quoted string"`. Everything between the quotes is text, including `\| + - * / ( ) , $ :`. Write a `"` inside as `""`. | `"Hi"`, `"n/a"`, `"say ""hi"""` |
| Date/time literal | A constructor function taking one quoted string, read with the invariant culture and checked when the selector is parsed. A date-time keeps its kind (a trailing `Z` stays UTC). On PostgreSQL write a date-time with `Z`: Npgsql only writes a UTC `DateTime` as a `timestamp with time zone`, so one without it fails when the query runs (`ArgumentException`), in a filter too. A `DateTimeOffset` needs `Z` or an offset, and keeps the offset. | `DateTime("2025-01-31T08:30:00")`, `DateTimeOffset("2025-01-31T08:30:00+02:00")`, `DateOnly("2025-01-31")`, `TimeOnly("08:30")` |
| Arithmetic | `+ - * /`, unary `-`, parentheses. Operands are paths, literals, functions or chains, and `\|` binds tighter than every operator (`A + B\|Round()` is `A + (B\|Round())`), unary `-` included (`-4\|Sqrt()` is `-(sqrt(4))`). Any operand can be piped, a literal too (`Age + 2\|Pow(3)`, `Age + "ab"\|Length`), and whitespace is allowed around `\|`. A parenthesized group can start a chain (decision 026), and a selector wrapped entirely in parentheses is arithmetic too. A function's `(` is never a group: `Round(Price) * 2` multiplies the function's result. Operands must be numeric; dates and durations go through the date functions (decision 027). Both operands are widened to their common type, which is the result type (`Quantity + 1` → `int`, `Price * 3` → `decimal`, nullable if either operand is). | `Amount - 3 - 2`, `(Age + 1)\|Round()` |

**Reserved characters.** `$` and `:` are reserved outside quoted strings. An unquoted one anywhere, in either form,
is a `SelectorParseException`:
- `:` (decision 031), except where it starts a [reference](#caller-supplied-names-name): directly followed by a
  letter or `_`, and at the start of the selector or after `(`, `,`, `|` or an operator (whitespace between is
  allowed). Anywhere else, such as after a name or a `)` (`Age:a`, `First():a`, kept for naming a chain value later),
  or before a space or a digit (`: 1`, `:1`), it's "':' is reserved; write it inside a quoted string to use it as
  text."
- `$` (decision 077.4), kept free for a later use: "'$' is reserved; write it inside a quoted string to use it as
  text." Text in the grammar 0.3 form (`$FN_ELM_FIRST`) gets the same error at its `$`; the migration hint it had
  until PropertySelectors `0.11.0-preview` was removed (decision 095).

Inside quotes both are ordinary text (`"a:b"`, `"$5"`, `TimeOnly("08:30")`).

**Function names.** A part that's an identifier directly followed by `(` is always a function (decision 077.1),
never a property lookup. If no function is registered under that name, it's "Unknown function '…'", in either form
and wherever the part appears (head of a chain, after `|`, in arithmetic, as an argument). Names are case-sensitive
(above). A name belongs to one registration, whatever its signatures; see
[Extending: custom functions](#extending-custom-functions).

**Case.** Property names are case-sensitive in both forms (decision 030.2): `age` doesn't find `Age`, and two
properties that differ only by case (`Code`, `code`) are two properties. A name that matches a public property
except for case says so: "Property 'age' was not found on type 'Item'. Property names are case-sensitive: 'Age'."
Only public instance properties are members; a property hidden with `new` resolves to the most derived one.

**Escaping a name.** A leading `@` on a name segment makes it a property name, never a literal or a function
(decision 030.4), as with C# verbatim identifiers. It's needed only for a property named like a boolean literal
(`True`, `false`), which would otherwise be read as `true`/`false`; on any other name it's allowed and changes nothing
(`@Age` ≡ `Age`). A property and a function can share a name without an escape, since only the function has `(`. `@`
works on any segment and anywhere a property can appear: `@True`, `Inner.@True`, `Inner|@True`, `@True + 1`,
`Greatest(@True, 1)`. `ToString()` keeps it. A `@` with no name after it (`@`, `@@True`, `Inner.@`) is "'@' must be
followed by a property name."; an unknown escaped name is reported without the `@` ("Property 'Missing' was not
found", positioned at the name).

`SelectorLiteral.Format(value)` writes any of these literals from a .NET value (`int`, `long`, `double`, `float`,
`decimal`, `bool`, `string`, `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly`). Use it instead of building literal text by hand.
Values typed by end users should travel as filter values (QueryShaper's `ConditionNode.Value`), not inside selector text.

All built-in function names are constants on `SelectorDefaults` (`SelectorDefaults.ElementFirst` is `"First"`).
Prefer those constants to string literals in your code.

### Dot and pipe

`.` and `|` mean different things (decision 022):

- **`.` navigates** inside one property selector: `Address.City`, `Phones.Number`, `Created.Year`. It's plain member
  access, with projection over collections and lifting over nullable structs, so it always translates.
- **`|` separates two selectors.** You need it wherever the next step isn't a member of the previous one: a function
  (`Phones|Count()`), or a property after a function (`Phones|First()|Number`, `Created|AddDays(3)|Year`,
  `Nickname|Coalesce(Name)|Length`).
- **A selector after `|` is resolved against the piped value**, exactly as it would be against a root of that type.
  So `Address|City` builds the same as `Address.City`, and a collection piped into a property projects:
  `Phones|Number` builds `Phones.Number`. Both are allowed, but `.` is the preferred way to write navigation.
- **At the start of a part, a collection's own members come first** (decision 023). A property is looked up on the
  value itself, and only if it isn't there, on its elements, which projects. So on an `IGrouping<K, T>`, `Key` is the
  grouping's key and `Quantity` projects the rows. On a piped `string[]`, `Names|Length` is the array's length, and
  `Phones|Count` is the list's `Count` property (`Phones|Count()` is the aggregate). **Inside a dotted path**, a
  collection always projects: `Names.Length` is each name's length (`IEnumerable<int>`). So when a collection and its
  elements have a member with the same name, `Names|Length` and `Names.Length` mean different things.
- **`.` before or after a function is rejected**, and the message shows the piped form. `First().Number` gives "A
  member can't follow a function with '.'. Write it after a pipe: 'First()|Number'.", `AddDays(3).Year` gives the same
  message with `'AddDays(3)|Year'`, and `Reviews.First()` gives "A function can't follow '.'. Write it after a pipe:
  'Reviews|First()'."
- Function **arguments** follow a different rule: they resolve against the scope root, not the piped value
  (see [Piped and static forms](#piped-and-static-forms)).

## Function catalog

| Family | Functions |
|---|---|
| Aggregation | `Count`, `LongCount`, `CountDistinct`, `Sum`, `Average`, `Min`, `Max` |
| Element | `First`, `Last`, `ElementAt` |
| Ordering | `OrderBy`, `OrderByDescending`, `ThenBy`, `ThenByDescending` |
| Math | `Ceiling`, `Floor`, `Round`, `Truncate`, `Sign`, `Pow`, `Sqrt`, `Exp`, `Log`, `Log10`, `Sin`, `Cos`, `Tan`, `Asin`, `Acos`, `Atan`, `Atan2`, `Greatest`, `Least` |
| String | `ToUpper`, `ToLower`, `Trim`, `TrimStart`, `TrimEnd`, `Substring`, `IndexOf`, `Replace`, `Contains`, `StartsWith`, `EndsWith`, `Concat`, `Join`, `Compare`, `IsNullOrEmpty`, `IsNullOrWhiteSpace`. A string's length is its `Length` property. |
| Date | `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly` (literals), `AddYears`, `AddMonths`, `AddDays`, `AddHours`, `AddMinutes`, `AddSeconds`, `AddMilliseconds`, `DiffYears`, `DiffMonths`, `DiffWeeks`, `DiffDays`, `DiffHours`, `DiffMinutes`, `DiffSeconds`, `Now`, `UtcNow`, `NowOffset`, `UtcNowOffset`, `Today`. The family is meant to grow (decision 017.9; roadmap). |
| Null handling | `Coalesce` |
| Conditional | `If`, `Switch` (SQL's `CASE`; see [Conditional values](#conditional-values-if-and-switch)) |
| Conversion | `ToInt`, `ToLong`, `ToDouble`, `ToDecimal`, `ToText`, `ToDateOnly` (casts; see [Casts](#casts-toint-totext-and-the-like)) |

`Min` and `Max` are aggregates over a collection; the scalar pair is `Greatest` and `Least` (SQL's `GREATEST` /
`LEAST`): `Price|Greatest(1)` ≡ `Greatest(Price, 1)`. The token each function had in grammar 0.3 is in decision 077's
name table.

Each `Add…` function accepts only the date types that have that method: `AddYears`, `AddMonths` and `AddDays` take
`DateTime`, `DateTimeOffset` and `DateOnly`; `AddHours` and `AddMinutes` take `DateTime`, `DateTimeOffset` and
`TimeOnly`; `AddSeconds` and `AddMilliseconds` take `DateTime` and `DateTimeOffset`. On a `DateTimeOffset`, SQL
Server and PostgreSQL translate the `Add…` functions, comparisons and `Min` / `Max`; SQLite stores the value as text and
translates none of them (only `==`, which compares the text), so there they work only in a final projection, which EF
reads in memory. `ThenBy` and `ThenByDescending`
need an ordered collection, so they follow `OrderBy()` or `OrderByDescending()`. Both are checked when the selector is parsed (decision 035).

**Date differences** (decision 065). `DiffDays`, `DiffHours`, `DiffMinutes` and `DiffSeconds` give the
time elapsed from a start to an end, as a `double`, fractions included: `ShippedAt|DiffDays(CreatedAt)` is
`(ShippedAt - CreatedAt).TotalDays`, the same as `DiffDays(ShippedAt, CreatedAt)`, and is negative when the
end comes first. Both sides must be the same type: two `DateTime`, two `DateTimeOffset` (compared as instants,
whatever their offsets) or two `DateOnly` (whole days, through `DayNumber`). `TimeOnly` isn't accepted, since a time
of day has no direction across midnight. If either side is nullable the result is `double?`, `null` when either is.
Arithmetic stays numeric (decision 027), so `ShippedAt - CreatedAt` is rejected with a pointer to these functions.
For an age, start from now: `UtcNow()|DiffDays(CreatedAt)` on a `DateTime`, and
`UtcNowOffset()|DiffDays(CreatedAt)` on a `DateTimeOffset`. `NOWOFFSET` and `UTCNOWOFFSET` are
`DateTimeOffset.Now` and `DateTimeOffset.UtcNow`.

```csharp
PropertySelector<Shipment> transit = "DeliveredAt|DiffHours(ShippedAt)";   // double? if DeliveredAt is nullable
PropertySelector<Order> age = "UtcNowOffset()|DiffDays(CreatedAt)";   // CreatedAt is a DateTimeOffset
```

`DiffWeeks` is the same, divided by 7.

**Complete months and years** (decision 066). `DiffMonths` and `DiffYears` count whole units, as an `int`
(`int?` with a nullable side): the calendar months from start to end, less one while the end's day of the month and
time of day haven't reached the start's. Years are complete months / 12. So an age or a tenure reads as people
expect, and a negative span counts toward zero:

| Start → end | `DiffMonths` | `DiffYears` |
|---|---|---|
| 2025-01-15 10:00 → 2025-03-15 10:00 | 2 | 0 |
| 2025-01-15 10:00 → 2025-03-15 09:59 | 1 | 0 |
| 2025-01-31 → 2025-02-28 (day 31 not reached) | 0 | 0 |
| 2000-06-10 → 2026-06-09 / 2026-06-10 | 311 / 312 | 25 / 26 |
| 2024-02-29 → 2025-02-28 / 2025-03-01 | 11 / 12 | 0 / 1 |
| 2025-03-15 10:00 → 2025-01-15 10:00 | -2 | 0 |

A Feb 29 start completes its year on Mar 1 in a non-leap year, as PostgreSQL's `age()` does; .NET's `AddYears` would
land on Feb 28. A `DateOnly` has no time of day, so only the day counts. A `DateTimeOffset` is read in UTC, so two
values in different offsets are compared on one calendar.

```csharp
PropertySelector<Customer> age = "Today()|DiffYears(BirthDate)";        // BirthDate is a DateTime
PropertySelector<Subscription> tenure = "UtcNowOffset()|DiffMonths(StartedAt)";
```

Only PostgreSQL translates a date subtraction. SQL Server and SQLite need `UseDateDifferenceTranslation()` from the
EF add-on. Even with it, SQLite has no difference of any unit on a `DateTimeOffset`, and only months and years on a
`DateOnly`. Complete months and years are built from date parts, so on a `DateOnly` they need no fallback anywhere. See `query-shaper.md` → "Date differences per provider".

**Aggregate result types** follow `Enumerable`'s overload for the element type, and the selector's `Type` matches
the expression it builds. `Min`, `Max` and `Average` first lift a non-nullable value element to its
nullable form (`Numbers.Select(x => (int?)x).Max()`), so **an empty collection gives `null`**, both in memory and
in SQL (decision 014):

| Function | Element type → result |
|---|---|
| `Count`, `CountDistinct` | `int` (`LongCount`: `long`). `CountDistinct` counts distinct **non-null** values, like SQL's `COUNT(DISTINCT x)`, so `[1, null, 1, 2]` gives 2 in memory and in SQL (decision 020). |
| `Sum` | the element type: `int` → `int`, `decimal?` → `decimal?`, … An empty collection sums to 0. |
| `Min`, `Max` | the nullable element type: `int` → `int?`, `decimal?` → `decimal?`, … |
| `Average` | `int`, `long`, `double` → `double?`; `float` → `float?`; `decimal` → `decimal?` (nullable elements give the same) |
| `Min`, `Max` on other comparable types | `DateTime` → `DateTime?` (any value type is lifted); reference types such as `string` stay as they are, through the generic overload |

`Sum` and `Average` support the numeric types `int`, `long`, `float`, `double` and `decimal`, and their nullable
forms. Anything else is rejected by their signature, which takes "a collection of numbers", with the collection type as
written: "Average must be applied to a collection of numbers, not a List<TimeSpan>: 'Average()'." (or
`List<TimeSpan?>` for a nullable element). It's a `SelectorParseException` in both forms: when parsed in the generic
form, and when built in the non-generic form.

**An aggregate of a per-element value (decision 063).** `Sum`, `Average`, `Min` and `Max` also take one
argument, computed on each element and then aggregated, so the value doesn't have to be a property:

```text
Lines|Sum(Quantity * UnitPrice)                 an order's total
Lines|Max(UnitPrice * 1.21)                     its most expensive line, with tax
Shipments|Average(Weight|Ceiling())          a function per element
Sum(Quantity * UnitPrice)|Round(2)     on a group of lines (QueryShaper's SelectValues)
```

The argument is read on the element, like an ordering key, and the target can be any collection. It builds
`Lines.Select(x => x.Quantity * x.UnitPrice).Sum()`, which EF Core translates to one SQL aggregate (checked on SQLite,
SQL Server and PostgreSQL). The result type follows the table above with the argument's type in place of the element
type: `Sum` of an `int` expression is an `int`, `Avg` of one a `double?`, and `MIN`/`MAX` lift it to nullable, so an empty
collection still sums to 0 and gives `null` otherwise. `Sum` and `Average` need the argument to be an `int`,
`long`, `float`, `double` or `decimal` (or nullable), the types `Enumerable.Sum` takes; a `short` property can be
widened with arithmetic (`Stock * 1`). `Min` and `Max` take any value. Without an argument the four functions
are unchanged, and `Count` takes none (a "count where" is a different function).

**Math result types.** `ROUND`, `CEILING`, `FLOOR` and `TRUNCATE` use the `Math` overload for the operand type when
there is one, and `double` otherwise (`CEILING` on an `int` → `double`). **On a `decimal` they are exact** and return
`decimal` (decision 024): `Price|Round(3)` on `0.5015m` is `0.502m`. The other math functions return
`double`, and `SIGN` returns `int`. What each provider translates (measured, see `query-shaper.md` → "Math functions
per provider"): SQL Server translates every math function on every numeric type. SQLite can't translate the four on a
`decimal`; register `UseDecimalMathAsDouble()` there. PostgreSQL can't translate `ROUND` with digits on anything but
a `decimal` (`Reviews.Stars|Average()|Round(2)`, since the average of an `int` is a `double`), because it
has no `round(double precision, int)`; register `UseDoubleRoundingAsDecimal()` there.

**`MAX` and `MIN`** (decision 025) pick the larger or smaller of two values in the same row. For the largest value
across a collection, use `Max`/`Min`. They're built as a conditional (`a >= b ? a : b`), not as a call to
`Math.Max`, so they translate on every provider: as `CASE WHEN … END` in SQL, including SQL Server before 2022, which
has no `GREATEST`. On SQLite a `decimal` comparison stays exact (EF's `ef_compare`).
- **Type:** the operands' common type, widened as in arithmetic: `MAX(int, long)` → `long`, `MAX(Price, 1)` → `decimal`,
  `MAX(decimal, double)` → `decimal`. Decimals are exact.
- **Nulls are ignored:** `MAX(null, 5)` and `MAX(5, null)` are 5. The result is null only when both operands are, so it's
  nullable only when both operand types are (`MAX(int?, int)` → `int`, `MAX(int?, int?)` → `int?`). To get null whenever
  either is null, coalesce first, or test for null separately.
- **Cost:** each operand appears twice in the SQL, and a nullable one three times. That's free for columns, but an operand
  that is itself a subquery (`Reviews|Count()`) may be computed more than once per row.
- In memory, `NaN` isn't propagated the way `Math.Max` does it: `MAX(NaN, 1)` is 1. Note that SQL and .NET round halves differently: SQLite rounds
4.5 to 5, and .NET's `Math.Round` gives 4 (to even).

**Declared type (`Type`).** A selector's declared type is either the type of the expression it builds, or `null` when
that can't be known until the expression is built. It is never a different type. In the generic form it is known
when the selector is parsed, function arguments included (decision 018): `Greatest(Amount, 5.0)` declares `double`
and `Quantity|Greatest(Views)` declares `long` on a `long` `Views`. In the non-generic form a property has no type
until the expression is built, so anything that depends on one declares `null`. `ToGeneric<T>()` reparses the text
and gives you the types.

`Type` is the whole chain's type. Each part of the chain (the selector itself, then each `ChildSelector` after a `|`)
also has a `PartType`: the type that part alone declares. In `Phones|Count()` the first part's `PartType` is
`List<Phone>` and `Type` is `int`. Use `Type` unless you are walking the parts yourself.

**Typed function arguments (decision 018).** In the generic form, each argument is parsed in the generic form against
its scope type:
- **The scope root** for almost every function. In `PropertySelector<Order>`, the `Views` in `Quantity|Greatest(Views)` is read on
  `Order`, the same place it is resolved when the expression is built.
- **The element of the target** for the ordering functions and for `Sum`, `Average`, `Min` and `Max`
  with an argument. In `Lines|OrderBy(Weight)` and `Lines|Sum(Quantity * UnitPrice)`, the argument is
  read on a line. Functions nested inside that argument resolve against the line too.

So an unknown property inside an argument fails **when the selector is parsed** in the generic form ("Property
'Missing' was not found on type 'Order'"). In the non-generic form it still fails when the expression is built.
Structural errors are reported first: a wrong argument count or a rejected pipe gives its own message even if an
argument also names an unknown property.

## Piped and static forms

A function gets the value it works on, its *subject*, in one of two ways (decision 016):

- **Piped:** the subject is the value before the `|`. `Name|Trim()`, `Price|Round(2)`.
- **Static:** the subject is the first argument, and the function starts the chain. `Round(Price, 2)`.

**The rule: the piped value is the first argument.** `Price|Round(2)` and `Round(Price, 2)` build
the same expression. To turn one into the other, move the first argument in front of the `|`. Every other argument
resolves against the scope root in both forms, so `Details.Price|Round(Digits)` reads `p.Digits`, not
`p.Details.Digits`.

| Functions | Piped | Static |
|---|---|---|
| the aggregates, `First`, `Last`, `ElementAt`, the orderings, the instance string functions (`ToUpper`, `ToLower`, `Trim…`, `Substring`, `IndexOf`, `Replace`, `Contains`, `StartsWith`, `EndsWith`), `Coalesce` | ✅ the usual form | ❌ (at the head of a chain the subject is the root itself, e.g. `Count()` on a group) |
| every math function, `Concat`, `Compare`, `IsNullOrEmpty`, `IsNullOrWhiteSpace`, every `Add…` and `Diff…`, `If`, `Switch` | ✅ | ✅ |
| `Now`, `UtcNow`, `Today`, `DateTime`, `DateOnly`, `TimeOnly`, `Join` | ❌ rejected | ✅ the only form |

```csharp
"Created|AddDays(3)"                            // p.Created.AddDays(3); declares DateOnly on a DateOnly
"Name|Trim()|Concat(\"!\")"                     // string.Concat(p.Name.Trim(), "!")
"Reviews.Stars|Max()|Coalesce(0)|Greatest(3)"
"Price|Round(2) * 3"                            // inside arithmetic
```

- **Symmetric functions** (`Greatest`, `Pow`, `Concat`, …) follow the same rule: `A|Greatest(B)` is
  `Math.Max(A, B)`.
- **Don't repeat the subject.** `Inner|Greatest(A, 1)` is `Math.Max(Inner, A, 1)`, which is one argument too many.
  It's rejected with `SelectorParseException`: "…can't be called with 2 arguments besides the piped value… The piped value
  is its first argument, so 'Inner|Greatest(…)' means 'Greatest(Inner, …)'."
- **Functions without a subject reject the pipe** when the selector is parsed: "Now takes no piped value, but
  'Created' is piped into it. Write it at the start of a chain: 'Now()'." `Join` is rejected too, because its
  first argument is the separator, so `Tags|Join(", ")` would mean `string.Join(Tags, ", ")`. Pass the value
  after the separator instead: `Join(", ", Name, Nickname)`.
- **Declared type:** in the generic form the subject's type comes from the chain, so a piped function knows it when
  the selector is parsed (`Day|AddDays(3)` declares `DateOnly`). Since decision 018 the static form does too,
  because its arguments are typed: `AddDays(Day, 3)` declares `DateOnly`, and `Greatest(A, B)` the wider
  of the two types.
- **The chain moves the subject; the arguments stay on the root** (decision 031). Each `|` step works on the value
  before it, but a function's arguments are always read from the scope root, the query's row type. On `AppPerson`,
  `Phones|First()|Id|Least(Id)` is `Math.Min(p.Phones.First().Id, p.Id)`: the subject is the phone's `Id`,
  and the argument is the person's. To use a value from the chain, put it in the chain (`…|Id|Least(5)`). The
  ordering functions are the exception: their arguments read from the collection's element. (`:` after a step,
  as in `First():a`, is reserved for a possible way to name a chain value in an argument; see the roadmap, Phase 6.
  A `:name` the caller supplies is a different thing: see [Caller-supplied names](#caller-supplied-names-name).)
- **Wherever the chain starts**, arguments resolve against the scope root: after a literal or a function without a
  subject too (decision 030.5). `5|Greatest(Age)` builds `Math.Max(5, x.Age)`, and `Now()|AddDays(Days)`
  builds `DateTime.Now.AddDays(x.Days)`. Inside an ordering function's argument, the scope root is the element.
  The root is the target that `SelectorExpressions.CreateMemberAccess` was given, so a caller that invokes a selector's
  `PropertyAccess` directly, without it, still gets the root only from the piped value.
- `ToString()` writes the form that was parsed.

## Coalesce: a default for null

`Coalesce()` takes its first operand from the pipe, and its arguments are the fallbacks in order (decision 015):

```csharp
PropertySelector<Product> stars   = "Reviews.Stars|Max()|Coalesce(0)"; // p.Reviews.Select(r => (int?)r.Stars).Max() ?? 0  → int
PropertySelector<Product> touched = "DeletedAt|Coalesce(CreatedAt)";          // p.DeletedAt ?? p.CreatedAt                   → DateTime
PropertySelector<Item>    first   = "First|Coalesce(Second, Third, 0)";         // x.First ?? x.Second ?? x.Third ?? 0
```

- Every argument is a selector (a literal, a property, a chain, a function), resolved against the scope root.
  EF translates the result to SQL `Coalesce`.
- Every operand except the last must be able to be null (`Nullable<>` or a reference type). Otherwise the selector is
  rejected, including a non-nullable piped value (`Quantity|Coalesce(0)` on an `int`), with a
  `SelectorParseException`: when parsed, or when built if the non-generic form only finds out then.
- Types unify like C#'s `??`: numbers widen (`decimal? ?? 0` → `decimal`, `int? ?? long` → `long`), and other types
  must match exactly (`DateTime?` with `DateTime`, an enum with the same enum). The result is nullable only if the last
  operand is.
- Collections can't be coalesced, and the function needs a piped value: `Coalesce(a, 0)` at the head of a chain
  is rejected.
- **Declared type (`Type`) when the selector is parsed:** exact in the generic form, property fallbacks included
  (decision 018), so a function can be chained after it (`DeletedAt|Coalesce(CreatedAt)|AddDays(1)`). The
  rules above are also checked then, so `LastUpdated|Coalesce(Name)` is rejected when parsed. In the non-generic
  form a property fallback has no type until the expression is built, except that a string subject declares
  `string`. Code that builds the expression first, such as the QueryShaper mapper, still checks the result type.
- Coalesce works inside arithmetic (`A|Coalesce(0) + 1`). A quoted default can hold any character, with `"`
  written as `""` (`Nickname|Coalesce("n/a")`), and a date default is a date literal
  (`DeletedAt|Coalesce(DateTime("2024-01-01"))`).

## Conditions

A condition is an expression whose result is `bool` (decision 079): comparisons `==`, `!=`, `<`, `>`, `<=`, `>=`,
logic `&&`, `||` and unary `!`, mixed freely with arithmetic and groups. It's an ordinary `bool` selector, so it can
be piped, passed as an argument, mapped, ordered and filtered like any other.

```csharp
"Price > Cost"
"Price * 1.21m > Cost + 5"
"Status == \"Active\" && Lines|Count() > 2"
"ShippedAt == null || !IsPaid"
"IsGift|Coalesce(Total > 100)"
```

**Types.** Both operands are checked when the selector is parsed (generic form) or built (non-generic form):

| Operands | Operators | Notes |
|---|---|---|
| numbers | all six comparisons | widened as in arithmetic (`Quantity == Views` compares `long`s) |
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
Outside a condition, and as `@null` inside one, `null` is a property name, as before.

**`bool?` in logic is rejected, with the fix in the message** (decision 079.5). A nullable `bool`, including one
lifted by [null propagation](#null-propagation) (`Customer.IsVip` through an optional `Customer`), has no truth value
when it's null, so `IsGift && IsActive` gives "'&&' needs bool operands, and 'IsGift' is bool?. Write 'IsGift == true'
(null counts as false) or 'IsGift != false' (null counts as true)." The result of a condition is always `bool`.

**Not chained.** `a < b < c` and `a == b == c` are rejected: "Comparisons can't be chained: join them with '&&', as in
'a < b && b < c', or group one in parentheses." A comparison inside a comparison needs explicit parentheses:
`(Quantity < 5) == IsActive`. A single `=` is "'=' isn't an operator: write '==' to compare.", and a single `&` is
"'&' isn't an operator: write '&&'."

**Literals are parameters** (decision 079.7). In a selector with a comparison or a logical operator, each literal that
is an operand (`137` in `Price > 137`, `1.21m` in `Price * 1.21m > Cost`, the enum name in `Status == "Active"`) is
built as a closure value, which EF sends as a query parameter. `Price > 137` and `Price > 138` share one compiled query
and one database plan. Function arguments keep their constants (`Round(Price, 2) > 1`: the `2` stays inline, as some
providers require), and so do literals in a selector without a condition. `null` is a constant.

**Back to text.** `ToString()` writes one space around each operator and only the parentheses that precedence needs,
plus the ones a nested comparison requires: `Quantity>1&&(A||B)` becomes `Quantity > 1 && (A || B)`, and
`A || (B && C)` becomes `A || B && C`.

String equality is ordinal in memory and follows the column's collation in SQL, as with QueryShaper's filters.

## Conditional values: `If` and `Switch`

Two functions pick a value by condition, like SQL's `CASE` (decision 080). EF translates both to `CASE WHEN … END`.

```csharp
"If(Price < 10, \"Cheap\", Price < 100, \"Mid\", \"Premium\")"  // searched form: the first true condition wins
"If(IsActive, Name, \"-\")"
"IsActive|If(\"Yes\", \"No\")"                                  // the piped value is the first condition
"Status|Switch(\"Open\", 1, \"Pending\", 2, 3)"                 // simple form: the first match equal to the subject wins
"Lines|Sum(If(Returned, 0, Quantity))"                          // a conditional aggregate, read on each line
```

- **`If(condition1, value1, condition2, value2, …, [else])`.** Each condition must be `bool`. A `bool?`, including one
  lifted by [null propagation](#null-propagation), is rejected with the fix in the message: write `X == true` or
  `X != false`, as in [conditions](#conditions).
- **`Value|Switch(match1, value1, …, [else])`**, or `Switch(Value, match1, value1, …)`. Each match is compared with
  the subject by `==`'s rules: numbers widen, an enum matches a member name in quotes, and a match can be a property or
  a chain. A literal match is a query parameter, as a condition's operand is. A null subject matches nothing and goes
  to the else, and a collection can't be a subject. To match null, write `If(X == null, …)`.
- **The else is optional.** With an even number of pairs and nothing after them, the result is null when nothing
  matches, as in SQL, and a value type becomes nullable: `If(Price > 100, 1)` is `int?`. QueryShaper's mapper then
  rejects it into a non-nullable column (010.9). Add an else, or `|Coalesce(0)`.
- **The values unify like `Coalesce`'s:** numbers widen (`If(A, Quantity, Price)` is `decimal`), and other types must
  match exactly. A string with a number, or a collection, is rejected. The result is nullable if any value is
  nullable or there's no else.
- **Errors quote the argument:** "If: condition 2 ('Name') must be a bool, not a string.", "Switch: match 1 ('"Shut"')
  doesn't fit. 'Shut' is not a member of Status. Member names are case-sensitive." They're reported when the selector
  is parsed in the generic form and when it's built in the non-generic form.
- **Values are function arguments,** so literal values stay constants in the SQL (079.7). A condition inside `If` is a
  condition, so its literals are parameters.
- **Limits:** a long `If` is one function with many arguments, so `SelectorLimits.MaxLength` bounds it, not `MaxDepth`.

## Caller-supplied names: `:name`

A selector can use a value it can't compute itself, the way a spreadsheet column refers to a total kept in one cell:
`Quantity / :total * 100`. The caller says what each name stands for when it parses (decision 083), and the selector
builds that expression where the name appears. QueryShaper's request variables are built on this; on its own,
PropertySelectors only resolves the names it's given.

```csharp
var names = SelectorNames.Empty
    .AddValue("total", 2500m)                              // the same for every row, sent as a query parameter
    .Add("average", averageExpression)                     // any expression that doesn't depend on the row
    .Add<Product, int>("reviews", p => p.Reviews.Count);   // computed from each row

PropertySelector<OrderLine> share = names.Parse<OrderLine>("Quantity / :total * 100");
PropertySelector<OrderLine> checkedShare = filter.Parse<OrderLine>("Quantity / :total * 100", names);
```

- **Where a name can be written:** wherever a chain can start: on its own (`:total`), as an operand
  (`Price > :budget`, `-:total`), as a function argument (`Round(:share, 2)`, nested arguments too), and piped onward
  (`:total|Round(2)`, `:label|Length`). Not after a `|` (the rule for literals), and a member after a name goes after
  a pipe: `:start.Year` is "A member can't follow a name with '.'. Write it after a pipe: ':start|Year'."
- **Names** are identifiers, given to `SelectorNames` without the `:`, and case-sensitive: `:Total` when only
  `total` is defined is "Unknown name ':Total'. Names are case-sensitive: ':total'." A set is immutable (each `Add`
  returns a new one); adding a name twice, or an invalid one, is an `ArgumentException`.
- **Three kinds:** `AddValue(name, value)` is a value sent as a query parameter, so requests that differ only by the
  value share EF's compiled query. `Add(name, expression)` is any expression that doesn't depend on the row, such as
  a subquery over another table. `Add<TRow, TValue>(name, row => …)` is built on the row the selector reads; where
  the row is another type (inside an ordering function's argument, the row is the element) it's "':reviews' is
  computed from a Product row; here the row is a Review."
- **Types:** a name declares its value's type. A name that can be null (a reference type or a nullable value) lifts
  what's piped after it, as an optional navigation does (see [Null propagation](#null-propagation)): with a `string`
  name, `:label|Length` is `int?`.
- **Only the generic form resolves names.** The non-generic form parses `:total` and keeps it as text (`ToString()`
  writes it back), so a request DTO can carry it; building it is a `SelectorParseException` that points at the name.
  Convert it with `selector.ToGeneric<T>(names)`. A plain generic parse, or `filter.Parse<T>(text)`, has no names:
  a reference is "Unknown name ':total'.", and names given to one parse don't leak into the next.
- **Member filters** check the selector, not what a name stands for: the caller supplied that expression.
- Not yet: completions (`filter.Complete<T>`) don't offer names.

## Caller-supplied members

A type can be given members it doesn't declare, each built from the row by an expression the caller supplies, such as
a contact's visits from a table the model doesn't relate to contacts (decision 090.7). Unlike a `:name`, a member is
written like a property, on any type, at any depth, and can be followed with `.` as well as `|`. QueryShaper's
relations are built on this. Members are attached to a [member filter](#member-filters):

```csharp
var members = SelectorMembers.Empty
    .Add<Contact, IQueryable<WebVisit>>("Visits", c => visits.Where(v => v.ContactId == c.Id))
    .Add<WebVisit, Contact>("Contact", v => contacts.Where(c => (int?)c.Id == v.ContactId).FirstOrDefault()!);

var filter = MemberFilter.All.WithMembers(members);
filter.Parse<Contact>("Visits|Count()");                // visits.Where(v => v.ContactId == c.Id).Count()
filter.Parse<WebVisit>("Contact.Email");                // null when the visit has no contact
filter.Parse<Contact>("Visits|First()|Contact.Email");  // members keep working mid-chain
```

- **Where a member applies:** on its row type and on types derived from it. A property the type declares wins over a
  member of a base type with the same name; a member of a derived type wins over one of its base.
- **Names** are identifiers and case-sensitive, with the usual hint ("Property names are case-sensitive: 'Visits'.").
  `Add` rejects, as an `ArgumentException` on `name`: an invalid name, a name `TRow` already has as a property (or one
  that differs only by case), and a second member of `TRow` with that name. The same name on another type is fine.
- **Types and nulls:** a member declares its value's type. A reference that isn't a collection may be `null`, so what
  follows it is null-propagated as after an optional navigation (see [Null propagation](#null-propagation)):
  `Contact.CreatedAt` is `DateTime?`. A collection projects through `.` as a navigation does: `Visits.Page` is
  `IEnumerable<string>`.
- **Member filters** see a member as a read-only property declared on its row type (no attributes, no getter), so
  rules apply as to any member: `Except(c => c.Property.Name == "Visits")` hides it, and
  `Except(c => c.Property.Name == "IpAddress" && c.Source?.Name == "Visits")` hides a field read through it. Lambda
  rules (`Hide<Contact>(x => x.Visits)`) can't name one, since it isn't a C# member. What a member stands for isn't
  checked: the caller supplied it.
- **`WithMembers`** returns a new filter with the members added to those it already has; the filter's rules
  (`Except`, `Only`, `Hide`, …) keep them, and a filter with members isn't `IsAll`. `Complete` and
  `PropertiesExplorer` list members, and what's behind them, under that filter.
- **Depth cap.** `members.WithMaxDepth(n)` caps how many members one selector nests, counted along a chain with a
  function's arguments nested in the chain they're piped from: `Visits|First()|Contact|Visits` and
  `Visits|Sum(Contact|Visits|Count())` are 3 deep, `Visits|Count() + Tours|Count()` is 1. The member past the cap is
  "'Visits' is nested 3 members deep; at most 2 can be nested in one selector." at its position; completion and the
  explorer leave it out. Merging two sets keeps the smaller cap.
- **Only the generic form resolves members.** The non-generic form keeps `Visits|Count()` as text; parse it with the
  filter once the type is known. Members given to one parse don't leak into the next.
- **Unavailable members.** `members.AddUnavailable<Contact, IQueryable<WebVisit>>("Visits", reason)` declares a member
  a selector can't read, with the reason a client should see (QueryShaper uses it for a relation to another
  `DbContext`). Reading it is a `SelectorParseException` at its position whose `Detail` is `reason`; a rule that hides
  it wins, with the usual "not found". `Complete` and the explorer still list it, with its declared type and nothing
  behind it, so a client can show it and learn why when it's used.

## Null propagation

Null propagates through a chain like C#'s `?.` (decision 076, Shapely Shop findings N4 and N6). When a step's input can
be null, the step gives null instead of failing, and a value result becomes nullable. SQL already behaves this way, so
the declared type, the built type, the value in memory and the value from the database agree:

| Selector | Type | When the input is null |
|---|---|---|
| `MaybeAverage\|Round(2)` (a `double?`) | `double?` | null |
| `Deleted\|AddDays(1)` (a `DateTime?`) | `DateTime?` | null |
| `Pow(MaybeQuantity, 2)`, `Created\|AddDays(MaybeDays)` | `double?`, `DateTime?` | null if any operand is |
| `Description\|Length` (a `string?`) | `int?` | null |
| `Category.Parent.Id` (`Category? Parent`) | `int?` | null when there's no parent |
| `Reviews\|First()\|Stars` | `int?` | null when there are no reviews |

- **What can be null:** a `Nullable<T>` value; a property declared with a nullable reference type (`Category? Parent`,
  `string? Description`), read from the C# nullable annotations; anything read through one of those; and the result of
  `First`, `Last` or `ElementAt` on a collection of objects, which is null when there's no such element. Code
  compiled without nullable annotations is read as not null, as before.
- **What isn't:** a required navigation (`Category Category`), a non-nullable string, a collection, and a value read
  element by element inside a collection unless its own path can be null (`Parts.Next.Id` is `IEnumerable<int?>`).
  `First` on a collection of values (`Numbers|First()`) gives the type's default, as `FirstOrDefault` does.
- **Functions that handle null themselves** are called with it, and keep their types: `Coalesce`,
  `IsNullOrEmpty`, `IsNullOrWhiteSpace`, `Concat`, `Compare`, `Greatest`, `Least` and the `Diff…`
  family (which already gave a nullable result). A custom function says so with `HandlesNull = true` on
  `SelectorTokenAttribute` or `FunctionOptions`; by default a null piped value gives null without calling it.
- **How it's built:** a null check in front of the step, `x.Optional == null ? null : (int?)x.Optional.Id`. EF Core
  translates it on SQLite, SQL Server and PostgreSQL.
- `MemberFilter.Next`, `FunctionCatalog.After` and QueryShaper's descriptions report the nullable types, so a UI
  offers `IsEmpty` on these values, and QueryShaper's `OrderNulls` moves them.
- Not covered: an argument that can be null in the string functions (`Name|Substring(MaybeIndex)`) still
  throws in memory.

## Generic vs non-generic

- `PropertySelector<T>` knows its root type, so it can resolve property types, function overloads
  and arithmetic on properties. **Use it whenever possible.**
- Non-generic `PropertySelector` exists for DTOs and serialization, where `T` isn't known yet.
  QueryShaper converts it to the generic form internally (`ToGeneric<T>()`). In the non-generic form,
  property paths resolve against the target when the expression is built, so an unknown property
  fails then and not when the selector is parsed. It fails with the same `SelectorParseException` and message as
  the generic form.

## Errors

Anything wrong with the selector text is a `SelectorParseException`, which derives from `ArgumentException`
(decision 021). Callers such as an HTTP endpoint can catch that one type and answer 400. It carries:

| Property | Meaning |
|---|---|
| `Detail` | What is wrong, without the position: "Property 'Missing' was not found on type 'Order'." |
| `Selector` | The text the position refers to: the whole selector when it's parsed. |
| `Position` | 0-based offset into `Selector` of the token at fault, or `null` if it isn't known. |
| `Token` | The text at fault: a property name, a function name, an operator, an argument. |
| `Message` | `Detail` plus "Position N in '…'.", with the token added when `Detail` doesn't already name it. |

```
"Lines|Missing"                              → Property 'Missing' was not found on type 'Line'. Position 6 in 'Lines|Missing'.
"Greatest(Amount, Sqrt(Missing))" → position 35, inside the nested argument
"Amount * 2 3"                               → Unexpected '3': an operator is missing before it. Position 11 in 'Amount * 2 3'.
"Name|Nope(1)"                           → Unknown function 'Nope()'. Position 5 in 'Name|Nope(1)'.
```

- **When the selector is parsed:** syntax errors (unbalanced parentheses, an unterminated string, an empty part such
  as `A||B`, an empty argument such as `f(a,,b)`, text after a function's closing `)`, an unexpected character or
  leftover operand in arithmetic), unknown functions, unknown properties in the generic form, invalid literals,
  argument count and type errors, ambiguous overloads and rejected pipes.
- **Positions** point at the token for syntax, property and arithmetic errors, at the argument for errors inside an
  argument, at the function for count and type errors, and at the operator for a non-numeric operand.
- **A non-numeric arithmetic operand** is "'+' needs numeric operands: '"a"' is string." (C# type names, so a collection reads
  `IEnumerable<int>`) (or "'-' needs a numeric
  operand: …" for negation), at the operator. It's found when the selector is parsed whenever the operand's type is
  known there: always for literals, and for every operand in the generic form (`Name + 1`, `Created * 2`,
  `Deleted + 1` → `DateTime?`).
- **When the expression is built**, in the non-generic form: an unknown property is a `SelectorParseException` too,
  with the generic form's message, `Selector`, `Position` and `Token`: `Name|Trim()|Missing` reports position 12 in
  the whole text, wherever the path sits (a chain, a function argument, an arithmetic operand or condition). A
  non-numeric property operand is found here too, with `Selector` the
  operation's canonical text (`ToString()`) and `Position` its operator: `Age + Name * 2` reports
  `'Name * 2'`, position 5. A function's type mismatch is found here too, with the generic form's detail: `Selector`
  is the function as written with its piped value when that value is an argument (`Name|Sqrt()`, position 5),
  or the function alone when it's the target (`true|Trim()` → `'Trim()'`, position 0).

- **The style** of every message (decision 121.4): one or two sentences, what's wrong and then what to do, names and
  values in single quotes, C# type names (`decimal`, `List<int>`), never a .NET type's full name. A client can show
  `Detail` as it is.

## Limits

Selectors usually arrive from clients, so parsing has two limits (decision 030). Both are checked when the selector
is parsed, and going over either is a `SelectorParseException`:

| Setting | Default | Meaning |
|---|---|---|
| `SelectorLimits.MaxLength` | 2,000 | Characters in the whole selector. Checked before anything else is read. |
| `SelectorLimits.MaxDepth` | 32 (at most `MaxDepthCeiling`, 256) | How deeply the selector nests. |

**Depth** is the depth of the expression the selector builds. A property path counts one level per segment
(`Next.Next.Age` is 3). A function, an arithmetic operation, a negation and a condition operator (`==`, `&&`, `!`, …) each count one, plus their deepest operand.
A chain step adds to what it receives: `Name|Trim()` is 2, and `Age|Greatest(Next.Age)` is 3. So a flat sum
of 33 terms is too deep, because each `+` wraps the sum before it. Parentheses count one level each, even though they
add nothing to the expression.

Without these limits, a long or deeply nested selector would overflow the stack and end the process, which .NET can't
catch. The limits are global settings, read on every parse. Raising them is allowed, up to the ceiling for depth. A
limit error has no `Position`, and its `Selector` is the whole text.

```
"Sqrt(" × 32 + "Age" + ")" × 32  → The selector is nested more than 32 levels deep (SelectorLimits.MaxDepth).
a 2,001-character selector               → The selector is 2001 characters long; the limit is 2000 (SelectorLimits.MaxLength).
```

### What's left to you

PropertySelectors parses text into expressions; what runs them, and who may send them, is the app's:

- **Register your functions at startup.** Call `SelectorRegistry.RegisterAssembly` (or a set's `RegisterAssembly`)
  once, before the first parse; see [Extending: custom functions](#extending-custom-functions).
- **Turn function sets on where they apply.** A set's functions parse only where it's passed (`Parse` and
  `CompleteWith` with the set).
- **Custom functions run on client input.** A function in the main registry can be used by any selector, so register
  only functions that are safe on untrusted text, and keep costly ones in a set.
- **Hide members a client shouldn't reach** with a `MemberFilter`; the default allows every public property.
- **Running the expression** is the caller's: a database may not translate what .NET can express (QueryShaper's
  provider guards cover that).

## Casts: `ToInt`, `ToText` and the like

The casts convert the piped value to another type, translated by the provider (decision 093.7, after a probe on
SQLite, SQL Server and PostgreSQL). They are piped only: `Quantity|ToDecimal()`, `Price|ToInt()`.

| Cast | Takes | Gives |
|---|---|---|
| `ToInt()` | any number | `int`; a `double`, `float` or `decimal` is truncated (`2.7` and `-2.7` give 2 and -2) |
| `ToLong()` | any number | `long`, truncated as `ToInt()` |
| `ToDouble()` | any number | `double` |
| `ToDecimal()` | an integer | `decimal` |
| `ToText()` | an integer, a `decimal` or a `bool` | `string` |
| `ToDateOnly()` | a `DateTime` | `DateOnly`, its date (`DateOnly.FromDateTime`) |

- **Truncated everywhere.** PostgreSQL's own cast rounds, so `ToInt()` and `ToLong()` truncate first. On SQLite,
  truncating a `decimal` needs the EF Core add-on's `UseDecimalMathAsDouble()`, as `Truncate()` does.
- **Out of range is an error**, never a wrapped value: a database error on the provider, an `OverflowException` in
  memory (`(int)9000000000L` would silently give 410065408).
- **Not offered:** text to a number (no provider agrees: SQLite doesn't translate it, SQL Server reads `""` as 0,
  PostgreSQL reads `"0x1F"` as 31, and one bad row fails the whole query; parse text in memory instead, as QueryShaper's
  row sets do); a `double` to `decimal` (SQL Server keeps two decimals, SQLite gives text); a `double` to text (SQL
  Server keeps six significant digits); a `DateTime` to a `TimeOnly` (SQLite doesn't translate it) and a
  `DateTimeOffset` to a `DateOnly` or `TimeOnly` (only PostgreSQL translates it, and the local and UTC dates differ),
  both left until functions can be guarded per provider; and other date conversions, `Guid`, `char` and enums, which no
  probe covered yet.
- `ToText()` on a `decimal` keeps the scale the database stores: `"10.50"` from a SQL Server `decimal(18, 2)` column,
  `"10.5"` from SQLite. A `bool` gives `"True"` or `"False"` everywhere.
- A null piped value gives null, as for any function.

## Back to text: `ToString()`

`ToString()` returns selector text that parses back to an equivalent selector, in either form. Both
forms give the same text, and `ToGeneric<T>()` and `OrderParameters<T>` rely on it. The text is
normalized, not echoed:

- Function arguments are separated by `, `, and a function without arguments has no parentheses
  (`Reviews|Count()`).
- Arithmetic gets only the parentheses its structure needs: `(A * B) + C` becomes `A * B + C`, while
  `A - (B - C)` keeps its parentheses.
- Literals are written the way `SelectorLiteral.Format` writes them: `42`, `-3`, `5L`, `9.99m`,
  `true`, `"say ""hi"""`. A double always has a `.` or an exponent (`2.0`, `1E+20`), so it reads back
  as a double.
- Date literals keep the text they were written with (`DateOnly("2025-01-31")`).
- A function keeps the form it was written in: `Price|Round(2)` stays piped, and
  `Round(Price, 2)` stays static.

## Extending: custom functions

A function is a table of overloads (decisions 019 and 034) registered under a name, an identifier such as `Percent`.
It's written like a built-in: `Discount|Percent(Total)`. The quickest way is one call at startup (decision 068):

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
non-generic form. `FunctionOptions` holds what the attribute below holds: `Piped`, `PipedHint`, `Arguments`,
`Category`, `HandlesNull` and `Replace`. The test `TableRegistrationTests` registers this same function.

**Who owns a name** (decision 077.7). A name belongs to one registration, whatever its signatures, because an
overload added to someone else's function could change which overload an existing selector picks:

- Registering the same table (or the same types) again does nothing, so startup code can run twice.
- A name that's already registered with a different table, or to selector types, throws.
- A **built-in's** name throws: "'Round' is a built-in function. Rename yours, or register it with Replace = true to
  keep it." The built-ins are loaded before any registration, so this holds whatever the startup order, and it's also
  what an app sees when a later version adds a built-in with a name the app already uses: a loud error at startup,
  never a selector that silently changes meaning. New built-in names ship only in a minor release, listed in the
  changelog under "New function names" (077.8).
- `Replace = true` (on `FunctionOptions` or the attribute) takes over a built-in's name. Your function answers to it,
  and the built-in can't be reached by that name in the process. It never takes over another registered function.
- A name that differs from a registered one only by case (`round`) is rejected, so the "names are case-sensitive"
  hint always points at one function.
- A package that ships functions should expose its tables and let the app register them, so the app chooses the
  names and two packages can't lock each other out.

The built-in functions are tables too (`Registration/BuiltInFunctions.cs`). A function can also be written as
selector types:

1. Inherit `FunctionPropertySelector<T>` and the non-generic `FunctionPropertySelector`.
2. Expose public constructors `()` and `(List<PropertySelector>)`.
3. Decorate both with `[SelectorToken("Percent")]`. Set `Category` so UIs can group it.
4. Implement `IFunctionSignatures` in both records, with a static `Signatures` property that returns the table. The
   registry rejects a function without it.
5. At startup, call `SelectorRegistry.RegisterAssembly(typeof(MyFunc<>).Assembly)`.

A signature has:
- **Parameter constraints:** `Any`, `Numeric`, `Integer`, `String`, `Bool`, `DateLike`, `Collection`, `Of(type)`, and
  the literal-only `StringLiteral` and `IntegerLiteral`. A nullable type matches like its underlying type.
  `constraint.Accepts(type)` tells whether a value of that type fits (a literal-only constraint accepts none; check
  `IsLiteral`).
- **`Target`** (default `Any`): what the piped value must be, for functions that work on it (`Collection` for the
  aggregates, `String` for `Trim`).
- **`Rest`** (optional): the constraint for any number of extra arguments, as in `Coalesce` and `Join`.
- **A result rule** `(targetType, argumentTypes) → Type?`. Either type may be `null` when it isn't known yet; return
  `null` then rather than guess.
- **`Bind`**, which receives the arguments and returns the behaviour. It runs when the overload is resolved, so it can
  also validate them, and an exception thrown there is a parse error.

**Overload resolution.** Signatures are matched by argument count, then by constraint. If more than one fits, the
one that is no worse for any argument and better for at least one wins: an exact type beats an implicit conversion
(C#'s implicit numeric conversions, or membership of a kind), which beats `Any`. A tie is an error that names the
candidates. Resolution happens when the selector is parsed if the known types settle it, and otherwise when the
expression is built (the non-generic form with an untyped argument).

**Error messages.** A wrong count says which counts are accepted ("Round can't be called with 3 arguments:
'Round(1, 2, 3)'. It takes 1 or 2 arguments."). A wrong type names the argument, what it is, and what was
expected ("Sqrt: argument 1 ('Name') must be a number, not a string: 'Sqrt(Name)'."), the piped
value ("the piped value 'Name' must be a number") or the target ("Sum must be applied to a collection of
numbers, not a string"). Both are `SelectorParseException`s when the selector is parsed (see "Errors"). In the
non-generic form, where a type is unknown until the expression is built, the signature is resolved again then with
the built types, so a type error found only then is a `SelectorParseException` with the same detail.

Every function has a table. Because `Signatures` is static, the table can be read without creating the selector,
which is what the function metadata for UIs is built on. A selector resolved from text exposes the overload it
picked as `Signature`.

The attribute's `Piped` property says what a piped value means for the function:

| `Piped =` | Meaning |
|---|---|
| `PipedForm.Target` (default) | The piped value is the target the function's overload receives, as for `Trim` or the aggregates. Functions written before 016 behave this way. |
| `PipedForm.FirstArgument` | The function takes its subject as argument 0. When piped, a placeholder for the piped value is inserted as argument 0, so the same overloads serve both forms. Resolve every argument with `SelectorExpressions.ResolveArgument(target, argument)`, which turns the placeholder into the piped value and resolves the others against the scope root. |
| `PipedForm.Rejected` | The function has no subject, and piping into it is an error. An optional `PipedHint` sentence is added to the message. |

The `Arguments` property says what the arguments are typed against in the generic form (decision 018). It must match
where the function resolves them when the expression is built:

| `Arguments =` | Meaning |
|---|---|
| `ArgumentScope.Root` (default) | The scope root, which is what `SelectorExpressions.ResolveArgument` uses. |
| `ArgumentScope.TargetElement` | The element type of the function's target, for functions that build a lambda over the elements (the ordering functions). If the target isn't a collection, the arguments stay untyped. |

Optionally call `SelectorRegistry.Initialize()` at startup, so the one-time assembly scan doesn't
land on the first request.

### Function sets

A library built on PropertySelectors may have functions that mean something only in its own pipeline, such as
QueryShaper's in-memory functions, which run after the rows are read (decision 088). Registered in the main registry
they'd be global: listed by `FunctionCatalog`, offered by `Complete`, parsed in every filter, and holding their names
for the whole process. A **function set** keeps them apart:

```csharp
public interface IAcmeReportFunction;            // the key: an interface the library defines

var set = SelectorRegistry.Set<IAcmeReportFunction>(); // created on first use, the same instance afterwards
set.Register("Rank", rankTable, new FunctionOptions { HandlesNull = true });
set.RegisterAssembly(typeof(AcmeReports).Assembly); // only types that implement IAcmeReportFunction

var column = filter.Parse<Sale>("Amount|Rank()", SelectorNames.Empty, set);   // the set is on for this call
var next   = filter.CompleteWith<Sale>("Amount|", set);                       // plain and set functions
```

- **Turned on per call.** Only `filter.Parse<T>(text, names, sets)` and `filter.CompleteWith<T>(prefix, sets)` (and
  `CompleteWith(Type, prefix, sets)`) see a set. `FunctionCatalog`, `Complete` and every other parse never do. Outside
  the call, a set's function can't be used: "'Rank' can't be used here." The set isn't named, so a client doesn't learn library internals.
  A set's `Hint` adds a sentence that says why: with `set.Hint = "It only ranks rows after they're read."`, the error
  reads "'Rank' can't be used here. It only ranks rows after they're read."
- **The key marks types.** `set.RegisterAssembly` takes only the `[SelectorToken]` types that implement the key, and
  `SelectorRegistry.RegisterAssembly` skips them, so a type lands in one place whichever scan runs first. A marked
  type already in the main registry when the set is created moves to the set. Registering a marked type in the main
  registry by hand, once its set exists, throws. The key must be an interface.
- **Names.** A name in a set can't also be in the main registry (built-ins included, and `Replace` doesn't apply),
  in either order; names that differ only by case are rejected across the main registry and the set. Two sets may
  share a name, but turning both on in one call throws an `ArgumentException` that names the function.
- **Completion.** `CompleteWith` parses the prefix with the sets on, so `Amount|Rank()|` completes, and lists every
  function valid there. Each `FunctionMatch` carries its `Set` (`null` for the main registry); an endpoint maps it to
  what its clients need and doesn't send the set itself.
- **Null handling** is read from the registration when the text is parsed and kept on the selector, so building the
  expression later, outside the call, guards a function that doesn't handle null as it would any other.

## Metadata for UIs

`new PropertiesExplorer<T>().ExplorePropertiesTree(maxDepth)` returns a `SelectorsMetaDataTree`,
which a front end can use to offer column/field pickers. It lists what a selector path can reach, by the parser's
rules:

- Each node has its `Path` (the selector text, `""` for the root, with `@` added to a name that reads as a literal,
  such as `Phones.@True`) and its `Type`, which is the type that path declares: `Deleted.Year` is `int?` and
  `Phones.Number` is `IEnumerable<string>`.
- Under a collection the children are the element's properties (`Phones.Number`), never the collection's own
  (`Count`, `Capacity`). Under a nullable value they are the underlying type's (`Deleted.Year`, not `HasValue`).
  Indexers and fields aren't listed.
- A node whose type is a collection has `IsCollection` and its `ElementType`, which is where aggregates apply.
- A type already on the way down from the root ends as a leaf, so `Friends` on a `Person` is listed without children.
- `TypeName` and `ElementTypeName` give C#-style names (`int?`, `List<Phone>`) for a UI or a DTO;
  `TypeDisplay.Name(type)` formats any other type the same way.

Functions come from `FunctionCatalog` (namespace `Steverzag.PropertySelectors.Metadata`), which reads the registry, so
it includes functions registered from other assemblies:

- `FunctionCatalog.All` lists every registered function, ordered by name. `Find(name)` returns one, or `null`.
  Each `FunctionDescriptor` has the name (`Token`), the `Category`, the piped form (`Piped`, `PipedHint`), the argument scope
  (`Arguments`), which forms are registered (`HasGenericForm`, `HasNonGenericForm`) and the `Signatures`.
- `FunctionCatalog.After(type)` answers "what can follow a value of this type with `|`?". It returns one
  `FunctionMatch` per overload that accepts the type. A match carries the arguments still to write (`Parameters` and
  `Rest`, without the piped one), the `ResultType` (with `ResultTypeName`), and the `Text` to write after the `|`:
  `Round()` when nothing is left to write, `Round(` when arguments follow. The result type is `null` when it depends
  on an argument, as for `Greatest`. Functions that reject the pipe (`Now`, `Join`) are never listed.

A UI combines the two: pick a node from the tree, ask `After(node.Type)`, and repeat with the result type.
To offer values for an argument, filter the properties with `match.Parameters[i].Accepts(property type)`. A literal-only
argument (`IsLiteral`, as the index of `ElementAt`) accepts no type: the UI asks for a literal instead.

```csharp
FunctionCatalog.After(typeof(decimal));                 // Round() → decimal, Round(an integer) → decimal, Greatest(a number) → ?, …
FunctionCatalog.After(typeof(List<int>));               // Sum() → int, Average() → double?, First() → int, OrderBy(…) → IOrderedEnumerable<int>, …
FunctionCatalog.After(typeof(IOrderedEnumerable<int>)); // … and ThenBy(…), ThenByDescending(…)
```

`After` follows the same rules as the parser: with valid arguments, a match parses and declares the result type it
reports. The
categories are `Aggregation`, `Element`, `Ordering`, `Math`, `String`, `Date` and `Null`, set with
`[SelectorToken(…, Category = FunctionCategory.Math)]`. A custom function that doesn't set one is `Other`.

### Completing a selector as it's typed

The tree starts at the root and `After` knows only a type, so neither says what follows a function whose result is
an object (`Reviews|First()|`). `filter.Complete<T>(prefix)` answers that for any text typed so far, under a member
filter (decision 057). It answers one step: what can be written next.

```csharp
var next = filter.Complete<Product>("Reviews|First()|St");
// next.Prefix    "Reviews|First()"   (parsed under the filter)
// next.Separator SelectorSeparator.Pipe
// next.Partial   "St"                (not used to narrow: match it against Members[i].Name in the UI)
// next.ChainType ProductReview
// next.Members   Stars (MemberType int, ChainType int), Customer, CreatedAt, …
// next.Functions Coalesce, …         (FunctionMatch, as After returns them; Text "Coalesce(")

filter.Complete<Product>("Reviews.");  // Stars: MemberType int, ChainType IEnumerable<int>, IsCollection; no functions
filter.Complete<Product>("");          // the root's members
```

- The text is split at its last `|` or `.` outside parentheses and string literals. After `|` come members and
  functions, after `.` members only, and with no separator the root's members.
- The chain's type comes from parsing the prefix, so it's known even when a function's catalog `ResultType` is
  `null`: after `Deleted|Coalesce(Created)|` the members of `DateTime` follow.
- A member is listed only when the prefix with it parses under the filter, so a rule that depends on the source
  (`MemberContext.Source`) gives the same answer as a request. `Text` is what to write (`@True` for a name that reads as
  a literal); `MemberType` is the property's own type, `ChainType` the type of the whole chain with it. A function's
  `Text` is `Name()` or `Name(`, so a UI inserts it as is.
- A prefix that doesn't parse throws `SelectorParseException`; a hidden member in it reads as "not found".
- `Complete` never sees a function set. `filter.CompleteWith<T>(prefix, sets)` answers the same with the sets turned
  on, and each `FunctionMatch.Set` says where the function comes from (see "Function sets").
- **Inside arguments, arithmetic and groups** (decision 069), the selector being completed is the one the text ends
  in: the current argument (after the last `(` or `,`) or operand (after the last `+ - * /`), split as above.
  - An operand, or a group's content, is read against the root.
  - An argument is read against the function's argument scope: the root for most functions, the elements of the
    piped collection for the ordering and aggregate functions.
  - `Argument` names the innermost function: its descriptor, the argument's `Index` as written, the `ScopeType`, and
    the `Constraints` at that position (the piped value counted).
  - Where only a literal fits (`Reviews|ElementAt(`), or the scope isn't known (`Price|Sum(`), nothing
    is offered.
  - Only the selector being completed, and each open function and its piped value, are parsed. Earlier arguments
    are checked when the whole selector is.

  ```csharp
  var next = filter.Complete<Product>("Reviews|OrderByDescending(Cre");
  // next.Partial "Cre"; next.Members Stars, CreatedAt, …;
  // next.Argument.Function.Name "OrderByDescending", Index 0, ScopeType ProductReview
  filter.Complete<Product>("Reviews|Sum(Stars * Cr");       // the review's members again
  filter.Complete<Product>("(Price + 1)|");                          // functions after a decimal
  ```
- **Inside a string literal**, `InStringLiteral` is `true`, `Partial` is the text after the quote, and nothing is
  offered; `Argument` still names the function, so a UI can offer a date picker inside `DateTime("`.
- **Operators** (decision 079). When the text ends with a whole operand whose type is known, `Operators` lists the
  binary operators that can follow it, each an `OperatorMatch` with its `Text` and `Kind` (`Arithmetic`,
  `Comparison`, `Logical`). The list is `OperatorCatalog.After(type)` for the operand's type, adjusted to where the
  operand sits:
  - after a comparison, no comparison is offered, since comparisons don't chain: `Price > 1` offers `+ - * /` and
    `&& ||`;
  - `&&` and `||` are offered once the expression so far is a `bool`, whatever the last operand's type
    (`Stock == null`);
  - nothing is offered while a name is half typed (`Pri`), after an operator (`Price > `), on a collection, or for
    an operand the filter hides.

  ```csharp
  filter.Complete<Product>("Price").Operators;              // + - * /  == != < > <= >=
  filter.Complete<Product>("Price > 1 && IsActive").Operators; // == != && ||
  OperatorCatalog.After(typeof(string));                // == !=
  ```
- `filter.Complete(Type root, prefix)` is the same for a root known only at run time. `MemberFilter.All.Complete<T>` is
  unfiltered.

### Member filters

The tree lists everything the grammar can reach. A database can't translate all of it (`DateTime.Ticks`,
`TimeSpan.Hours` on SQLite), and some members shouldn't be reachable by a client at all. A `MemberFilter` decides which
members are offered and accepted (decision 042). The same filter hides members from the tree and rejects them when a
selector is parsed:

```csharp
var filter = MemberFilter.Portable.Hide<Person>(p => p.PasswordHash);

new PropertiesExplorer<Person>().ExplorePropertiesTree(4, filter);   // the hidden members and their subtrees are left out
filter.Parse<Person>("Created.Ticks");                               // SelectorParseException: "Property 'Ticks' was not found on type 'DateTime'."
```

- `MemberFilter.All` allows everything. It's the default everywhere, so the tree and parsing are unchanged without a filter.
- `MemberFilter.Portable` only restricts the framework date and time types, `Guid` and `decimal`, and only to the
  members that filter correctly on SQLite, SQL Server and PostgreSQL. `DateTime`: `Year`, `Month`, `Day`, `Hour`,
  `Minute`, `Date`, `DayOfYear`. `DateOnly`: `Year`, `Month`, `Day`, `DayOfYear`. `DateTimeOffset`, `TimeOnly` and
  `TimeSpan`: none, since SQLite translates none of their members. `Guid` (`Variant`, `Version`) and `decimal` (`Scale`):
  none, since no provider translates them. Your own types are left alone. The list comes from a probe against the
  three providers (`tests/Steverzag.ProviderTests`).
  - **One date/time member deep** (decision 044): a date/time member can't be read from a value that another date/time
    member produced. `CreatedAt.Date` is allowed; `CreatedAt.Date.Hour`, `CreatedAt.Date|Year` and
    `(CreatedAt.Date)|Year` are not (the reason is "Property 'Hour' on 'DateTime' is not allowed after 'Date'."). Translation depends on
    the database type of the value: on SQL Server `Date` is a SQL `date`, and `DATEPART(hour, …)` on a `date` is an
    error. A function result starts afresh, so `CreatedAt|AddDays(1)|Year` is checked by type only, and no
    probe covers members read from a function result.
  - **Whole values aren't members**, so no filter can restrict them. On SQLite, a `DateTimeOffset` or `TimeSpan`
    property supports `==` but not `>`/`<` (not translated) or ordering (`NotSupportedException`). Every other check
    of the five types (`==`, `>`, `<`, ordering) works on all three providers. QueryShaper rejects ordering on such
    types with its `UnsortableTypes` option (query-shaper.md, decision 045).
  - For one known provider, the EF add-on has a preset per provider with more members (`ProviderMemberFilters`, see
    query-shaper.md).
- Typed rules (decision 043) name the members with lambdas, so they can't hit another type by accident:
  - `Hide<T>(x => x.A, …)` hides members of `T`. `Only<T>(x => x.A, …)` makes them the only members reachable on `T`.
    Either way, other types are left alone.
  - `For<T>(r => r.Hide(…).Only(…))` groups several rules for one type.
  - A rule on `T` also covers types derived from `T`, but not `T`'s base types.
  - The lambda must read one property of its parameter directly (`x => x.Name`). For a nested type, write a rule
    for that type: `For<Address>(…)`, not `x => x.Home.Street`.
  - Hiding a navigation also hides everything behind it.
  - Rules compose and the strictest wins: `Hide`s add up, and two `Only` lists on one type intersect.
- For many entities, put one rules class next to each one and collect them at startup:
  ```csharp
  public sealed class CustomerMemberRules : MemberRules<Customer>
  {
      public override void Configure(MemberRulesBuilder<Customer> rules) => rules
          .Hide(c => c.PasswordHash)
          .Hide(c => c.CreditLimit);
  }

  MemberFilter.Portable.Apply(new CustomerMemberRules(), new AuditLogMemberRules());   // explicit, no reflection
  MemberFilter.Portable.ApplyFromAssembly(typeof(Program).Assembly);                   // every concrete MemberRules<T> with a public parameterless constructor
  ```
- `Except(hide)` and `Only(allow)` take a predicate, for rules no lambda can name, such as
  `Except((_, p) => p.IsDefined(typeof(SensitiveAttribute)))`. Every method returns a new filter. The predicate receives
  the type the member is read from and the `PropertyInfo`. That type is the underlying type for a nullable (`DateTime`,
  not `DateTime?`) and the element for a collection projection (`Line` in `Lines.When`). A predicate that only checks
  `property.Name` applies to every type with a member of that name.
- `Except(Func<MemberContext, bool>)` and `Only(Func<MemberContext, bool>)` also see where the value came from.
  `MemberContext` has `Type` and `Property`, plus `Source` and `SourceType`: the property the value was read from and
  the type it was read on. Both are `null` when the member is read on the root, on a function result or on a literal.
  The source carries across `|` and out of a parenthesized group, so `Main.When`, `Main|When` and `(Main)|When` all
  see `Main`. In the tree, a node's source is its parent. For example, `Except(c => c.Source?.Name == "Address")`
  hides everything behind any `Address` property.
- `Parse<T>(selector)` parses in the generic form and checks every property path in it: the head, after a pipe, in a
  function argument, in arithmetic and inside an ordering argument. The error has the usual position and token.
  Other parse errors are reported first.
- **A hidden member is reported exactly like a missing one** (decision 047): "Property 'Ticks' was not found on type
  'DateTime'.", so a client can't tell that it exists. The case hint ("Property names are case-sensitive: …") never
  names a hidden member, and the filter is checked with the same `MemberContext` as the member itself, so rules on
  `Source` are respected too. The real reason ("Property 'Ticks' on 'DateTime' is not allowed.", or "… is not
  allowed after 'Date'.") is the error's `InnerException`, for logs and debugging.
- The filter only applies inside `Parse<T>`. A plain parse (`PropertySelector<T> s = "…"`) and the non-generic form
  don't check members.

## Internals map

| Area | Location |
|---|---|
| Core records, implicit `string` conversion | `PropertySelector.cs`, `FunctionPropertySelector*.cs` |
| String pre-scan, expression entry | `PropertySelectorUtils.cs`, `ArithmeticSelectors/` (tokenizer → parser, arithmetic and conditions), `ConditionSelectors/` (condition nodes, type rules, builder) |
| Function dispatch | `Registration/SelectorRegistry.cs`, `FunctionSet.cs`, `BuiltInFunctions.cs`, `SelectorTokenAttribute.cs` |
| Function metadata | `Metadata/FunctionCatalog.cs`, `Signatures/IFunctionSignatures.cs` |
| Literals | `ValueSelectors/ValueSelectorFactory.cs`, `LiteralSelector.cs` |
| Coalesce | `NullSelectors/` |
| Member access building | `SelectorExpressions.cs`, `SelectorImplementations/MethodInfos.cs` |
