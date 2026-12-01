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
PropertySelector<Person> avgId  = "Phones.Id|$FN_AGGR_AVG";             // p => p.Phones.Select(x => x.Id).Average()
PropertySelector<Person> calc   = "(Salary + 100) * 2";                 // arithmetic
PropertySelector<Person> pow    = SelectorDefaults.MathPower + "(2, 2)";// function with arguments
PropertySelector<Person> round  = "Salary|$FN_MATH_ROUND(2)";           // piped: Math.Round(p.Salary, 2)
PropertySelector<Person> lit    = "42";                                 // literal value
PropertySelector<Person> since  = "$FN_DT_DATEONLY(\"2024-01-01\")";    // date literal

Expression body = avgId.PropertyAccess(parameter);
```

## Grammar

This section is the specification of the selector language, **grammar 0.3**, for the next PropertySelectors release
(grammar 0.2 shipped with `0.2.0-preview`; 0.3 changes declared and built types through
[null propagation](#null-propagation)). What it promises across versions is set by decision 032: for any selector that parses, whether it
parses, its value, its declared and built types, its `ToString()` round trip and the type and position of its errors
are contract; new functions and new meanings for text that's rejected today are additive. Both forms (generic and
non-generic) follow the same grammar.

### Syntax

In EBNF, with whitespace rules below. A selector is read in this order: an exact number literal first, then
arithmetic, then a chain (see "Which rule applies").

```ebnf
selector   = empty | number | arithmetic | chain ;
empty      = "" ;                                   (* the root itself *)

chain      = part , { "|" , step } ;
part       = function | literal | path ;
step       = function | path ;                      (* a literal can't follow "|" *)
path       = name , { "." , name } ;
name       = [ "@" ] , identifier ;                 (* matched exactly against a public instance property *)
identifier = ( letter | "_" ) , { letter | digit | "_" | mark | connector | format } ;
                                                    (* a C# identifier; Unicode letters count *)
function   = token , [ "(" , [ argument , { "," , argument } ] , ")" ] ;
token      = "$" , { character - "(" } ;            (* built-ins and registered tokens start with "$FN_" *)
argument   = selector - empty ;                     (* resolved against the scope root *)

literal    = number | boolean | string ;
number     = [ "-" ] , digits , [ "." , digits ] , [ ( "e" | "E" ) , [ "+" | "-" ] , digits ] ,
             [ "L" | "l" | "m" | "M" ] ;
digits     = digit , { digit } ;
boolean    = "true" | "false" ;                     (* any case *)
string     = '"' , { character - '"' | '""' } , '"' ;

arithmetic = sum ;
sum        = product , { ( "+" | "-" ) , product } ;
product    = unary , { ( "*" | "/" ) , unary } ;
unary      = "-" , unary | primary ;
primary    = group , { "|" , step } | operand ;
group      = "(" , sum , ")" ;
operand    = chain ;                                (* with no "+ - * /" outside quotes and parentheses *)
```

Date and time literals are functions (`$FN_DT_DATETIME("…")`), so they need no rule of their own.

### Which rule applies

1. **A selector that is exactly a number literal is that literal**, so `-3` and `1e-3` aren't arithmetic.
2. **A selector is arithmetic** when it has a `+`, `-`, `*` or `/` outside quoted strings and parentheses, or when
   it starts with `(`. `$FN_DT_ADDDAYS(Created, -3)` isn't arithmetic: the `-` is inside parentheses.
3. **Otherwise it's a chain**, split at every `|` outside quoted strings and parentheses. Each part is, in order:
   a **function** if it starts with `$` (an unregistered token is "Unknown function", never a property); a
   **literal** if it's a whole string, boolean or number literal; otherwise a **path**. A leading `@` on a name
   makes it a path segment even when it reads as a literal (`@True`).
4. **A literal can only start a chain** (decision 033). After `|` it's rejected, because it would discard the value
   before it: `Age|5` and `Name|"x"` are "A literal can't follow '|': it would discard the value before it.",
   positioned at the literal. At the head it can be piped as usual (`5|$FN_MATH_SQRT`, `"ab"|$FN_STR_LENGTH`), and
   a property named like a literal is reached with `@` (`Inner|@True`).
5. **A group can only start a selector.** `(Age + 1)|$FN_MATH_ROUND` is allowed; `Age|(Age + 1)` is rejected.

### Precedence and associativity

| Binds | Construct | Notes |
|---|---|---|
| tightest | `.` | member access inside one path |
| | `\|` | `A + B\|$FN_X` is `A + (B\|$FN_X)`; `-Age\|$FN_MATH_SQRT` is `-(sqrt(Age))` |
| | unary `-` | `--3` is `3` |
| | `*` `/` | left-associative |
| loosest | `+` `-` | left-associative: `Amount - 3 - 2` is `(Amount - 3) - 2` |

A `-` directly before a number, where an operand is expected, is part of the number: `2 * -3` and `- 3` hold the
literal `-3`. Anywhere else, a `-` where an operand is expected is negation.

### Whitespace

Allowed, and ignored, at both ends of a selector, around `|`, around operators, around `,` and inside a group's
parentheses. Not allowed inside a name, a number, a token, or between a token and its `(`:
`$FN_MATH_MAX (Age, 1)` is "No space is allowed between a function and its '(': write '$FN_MATH_MAX('.", at the space, also inside arithmetic and arguments. A selector made only of whitespace is rejected
(it's an empty part), while the empty string is the root itself.

### Functions and arguments

- The `(` after a token opens the arguments, and the **last** `)` of the part closes them. Nothing but whitespace
  may follow it: `$FN_MATH_MAX(Age, 1)x` is "Unexpected 'x' after the closing ')'"; `$FN_ELM_FIRST.Number` and
  `$FN_ELM_FIRST(…).Number` are "A member can't follow a function with '.'" (use `|`).
- Arguments are split at `,` outside quoted strings and parentheses. An empty argument (`f(a,,b)`) is rejected.
  Empty parentheses are the same as none: `Items|$FN_AGGR_COUNT()` ≡ `Items|$FN_AGGR_COUNT`.
- Each argument is a full selector, resolved against the scope root (decision 031), except the ordering functions,
  whose arguments resolve against the collection's element. The piped value is the first argument (decision 016).

### Size and depth

A selector longer than `SelectorLimits.MaxLength` (default 2,000 characters) or deeper than `SelectorLimits.MaxDepth`
(default 32) is rejected before it's built; see [Limits](#limits).

### Names

A path is checked when the selector is parsed, in both forms, before any property is looked up:
- Each name is an `identifier` (above), optionally escaped with `@`. Anything else is rejected at the character:
  `Age#` is "Unexpected character '#' in a property name.", `Inner . Value` is "A property name can't contain
  whitespace.", `Age()` is "'(' can't follow a property name: only a function ('$FN_…') takes arguments.", and
  `Inner.1st` is "A property name can't start with a digit."
- An empty name (`.Age`, `Inner.`, `Age..Age`) is "Empty property name: '.' must sit between two names."
- A part that starts like a number but isn't one is a malformed number, not a name: `1.` and `.5` are "'1.' isn't a
  valid number. A '.' needs a digit on both sides ('0.5', '1.0').", `1e` names the missing exponent digits, and
  `0x10` or `1_000` are "'0x10' isn't a valid number."

### Constructs

| Construct | Form | Example |
|---|---|---|
| Property path | `Name(.Name)*`. Any public instance property works, including properties of value types, so date parts are plain paths. Fields are not members, in either form, so a `ValueTuple`'s `Item1` or a struct's public field can't be selected. On a nullable struct, a member that `Nullable<T>` doesn't have is read from `T` and the result is lifted to nullable: `Deleted.Year` is `int?`, and it's null when `Deleted` is (it builds `x.Deleted == null ? null : (int?)x.Deleted.Value.Year`). `Value` and `HasValue` keep their usual meaning. Through a nullable navigation (`Category? Parent`), a value is lifted the same way: `Category.Parent.Id` is `int?` (see [Null propagation](#null-propagation)). | `Address.City`, `Created.Year`, `Deleted.Year` |
| Pipe / chain | `part\|part\|…`. A pipe separates two selectors. Each part applies to the previous result: it's resolved against the piped value's type exactly as if that type were the root. A property after a function goes after a pipe, because `.` is only for navigation inside a path. See [Dot and pipe](#dot-and-pipe). | `Phones.Id\|$FN_AGGR_SUM`, `Phones\|$FN_ELM_FIRST\|Number`, `Created\|$FN_DT_ADDDAYS(3)\|Year` |
| Function | `$FN_<NAME>` or `$FN_<NAME>(arg, …)`. Arguments are selectors themselves, resolved against the scope root. A function gets its subject from the pipe or from its first argument; see [Piped and static forms](#piped-and-static-forms). | `$FN_STR_SUBSTRING(0, 3)`, `Price\|$FN_MATH_ROUND(2)` |
| Number literal | Read with the invariant culture on every machine (decision 017). An integer is `int`, or `long` if it doesn't fit. A `.` or an exponent makes it `double`. The suffix `L` gives `long` and `m` gives `decimal`. A minus sign in front of a number is part of it. A number that doesn't fit its type is rejected. | `55`, `-3`, `1.5`, `1e-3`, `5L`, `9.99m` |
| Boolean literal | `true` / `false`, in any case. A property with one of these names is written with the `@` escape (`@True`). | `true` |
| String literal | `"quoted string"`. Everything between the quotes is text, including `\| + - * / ( ) ,`. Write a `"` inside as `""`. | `"Hi"`, `"n/a"`, `"say ""hi"""` |
| Date/time literal | A constructor function taking one quoted string, read with the invariant culture and checked when the selector is parsed. A date-time keeps its kind (a trailing `Z` stays UTC). | `$FN_DT_DATETIME("2025-01-31T08:30:00")`, `$FN_DT_DATEONLY("2025-01-31")`, `$FN_DT_TIMEONLY("08:30")` |
| Arithmetic | `+ - * /`, unary `-`, parentheses. Operands are paths, literals or chains, and `\|` binds tighter than every operator (`A + B\|$FN_X` is `A + (B\|$FN_X)`), unary `-` included (`-4\|$FN_MATH_SQRT` is `-(sqrt(4))`). Any operand can be piped, a literal too (`Age + 2\|$FN_MATH_POW(3)`, `Age + "ab"\|$FN_STR_LENGTH`), and whitespace is allowed around `\|`. A parenthesized group can start a chain (decision 026), and a selector wrapped entirely in parentheses is arithmetic too. Operands must be numeric; dates and durations go through the date functions (decision 027). Both operands are widened to their common type, which is the result type (`Quantity + 1` → `int`, `Price * 3` → `decimal`, nullable if either operand is). | `Amount - 3 - 2`, `(Age + 1)\|$FN_MATH_ROUND` |

**Reserved character.** `:` is reserved outside quoted strings (decision 031), for a possible way to name a chain
value later. An unquoted `:` anywhere, in either form, is a `SelectorParseException`: "':' is reserved; write it
inside a quoted string to use it as text." Inside quotes it's ordinary text (`"a:b"`, `$FN_DT_TIMEONLY("08:30")`).

**Reserved prefix.** A part that starts with `$` is always a function (decision 030.3), never a property lookup. If no
function is registered under that token, it's "Unknown function '…'", in either form and wherever the part appears
(head of a chain, after `|`, in arithmetic, as an argument). Tokens are case-sensitive; a token that matches a
registered one except for case says so: "Unknown function '$fn_str_trim'. Function names are case-sensitive:
'$FN_STR_TRIM'."

**Case.** Property names are case-sensitive in both forms (decision 030.2): `age` doesn't find `Age`, and two
properties that differ only by case (`Code`, `code`) are two properties. A name that matches a public property
except for case says so: "Property 'age' was not found on type 'Item'. Property names are case-sensitive: 'Age'."
Only public instance properties are members; a property hidden with `new` resolves to the most derived one.

**Escaping a name.** A leading `@` on a name segment makes it a property name, never a literal (decision 030.4), as
with C# verbatim identifiers. It's needed only for a property named like a boolean literal (`True`, `false`), which
would otherwise be read as `true`/`false`; on any other name it's allowed and changes nothing (`@Age` ≡ `Age`). It
works on any segment and anywhere a property can appear: `@True`, `Inner.@True`, `Inner|@True`, `@True + 1`,
`$FN_MATH_MAX(@True, 1)`. `ToString()` keeps it. A `@` with no name after it (`@`, `@@True`, `Inner.@`) is "'@' must
be followed by a property name."; an unknown escaped name is reported without the `@` ("Property 'Missing' was not
found", positioned at the name).

`SelectorLiteral.Format(value)` writes any of these literals from a .NET value (`int`, `long`, `double`, `float`,
`decimal`, `bool`, `string`, `DateTime`, `DateOnly`, `TimeOnly`). Use it instead of building literal text by hand.
Values typed by end users should travel as filter values (QueryShaper's `ConditionNode.Value`), not inside selector text.

All tokens are constants on `SelectorDefaults`. Prefer those constants to string literals in your code.

### Dot and pipe

`.` and `|` mean different things (decision 022):

- **`.` navigates** inside one property selector: `Address.City`, `Phones.Number`, `Created.Year`. It's plain member
  access, with projection over collections and lifting over nullable structs, so it always translates.
- **`|` separates two selectors.** You need it wherever the next step isn't a member of the previous one: a function
  (`Phones|$FN_AGGR_COUNT`), or a property after a function (`Phones|$FN_ELM_FIRST|Number`,
  `Created|$FN_DT_ADDDAYS(3)|Year`, `Nickname|$FN_COALESCE(Name)|Length`).
- **A selector after `|` is resolved against the piped value**, exactly as it would be against a root of that type.
  So `Address|City` builds the same as `Address.City`, and a collection piped into a property projects:
  `Phones|Number` builds `Phones.Number`. Both are allowed, but `.` is the preferred way to write navigation.
- **At the start of a part, a collection's own members come first** (decision 023). A property is looked up on the
  value itself, and only if it isn't there, on its elements, which projects. So on an `IGrouping<K, T>`, `Key` is the
  grouping's key and `Quantity` projects the rows. On a piped `string[]`, `Names|Length` is the array's length, and
  `Phones|Count` is the list's `Count`. **Inside a dotted path**, a collection always projects: `Names.Length` is
  each name's length (`IEnumerable<int>`). So when a collection and its elements have a member with the same name,
  `Names|Length` and `Names.Length` mean different things. To count elements, prefer `$FN_AGGR_COUNT`.
- **`.` after a function is rejected**, and the message shows the piped form. `$FN_ELM_FIRST.Number` gives
  "A member can't follow a function with '.'. Write it after a pipe: '$FN_ELM_FIRST|Number'.", and
  `$FN_DT_ADDDAYS(3).Year` gives the same message with `'$FN_DT_ADDDAYS(3)|Year'`.
- Function **arguments** follow a different rule: they resolve against the scope root, not the piped value
  (see [Piped and static forms](#piped-and-static-forms)).

## Function catalog

| Family | Tokens |
|---|---|
| Aggregation | `AGGR_COUNT`, `AGGR_LONG_COUNT`, `AGGR_COUNTDISTINCT`, `AGGR_SUM`, `AGGR_AVG`, `AGGR_MIN`, `AGGR_MAX` |
| Element | `ELM_FIRST`, `ELM_LAST`, `ELM_ATINDEX` |
| Ordering | `ORDER_ASC`, `ORDER_DESC`, `THEN_ORDER_ASC`, `THEN_ORDER_DESC` |
| Math | `MATH_CEILING`, `FLOOR`, `ROUND`, `TRUNCATE`, `SIGN`, `POW`, `SQRT`, `EXP`, `LOG`, `LOG10`, `SIN`, `COS`, `TAN`, `ASIN`, `ACOS`, `ATAN`, `ATAN2`, `MAX`, `MIN` |
| String | `STR_LENGTH`, `TOUPPER`, `TOLOWER`, `TRIM`, `TRIMSTART`, `TRIMEND`, `SUBSTRING`, `INDEXOF`, `REPLACE`, `CONTAINS`, `STARTSWITH`, `ENDSWITH`, `CONCAT`, `JOIN`, `COMPARE`, `ISNULLOREMPTY`, `ISNULLORWHITESPACE` |
| Date | `DT_DATETIME`, `DATEONLY`, `TIMEONLY` (literals), `DT_ADDYEARS`, `ADDMONTHS`, `ADDDAYS`, `ADDHOURS`, `ADDMINUTES`, `ADDSECONDS`, `ADDMILLISECONDS`, `DT_DIFFYEARS`, `DIFFMONTHS`, `DIFFWEEKS`, `DIFFDAYS`, `DIFFHOURS`, `DIFFMINUTES`, `DIFFSECONDS`, `NOW`, `UTCNOW`, `NOWOFFSET`, `UTCNOWOFFSET`, `TODAY`. The family is meant to grow (decision 017.9; roadmap). |
| Null handling | `COALESCE` |

Each `DT_ADD*` accepts only the date types that have that method: `ADDYEARS`, `ADDMONTHS` and `ADDDAYS` take `DateTime`,
`DateTimeOffset` and `DateOnly`; `ADDHOURS` and `ADDMINUTES` take `DateTime`, `DateTimeOffset` and `TimeOnly`;
`ADDSECONDS` and `ADDMILLISECONDS` take `DateTime` and `DateTimeOffset`. `THEN_ORDER_*` needs an ordered collection, so
it follows `ORDER_ASC` or `ORDER_DESC`. Both are checked when the selector is parsed (decision 035).

**Date differences** (decision 065). `DT_DIFFDAYS`, `DT_DIFFHOURS`, `DT_DIFFMINUTES` and `DT_DIFFSECONDS` give the
time elapsed from a start to an end, as a `double`, fractions included: `ShippedAt|$FN_DT_DIFFDAYS(CreatedAt)` is
`(ShippedAt - CreatedAt).TotalDays`, the same as `$FN_DT_DIFFDAYS(ShippedAt, CreatedAt)`, and is negative when the
end comes first. Both sides must be the same type: two `DateTime`, two `DateTimeOffset` (compared as instants,
whatever their offsets) or two `DateOnly` (whole days, through `DayNumber`). `TimeOnly` isn't accepted, since a time
of day has no direction across midnight. If either side is nullable the result is `double?`, `null` when either is.
Arithmetic stays numeric (decision 027), so `ShippedAt - CreatedAt` is rejected with a pointer to these functions.
For an age, start from now: `$FN_DT_UTCNOW|$FN_DT_DIFFDAYS(CreatedAt)` on a `DateTime`, and
`$FN_DT_UTCNOWOFFSET|$FN_DT_DIFFDAYS(CreatedAt)` on a `DateTimeOffset`. `NOWOFFSET` and `UTCNOWOFFSET` are
`DateTimeOffset.Now` and `DateTimeOffset.UtcNow`.

```csharp
PropertySelector<Shipment> transit = "DeliveredAt|$FN_DT_DIFFHOURS(ShippedAt)";   // double? if DeliveredAt is nullable
PropertySelector<Order> age = "$FN_DT_UTCNOWOFFSET|$FN_DT_DIFFDAYS(CreatedAt)";   // CreatedAt is a DateTimeOffset
```

`DT_DIFFWEEKS` is the same, divided by 7.

**Complete months and years** (decision 066). `DT_DIFFMONTHS` and `DT_DIFFYEARS` count whole units, as an `int`
(`int?` with a nullable side): the calendar months from start to end, less one while the end's day of the month and
time of day haven't reached the start's. Years are complete months / 12. So an age or a tenure reads as people
expect, and a negative span counts toward zero:

| Start → end | `DIFFMONTHS` | `DIFFYEARS` |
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
PropertySelector<Customer> age = "$FN_DT_TODAY|$FN_DT_DIFFYEARS(BirthDate)";        // BirthDate is a DateTime
PropertySelector<Subscription> tenure = "$FN_DT_UTCNOWOFFSET|$FN_DT_DIFFMONTHS(StartedAt)";
```

Only PostgreSQL translates a date subtraction. SQL Server and SQLite need `UseDateDifferenceTranslation()` from the
EF add-on. Even with it, SQLite has no difference of any unit on a `DateTimeOffset`, and only months and years on a
`DateOnly`. Complete months and years are built from date parts, so on a `DateOnly` they need no fallback anywhere. See `query-shaper.md` → "Date differences per provider".

**Aggregate result types** follow `Enumerable`'s overload for the element type, and the selector's `Type` matches
the expression it builds. `AGGR_MIN`, `AGGR_MAX` and `AGGR_AVG` first lift a non-nullable value element to its
nullable form (`Numbers.Select(x => (int?)x).Max()`), so **an empty collection gives `null`**, both in memory and
in SQL (decision 014):

| Function | Element type → result |
|---|---|
| `AGGR_COUNT`, `AGGR_COUNTDISTINCT` | `int` (`AGGR_LONG_COUNT`: `long`). `AGGR_COUNTDISTINCT` counts distinct **non-null** values, like SQL's `COUNT(DISTINCT x)`, so `[1, null, 1, 2]` gives 2 in memory and in SQL (decision 020). |
| `AGGR_SUM` | the element type: `int` → `int`, `decimal?` → `decimal?`, … An empty collection sums to 0. |
| `AGGR_MIN`, `AGGR_MAX` | the nullable element type: `int` → `int?`, `decimal?` → `decimal?`, … |
| `AGGR_AVG` | `int`, `long`, `double` → `double?`; `float` → `float?`; `decimal` → `decimal?` (nullable elements give the same) |
| `AGGR_MIN`, `AGGR_MAX` on other comparable types | `DateTime` → `DateTime?` (any value type is lifted); reference types such as `string` stay as they are, through the generic overload |

`AGGR_SUM` and `AGGR_AVG` support the numeric types `int`, `long`, `float`, `double` and `decimal`, and their nullable
forms. Anything else is rejected by their signature, which takes "a collection of numbers", with the collection type as
written: "$FN_AGGR_AVG must be applied to a collection of numbers, not a List<TimeSpan>: '$FN_AGGR_AVG'." (or
`List<TimeSpan?>` for a nullable element). It's a `SelectorParseException` in both forms: when parsed in the generic
form, and when built in the non-generic form.

**An aggregate of a per-element value (decision 063).** `AGGR_SUM`, `AGGR_AVG`, `AGGR_MIN` and `AGGR_MAX` also take one
argument, computed on each element and then aggregated, so the value doesn't have to be a property:

```text
Lines|$FN_AGGR_SUM(Quantity * UnitPrice)                 an order's total
Lines|$FN_AGGR_MAX(UnitPrice * 1.21)                     its most expensive line, with tax
Shipments|$FN_AGGR_AVG(Weight|$FN_MATH_CEILING)          a function per element
$FN_AGGR_SUM(Quantity * UnitPrice)|$FN_MATH_ROUND(2)     on a group of lines (QueryShaper's ApplySelect)
```

The argument is read on the element, like an ordering key, and the target can be any collection. It builds
`Lines.Select(x => x.Quantity * x.UnitPrice).Sum()`, which EF Core translates to one SQL aggregate (checked on SQLite,
SQL Server and PostgreSQL). The result type follows the table above with the argument's type in place of the element
type: `Sum` of an `int` expression is an `int`, `Avg` of one a `double?`, and `MIN`/`MAX` lift it to nullable, so an empty
collection still sums to 0 and gives `null` otherwise. `AGGR_SUM` and `AGGR_AVG` need the argument to be an `int`,
`long`, `float`, `double` or `decimal` (or nullable), the types `Enumerable.Sum` takes; a `short` property can be
widened with arithmetic (`Stock * 1`). `AGGR_MIN` and `AGGR_MAX` take any value. Without an argument the four functions
are unchanged, and `AGGR_COUNT` takes none (a "count where" is a different function).

**Math result types.** `ROUND`, `CEILING`, `FLOOR` and `TRUNCATE` use the `Math` overload for the operand type when
there is one, and `double` otherwise (`CEILING` on an `int` → `double`). **On a `decimal` they are exact** and return
`decimal` (decision 024): `Price|$FN_MATH_ROUND(3)` on `0.5015m` is `0.502m`. The other math functions return
`double`, and `SIGN` returns `int`. What each provider translates (measured, see `query-shaper.md` → "Math functions
per provider"): SQL Server translates every math function on every numeric type. SQLite can't translate the four on a
`decimal`; register `UseDecimalMathAsDouble()` there. PostgreSQL can't translate `ROUND` with digits on anything but
a `decimal` (`Reviews.Stars|$FN_AGGR_AVG|$FN_MATH_ROUND(2)`, since the average of an `int` is a `double`), because it
has no `round(double precision, int)`; register `UseDoubleRoundingAsDecimal()` there.

**`MAX` and `MIN`** (decision 025) pick the larger or smaller of two values in the same row. For the largest value
across a collection, use `AGGR_MAX`/`AGGR_MIN`. They're built as a conditional (`a >= b ? a : b`), not as a call to
`Math.Max`, so they translate on every provider: as `CASE WHEN … END` in SQL, including SQL Server before 2022, which
has no `GREATEST`. On SQLite a `decimal` comparison stays exact (EF's `ef_compare`).
- **Type:** the operands' common type, widened as in arithmetic: `MAX(int, long)` → `long`, `MAX(Price, 1)` → `decimal`,
  `MAX(decimal, double)` → `decimal`. Decimals are exact.
- **Nulls are ignored:** `MAX(null, 5)` and `MAX(5, null)` are 5. The result is null only when both operands are, so it's
  nullable only when both operand types are (`MAX(int?, int)` → `int`, `MAX(int?, int?)` → `int?`). To get null whenever
  either is null, coalesce first, or test for null separately.
- **Cost:** each operand appears twice in the SQL, and a nullable one three times. That's free for columns, but an operand
  that is itself a subquery (`Reviews|$FN_AGGR_COUNT`) may be computed more than once per row.
- In memory, `NaN` isn't propagated the way `Math.Max` does it: `MAX(NaN, 1)` is 1. Note that SQL and .NET round halves differently: SQLite rounds
4.5 to 5, and .NET's `Math.Round` gives 4 (to even).

**Declared type (`Type`).** A selector's declared type is either the type of the expression it builds, or `null` when
that can't be known until the expression is built. It is never a different type. In the generic form it is known
when the selector is parsed, function arguments included (decision 018): `$FN_MATH_MAX(Amount, 5.0)` declares `double`
and `Quantity|$FN_MATH_MAX(Views)` declares `long` on a `long` `Views`. In the non-generic form a property has no type
until the expression is built, so anything that depends on one declares `null`. `ToGeneric<T>()` reparses the text
and gives you the types.

`Type` is the whole chain's type. Each part of the chain (the selector itself, then each `ChildSelector` after a `|`)
also has a `PartType`: the type that part alone declares. In `Phones|$FN_AGGR_COUNT` the first part's `PartType` is
`List<Phone>` and `Type` is `int`. Use `Type` unless you are walking the parts yourself.

**Typed function arguments (decision 018).** In the generic form, each argument is parsed in the generic form against
its scope type:
- **The scope root** for almost every function. In `PropertySelector<Order>`, the `Views` in `Quantity|$FN_MATH_MAX(Views)` is read on
  `Order`, the same place it is resolved when the expression is built.
- **The element of the target** for the ordering functions and for `AGGR_SUM`, `AGGR_AVG`, `AGGR_MIN` and `AGGR_MAX`
  with an argument. In `Lines|$FN_ORDER_ASC(Weight)` and `Lines|$FN_AGGR_SUM(Quantity * UnitPrice)`, the argument is
  read on a line. Functions nested inside that argument resolve against the line too.

So an unknown property inside an argument fails **when the selector is parsed** in the generic form ("Property
'Missing' was not found on type 'Order'"). In the non-generic form it still fails when the expression is built.
Structural errors are reported first: a wrong argument count or a rejected pipe gives its own message even if an
argument also names an unknown property.

## Piped and static forms

A function gets the value it works on, its *subject*, in one of two ways (decision 016):

- **Piped:** the subject is the value before the `|`. `Name|$FN_STR_TRIM`, `Price|$FN_MATH_ROUND(2)`.
- **Static:** the subject is the first argument, and the function starts the chain. `$FN_MATH_ROUND(Price, 2)`.

**The rule: the piped value is the first argument.** `Price|$FN_MATH_ROUND(2)` and `$FN_MATH_ROUND(Price, 2)` build
the same expression. To turn one into the other, move the first argument in front of the `|`. Every other argument
resolves against the scope root in both forms, so `Details.Price|$FN_MATH_ROUND(Digits)` reads `p.Digits`, not
`p.Details.Digits`.

| Functions | Piped | Static |
|---|---|---|
| `AGGR_*`, `ELM_*`, `ORDER_*`, `THEN_ORDER_*`, the instance string functions (`STR_LENGTH`, `TOUPPER`, `TOLOWER`, `TRIM*`, `SUBSTRING`, `INDEXOF`, `REPLACE`, `CONTAINS`, `STARTSWITH`, `ENDSWITH`), `COALESCE` | ✅ the usual form | ❌ (at the head of a chain the subject is the root itself, e.g. `$FN_AGGR_COUNT` on a group) |
| every `MATH_*`, `STR_CONCAT`, `STR_COMPARE`, `STR_ISNULLOREMPTY`, `STR_ISNULLORWHITESPACE`, every `DT_ADD*` | ✅ | ✅ |
| `DT_NOW`, `DT_UTCNOW`, `DT_TODAY`, `DT_DATETIME`, `DT_DATEONLY`, `DT_TIMEONLY`, `STR_JOIN` | ❌ rejected | ✅ the only form |

```csharp
"Created|$FN_DT_ADDDAYS(3)"                     // p.Created.AddDays(3); declares DateOnly on a DateOnly
"Name|$FN_STR_TRIM|$FN_STR_CONCAT(\"!\")"        // string.Concat(p.Name.Trim(), "!")
"Reviews.Stars|$FN_AGGR_MAX|$FN_COALESCE(0)|$FN_MATH_MAX(3)"
"Price|$FN_MATH_ROUND(2) * 3"                   // inside arithmetic
```

- **Symmetric functions** (`MATH_MAX`, `MATH_POW`, `STR_CONCAT`, …) follow the same rule: `A|$FN_MATH_MAX(B)` is
  `Math.Max(A, B)`.
- **Don't repeat the subject.** `Inner|$FN_MATH_MAX(A, 1)` is `Math.Max(Inner, A, 1)`, which is one argument too many.
  It's rejected with `SelectorParseException`: "…can't be called with 2 arguments besides the piped value… The piped value
  is its first argument, so 'Inner|$FN_MATH_MAX(…)' means '$FN_MATH_MAX(Inner, …)'."
- **Functions without a subject reject the pipe** when the selector is parsed: "$FN_DT_NOW takes no piped value, but
  'Created' is piped into it. Write it at the start of a chain: '$FN_DT_NOW'." `STR_JOIN` is rejected too, because its
  first argument is the separator, so `Tags|$FN_STR_JOIN(", ")` would mean `string.Join(Tags, ", ")`. Pass the value
  after the separator instead: `$FN_STR_JOIN(", ", Name, Nickname)`.
- **Declared type:** in the generic form the subject's type comes from the chain, so a piped function knows it when
  the selector is parsed (`Day|$FN_DT_ADDDAYS(3)` declares `DateOnly`). Since decision 018 the static form does too,
  because its arguments are typed: `$FN_DT_ADDDAYS(Day, 3)` declares `DateOnly`, and `$FN_MATH_MAX(A, B)` the wider
  of the two types.
- **The chain moves the subject; the arguments stay on the root** (decision 031). Each `|` step works on the value
  before it, but a function's arguments are always read from the scope root, the query's row type. On `AppPerson`,
  `Phones|$FN_ELM_FIRST|Id|$FN_MATH_MIN(Id)` is `Math.Min(p.Phones.First().Id, p.Id)`: the subject is the phone's `Id`,
  and the argument is the person's. To use a value from the chain, put it in the chain (`…|Id|$FN_MATH_MIN(5)`). The
  ordering functions are the exception: their arguments read from the collection's element. (`:` is reserved
  for a possible way to name a chain value in an argument; see the roadmap, Phase 6.)
- **Wherever the chain starts**, arguments resolve against the scope root: after a literal or a function without a
  subject too (decision 030.5). `5|$FN_MATH_MAX(Age)` builds `Math.Max(5, x.Age)`, and `$FN_DT_NOW|$FN_DT_ADDDAYS(Days)`
  builds `DateTime.Now.AddDays(x.Days)`. Inside an ordering function's argument, the scope root is the element.
  The root is the target that `SelectorExpressions.CreateMemberAccess` was given, so a caller that invokes a selector's
  `PropertyAccess` directly, without it, still gets the root only from the piped value.
- `ToString()` writes the form that was parsed.

## Coalesce: a default for null

`$FN_COALESCE` takes its first operand from the pipe, and its arguments are the fallbacks in order (decision 015):

```csharp
PropertySelector<Product> stars   = "Reviews.Stars|$FN_AGGR_MAX|$FN_COALESCE(0)"; // p.Reviews.Select(r => (int?)r.Stars).Max() ?? 0  → int
PropertySelector<Product> touched = "DeletedAt|$FN_COALESCE(CreatedAt)";          // p.DeletedAt ?? p.CreatedAt                   → DateTime
PropertySelector<Item>    first   = "First|$FN_COALESCE(Second, Third, 0)";         // x.First ?? x.Second ?? x.Third ?? 0
```

- Every argument is a selector (a literal, a property, a chain, a function), resolved against the scope root.
  EF translates the result to SQL `COALESCE`.
- Every operand except the last must be able to be null (`Nullable<>` or a reference type). Otherwise the selector is
  rejected, including a non-nullable piped value (`Quantity|$FN_COALESCE(0)` on an `int`), with a
  `SelectorParseException`: when parsed, or when built if the non-generic form only finds out then.
- Types unify like C#'s `??`: numbers widen (`decimal? ?? 0` → `decimal`, `int? ?? long` → `long`), and other types
  must match exactly (`DateTime?` with `DateTime`, an enum with the same enum). The result is nullable only if the last
  operand is.
- Collections can't be coalesced, and the function needs a piped value: `$FN_COALESCE(a, 0)` at the head of a chain
  is rejected.
- **Declared type (`Type`) when the selector is parsed:** exact in the generic form, property fallbacks included
  (decision 018), so a function can be chained after it (`DeletedAt|$FN_COALESCE(CreatedAt)|$FN_DT_ADDDAYS(1)`). The
  rules above are also checked then, so `LastUpdated|$FN_COALESCE(Name)` is rejected when parsed. In the non-generic
  form a property fallback has no type until the expression is built, except that a string subject declares
  `string`. Code that builds the expression first, such as the QueryShaper mapper, still checks the result type.
- Coalesce works inside arithmetic (`A|$FN_COALESCE(0) + 1`). A quoted default can hold any character, with `"`
  written as `""` (`Nickname|$FN_COALESCE("n/a")`), and a date default is a date literal
  (`DeletedAt|$FN_COALESCE($FN_DT_DATETIME("2024-01-01"))`).

## Null propagation

Null propagates through a chain like C#'s `?.` (decision 076, Shapely Shop findings N4 and N6). When a step's input can
be null, the step gives null instead of failing, and a value result becomes nullable. SQL already behaves this way, so
the declared type, the built type, the value in memory and the value from the database agree:

| Selector | Type | When the input is null |
|---|---|---|
| `MaybeAverage\|$FN_MATH_ROUND(2)` (a `double?`) | `double?` | null |
| `Deleted\|$FN_DT_ADDDAYS(1)` (a `DateTime?`) | `DateTime?` | null |
| `$FN_MATH_POW(MaybeQuantity, 2)`, `Created\|$FN_DT_ADDDAYS(MaybeDays)` | `double?`, `DateTime?` | null if any operand is |
| `Description\|$FN_STR_LENGTH` (a `string?`) | `int?` | null |
| `Category.Parent.Id` (`Category? Parent`) | `int?` | null when there's no parent |
| `Reviews\|$FN_ELM_FIRST\|Stars` | `int?` | null when there are no reviews |

- **What can be null:** a `Nullable<T>` value; a property declared with a nullable reference type (`Category? Parent`,
  `string? Description`), read from the C# nullable annotations; anything read through one of those; and the result of
  `ELM_FIRST`, `ELM_LAST` or `ELM_AT` on a collection of objects, which is null when there's no such element. Code
  compiled without nullable annotations is read as not null, as before.
- **What isn't:** a required navigation (`Category Category`), a non-nullable string, a collection, and a value read
  element by element inside a collection unless its own path can be null (`Parts.Next.Id` is `IEnumerable<int?>`).
  `ELM_FIRST` on a collection of values (`Numbers|$FN_ELM_FIRST`) gives the type's default, as `FirstOrDefault` does.
- **Functions that handle null themselves** are called with it, and keep their types: `COALESCE`,
  `STR_ISNULLOREMPTY`, `STR_ISNULLORWHITESPACE`, `STR_CONCAT`, `STR_COMPARE`, `MATH_MAX`, `MATH_MIN` and the `DT_DIFF*`
  family (which already gave a nullable result). A custom function says so with `HandlesNull = true` on
  `SelectorTokenAttribute` or `FunctionOptions`; by default a null piped value gives null without calling it.
- **How it's built:** a null check in front of the step, `x.Optional == null ? null : (int?)x.Optional.Id`. EF Core
  translates it on SQLite, SQL Server and PostgreSQL.
- `MemberFilter.Next`, `FunctionCatalog.After` and QueryShaper's descriptions report the nullable types, so a UI
  offers `IsEmpty` on these values, and QueryShaper's `OrderNulls` moves them.
- Not covered: an argument that can be null in the string functions (`Name|$FN_STR_SUBSTRING(MaybeIndex)`) still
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
"$FN_MATH_MAX(Amount, $FN_MATH_SQRT(Missing))" → position 35, inside the nested argument
"Amount * 2 3"                               → Unexpected '3': an operator is missing before it. Position 11 in 'Amount * 2 3'.
"Name|$FN_NOPE(1)"                           → Unknown function '$FN_NOPE'. Position 5 in 'Name|$FN_NOPE(1)'.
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
  with the generic form's message. `Selector` is then the property path and `Position` an offset into it, because
  the full text isn't known at that point. A non-numeric property operand is found here too, with `Selector` the
  operation's canonical text (`ToString()`) and `Position` its operator: `Age + Name * 2` reports
  `'Name * 2'`, position 5. A function's type mismatch is found here too, with the generic form's detail: `Selector`
  is the function as written with its piped value when that value is an argument (`Name|$FN_MATH_SQRT`, position 5),
  or the function alone when it's the target (`true|$FN_STR_LENGTH` → `'$FN_STR_LENGTH'`, position 0).

## Limits

Selectors usually arrive from clients, so parsing has two limits (decision 030). Both are checked when the selector
is parsed, and going over either is a `SelectorParseException`:

| Setting | Default | Meaning |
|---|---|---|
| `SelectorLimits.MaxLength` | 2,000 | Characters in the whole selector. Checked before anything else is read. |
| `SelectorLimits.MaxDepth` | 32 (at most `MaxDepthCeiling`, 256) | How deeply the selector nests. |

**Depth** is the depth of the expression the selector builds. A property path counts one level per segment
(`Next.Next.Age` is 3). A function, an arithmetic operation and a negation each count one, plus their deepest operand.
A chain step adds to what it receives: `Name|$FN_STR_TRIM` is 2, and `Age|$FN_MATH_MAX(Next.Age)` is 3. So a flat sum
of 33 terms is too deep, because each `+` wraps the sum before it. Parentheses count one level each, even though they
add nothing to the expression.

Without these limits, a long or deeply nested selector would overflow the stack and end the process, which .NET can't
catch. The limits are global settings, read on every parse. Raising them is allowed, up to the ceiling for depth. A
limit error has no `Position`, and its `Selector` is the whole text.

```
"$FN_MATH_SQRT(" × 32 + "Age" + ")" × 32  → The selector is nested more than 32 levels deep (SelectorLimits.MaxDepth).
a 2,001-character selector               → The selector is 2001 characters long; the limit is 2000 (SelectorLimits.MaxLength).
```

## Back to text: `ToString()`

`ToString()` returns selector text that parses back to an equivalent selector, in either form. Both
forms give the same text, and `ToGeneric<T>()` and `OrderParameters<T>` rely on it. The text is
normalized, not echoed:

- Function arguments are separated by `, `, and a function without arguments has no parentheses
  (`Reviews|$FN_AGGR_COUNT`).
- Arithmetic gets only the parentheses its structure needs: `(A * B) + C` becomes `A * B + C`, while
  `A - (B - C)` keeps its parentheses.
- Literals are written the way `SelectorLiteral.Format` writes them: `42`, `-3`, `5L`, `9.99m`,
  `true`, `"say ""hi"""`. A double always has a `.` or an exponent (`2.0`, `1E+20`), so it reads back
  as a double.
- Date literals keep the text they were written with (`$FN_DT_DATEONLY("2025-01-31")`).
- A function keeps the form it was written in: `Price|$FN_MATH_ROUND(2)` stays piped, and
  `$FN_MATH_ROUND(Price, 2)` stays static.

## Extending: custom functions

A function is a table of overloads (decisions 019 and 034) registered under a token. Use a vendor-scoped token such as
`$FN_ACME_PERCENT`, since a duplicate is rejected. The quickest way is one call at startup (decision 068):

```csharp
using System.Linq.Expressions;
using Steverzag.PropertySelectors;
using Steverzag.PropertySelectors.Registration;

public static class AcmeFunctions
{
    public const string Percent = "$FN_ACME_PERCENT";

    // $FN_ACME_PERCENT(Discount, Total), or piped: Discount|$FN_ACME_PERCENT(Total)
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

`Register(token, signatures, options)` copies the table and makes the function parse in both the generic and the
non-generic form. Calling it again with equal signatures and options does nothing; a different table, or a token
already registered as selector types, throws. `FunctionOptions` holds what the attribute below holds: `Piped`,
`PipedHint`, `Arguments` and `Category`. The test `TableRegistrationTests` registers this same function.

A function can also be written as selector types, which is how the built-in ones are written:

1. Inherit `FunctionPropertySelector<T>` and the non-generic `FunctionPropertySelector`.
2. Expose public constructors `()` and `(List<PropertySelector>)`.
3. Decorate both with `[SelectorToken("$FN_ACME_PERCENT")]`. Set `Category` so UIs can group it.
4. Implement `IFunctionSignatures` in both records, with a static `Signatures` property that returns the table. The
   registry rejects a function without it.
5. At startup, call `SelectorRegistry.RegisterAssembly(typeof(MyFunc<>).Assembly)`.

A signature has:
- **Parameter constraints:** `Any`, `Numeric`, `Integer`, `String`, `Bool`, `DateLike`, `Collection`, `Of(type)`, and
  the literal-only `StringLiteral` and `IntegerLiteral`. A nullable type matches like its underlying type.
  `constraint.Accepts(type)` tells whether a value of that type fits (a literal-only constraint accepts none; check
  `IsLiteral`).
- **`Target`** (default `Any`): what the piped value must be, for functions that work on it (`Collection` for the
  aggregates, `String` for `TRIM`).
- **`Rest`** (optional): the constraint for any number of extra arguments, as in `COALESCE` and `STR_JOIN`.
- **A result rule** `(targetType, argumentTypes) → Type?`. Either type may be `null` when it isn't known yet; return
  `null` then rather than guess.
- **`Bind`**, which receives the arguments and returns the behaviour. It runs when the overload is resolved, so it can
  also validate them, and an exception thrown there is a parse error.

**Overload resolution.** Signatures are matched by argument count, then by constraint. If more than one fits, the
one that is no worse for any argument and better for at least one wins: an exact type beats an implicit conversion
(C#'s implicit numeric conversions, or membership of a kind), which beats `Any`. A tie is an error that names the
candidates. Resolution happens when the selector is parsed if the known types settle it, and otherwise when the
expression is built (the non-generic form with an untyped argument).

**Error messages.** A wrong count says which counts are accepted ("$FN_MATH_ROUND can't be called with 3 arguments:
'$FN_MATH_ROUND(1, 2, 3)'. It takes 1 or 2 arguments."). A wrong type names the argument, what it is, and what was
expected ("$FN_MATH_SQRT: argument 1 ('Name') must be a number, not a string: '$FN_MATH_SQRT(Name)'."), the piped
value ("the piped value 'Name' must be a number") or the target ("$FN_AGGR_SUM must be applied to a collection of
numbers, not a string"). Both are `SelectorParseException`s when the selector is parsed (see "Errors"). In the
non-generic form, where a type is unknown until the expression is built, the signature is resolved again then with
the built types, so a type error found only then is a `SelectorParseException` with the same detail.

Every function has a table. Because `Signatures` is static, the table can be read without creating the selector,
which is what the function metadata for UIs is built on. A selector resolved from text exposes the overload it
picked as `Signature`.

The attribute's `Piped` property says what a piped value means for the function:

| `Piped =` | Meaning |
|---|---|
| `PipedForm.Target` (default) | The piped value is the target the function's overload receives, as for `TRIM` or the aggregates. Functions written before 016 behave this way. |
| `PipedForm.FirstArgument` | The function takes its subject as argument 0. When piped, a placeholder for the piped value is inserted as argument 0, so the same overloads serve both forms. Resolve every argument with `SelectorExpressions.ResolveArgument(target, argument)`, which turns the placeholder into the piped value and resolves the others against the scope root. |
| `PipedForm.Rejected` | The function has no subject, and piping into it is an error. An optional `PipedHint` sentence is added to the message. |

The `Arguments` property says what the arguments are typed against in the generic form (decision 018). It must match
where the function resolves them when the expression is built:

| `Arguments =` | Meaning |
|---|---|
| `ArgumentScope.Root` (default) | The scope root, which is what `SelectorExpressions.ResolveArgument` uses. |
| `ArgumentScope.TargetElement` | The element type of the function's target, for functions that build a lambda over the elements (the ordering functions). If the target isn't a collection, the arguments stay untyped. |

Optionally call `SelectorRegistry.Initialize()` at startup, so the one-time assembly scan doesn't
land on the first request. Duplicate tokens throw.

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

Functions come from `FunctionCatalog` (namespace `Steverzag.PropertySelectors.MetaData`), which reads the registry, so
it includes functions registered from other assemblies:

- `FunctionCatalog.All` lists every registered function, ordered by token. `Find(token)` returns one, or `null`.
  Each `FunctionDescriptor` has the `Token`, the `Category`, the piped form (`Piped`, `PipedHint`), the argument scope
  (`Arguments`), which forms are registered (`HasGenericForm`, `HasNonGenericForm`) and the `Signatures`.
- `FunctionCatalog.After(type)` answers "what can follow a value of this type with `|`?". It returns one
  `FunctionMatch` per overload that accepts the type. A match carries the arguments still to write (`Parameters` and
  `Rest`, without the piped one) and the `ResultType` (with `ResultTypeName`). The result type is `null` when it depends on an argument,
  as for `MATH_MAX`. Functions that reject the pipe (`DT_NOW`, `STR_JOIN`) are never listed.

A UI combines the two: pick a node from the tree, ask `After(node.Type)`, and repeat with the result type.
To offer values for an argument, filter the properties with `match.Parameters[i].Accepts(property type)`. A literal-only
argument (`IsLiteral`, as the index of `ELM_ATINDEX`) accepts no type: the UI asks for a literal instead.

```csharp
FunctionCatalog.After(typeof(decimal));            // MATH_ROUND() → decimal, MATH_ROUND(an integer) → decimal, MATH_MAX(a number) → ?, …
FunctionCatalog.After(typeof(List<int>));          // AGGR_SUM() → int, AGGR_AVG() → double?, ELM_FIRST() → int, ORDER_ASC() → IOrderedEnumerable<int>, …
FunctionCatalog.After(typeof(IOrderedEnumerable<int>)); // … and THEN_ORDER_ASC, THEN_ORDER_DESC
```

`After` follows the same rules as the parser: with valid arguments, a match parses and declares the result type it
reports. The
categories are `Aggregation`, `Element`, `Ordering`, `Math`, `String`, `Date` and `Null`, set with
`[SelectorToken(…, Category = FunctionCategory.Math)]`. A custom function that doesn't set one is `Other`.

### Completing a selector as it's typed

The tree starts at the root and `After` knows only a type, so neither says what follows a function whose result is
an object (`Reviews|$FN_ELM_FIRST|`). `filter.Next<T>(prefix)` answers that for any text typed so far, under a member
filter (decision 057). It answers one step: what can be written next.

```csharp
var next = filter.Next<Product>("Reviews|$FN_ELM_FIRST|St");
// next.Prefix    "Reviews|$FN_ELM_FIRST"   (parsed under the filter)
// next.Separator SelectorSeparator.Pipe
// next.Partial   "St"                      (not used to narrow: match it against Members[i].Name in the UI)
// next.ChainType ProductReview
// next.Members   Stars (MemberType int, ChainType int), Customer, CreatedAt, …
// next.Functions $FN_COALESCE, …           (FunctionMatch, as After returns them)

filter.Next<Product>("Reviews.");  // Stars: MemberType int, ChainType IEnumerable<int>, IsCollection; no functions
filter.Next<Product>("");          // the root's members
```

- The text is split at its last `|` or `.` outside parentheses and string literals. After `|` come members and
  functions, after `.` members only, and with no separator the root's members.
- The chain's type comes from parsing the prefix, so it's known even when a function's catalog `ResultType` is
  `null`: after `Deleted|$FN_COALESCE(Created)|` the members of `DateTime` follow.
- A member is listed only when the prefix with it parses under the filter, so a rule that depends on the source
  (`MemberContext.Source`) gives the same answer as a request. `Text` is what to write (`@True` for a name that reads as
  a literal); `MemberType` is the property's own type, `ChainType` the type of the whole chain with it.
- A prefix that doesn't parse throws `SelectorParseException`; a hidden member in it reads as "not found".
- **Inside arguments, arithmetic and groups** (decision 069), the selector being completed is the one the text ends
  in: the current argument (after the last `(` or `,`) or operand (after the last `+ - * /`), split as above.
  - An operand, or a group's content, is read against the root.
  - An argument is read against the function's argument scope: the root for most functions, the elements of the
    piped collection for the ordering and aggregate functions.
  - `Argument` names the innermost function: its descriptor, the argument's `Index` as written, the `ScopeType`, and
    the `Constraints` at that position (the piped value counted).
  - Where only a literal fits (`Reviews|$FN_ELM_ATINDEX(`), or the scope isn't known (`Price|$FN_AGGR_SUM(`), nothing
    is offered.
  - Only the selector being completed, and each open function and its piped value, are parsed. Earlier arguments
    are checked when the whole selector is.

  ```csharp
  var next = filter.Next<Product>("Reviews|$FN_ORDER_DESC(Cre");
  // next.Partial "Cre"; next.Members Stars, CreatedAt, …;
  // next.Argument.Function.Token "$FN_ORDER_DESC", Index 0, ScopeType ProductReview
  filter.Next<Product>("Reviews|$FN_AGGR_SUM(Stars * Cr");       // the review's members again
  filter.Next<Product>("(Price + 1)|");                          // functions after a decimal
  ```
- **Inside a string literal**, `InStringLiteral` is `true`, `Partial` is the text after the quote, and nothing is
  offered; `Argument` still names the function, so a UI can offer a date picker inside `$FN_DT_DATETIME("`.
- `filter.Next(Type root, prefix)` is the same for a root known only at run time. `MemberFilter.All.Next<T>` is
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
    error. A function result starts afresh, so `CreatedAt|$FN_DT_ADDDAYS(1)|Year` is checked by type only, and no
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
| String pre-scan, arithmetic entry | `PropertySelectorUtils.cs`, `ArithmeticSelectors/` (tokenizer → parser) |
| Function dispatch | `Registration/SelectorRegistry.cs`, `SelectorTokenAttribute.cs` |
| Function metadata | `MetaData/FunctionCatalog.cs`, `Signatures/IFunctionSignatures.cs` |
| Literals | `ValueSelectors/ValueSelectorFactory.cs` |
| Coalesce | `NullSelectors/` |
| Member access building | `SelectorExpressions.cs`, `SelectorImplementations/MethodInfos.cs` |
