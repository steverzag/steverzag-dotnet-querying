# Function notes

The [functions reference](functions.md) lists every built-in function with its forms, arguments and result types. This
page says what they mean where the table can't: edge cases, result-type rules, and what each database runs.

"Each database" means EF Core 10 with SQLite, SQL Server 2022 and PostgreSQL 17, through the QueryShaper provider
packages' presets (`SqlitePresets`, `SqlServerPresets`, `PostgreSqlPresets`). A preset gives some built-ins a version
its database can translate, and refuses the ones it can't, with a 400 instead of a failed query. The provider tests
hold each preset to what's written here. Without a preset, the expression is .NET's, and a database may fail to
translate it.

## Aggregates

`Min`, `Max` and `Average` lift a value element to its nullable form first (`Numbers.Select(x => (int?)x).Max()`), so
**an empty collection gives `null`**, in memory and in SQL. `Sum` of an empty collection is 0.

| Function | Element type → result |
|---|---|
| `Count`, `CountDistinct` | `int` (`LongCount`: `long`). `CountDistinct` counts distinct **non-null** values, like SQL's `COUNT(DISTINCT x)`: `[1, null, 1, 2]` gives 2, in memory and in every database. C#'s `Distinct().Count()` would give 3, and EF translates it as 3 or 2 depending on the query's shape. |
| `Sum` | the element type: `int` → `int`, `decimal?` → `decimal?` |
| `Min`, `Max` | the nullable element type: `int` → `int?`; a reference type such as `string` stays as it is |
| `Average` | `int`, `long`, `double` → `double?`; `float` → `float?`; `decimal` → `decimal?` |

`Sum` and `Average` take `int`, `long`, `float`, `double` and `decimal` elements and their nullable forms. Anything
else is rejected: "Average must be applied to a collection of numbers, not a List<TimeSpan>: 'Average()'."

**An aggregate of a value computed per element.** `Sum`, `Average`, `Min` and `Max` also take one argument, read on
each element and then aggregated:

```text
Lines|Sum(Quantity * UnitPrice)          an order's total
Lines|Max(UnitPrice * 1.21)              its most expensive line, with tax
Shipments|Average(Weight|Ceiling())      a function per element
Lines|Sum(If(Returned, 0, Quantity))     a conditional sum
```

It builds `Lines.Select(x => x.Quantity * x.UnitPrice).Sum()`, which EF Core translates to one SQL aggregate. The
result type follows the table with the argument's type in place of the element type. `Count` takes no argument.

**Ordering.** `ThenBy` and `ThenByDescending` need an ordered collection, so they follow `OrderBy()` or
`OrderByDescending()`; both are checked when the selector is parsed. The ordering key is read on the element:
`Phones|OrderBy(Number)|First()`.

**Elements.** `First`, `Last` and `ElementAt` on a collection of objects give null when there's no such element, so
what follows them is [null-propagated](../concepts/null-propagation.md). On a collection of values they give the
type's default, as `FirstOrDefault` does. `ElementAt`'s index is an integer literal.

## Math

- **Rounding.** `Round`, `Ceiling`, `Floor` and `Truncate` use the `Math` overload for the operand's type when there
  is one, and `double` otherwise (`Ceiling` on an `int` is a `double`). **On a `decimal` they're exact** and return
  `decimal`: `Price|Round(3)` on `0.5015` is `0.502`.
- **`Round` is C#'s `Math.Round`,** which rounds a half to even: `Round(2.5)` is 2, `Round(3.5)` is 4, `Round(-2.5)` is
  -2, `Round(1.25, 1)` is 1.2. In SQL, it's the database's `ROUND`, which on SQLite, SQL Server and PostgreSQL rounds a
  half away from zero: `Round(2.5)` on a column is 3 there. A `Round` that reads no row (`Round(2.5)`) is computed in
  .NET, so it's 2. For half away from zero everywhere, define a function of your own, with an override
  for the database (see [custom functions](../guides/custom-functions.md#write-it-as-lambdas)).
- **`Round`'s digits** are C#'s: 0 to 28 for a `decimal`, 0 to 15 for any other number. A number out of that range is an
  error in the selector, on a database that would accept it too (`Price|Round(-1)`). For tens, write
  `(Price / 10)|Round() * 10`. The digits can also be any selector that gives an integer (`Round(Price, Digits)`,
  `Round(Price, Digits + 1)`). Their value isn't known when the selector is parsed: out of range, .NET throws
  `ArgumentOutOfRangeException` (a 400 in QueryShaper), and a database applies its own rule.
- The other math functions return `double`, and `Sign` returns `int`.
- **`Greatest` and `Least`** pick the larger or smaller of their values in one row (SQL's `GREATEST` / `LEAST`); the
  aggregates over a collection are `Max` and `Min`. `Price|Greatest(1)` is `Greatest(Price, 1)`.
  - **Type:** the values' common type, by the [numbers](grammar.md#numbers) rules: `Greatest(int, long)` is `long`,
    `Greatest(Price, 1)` is `decimal`.
  - **Nulls are ignored:** `Greatest(null, 5)` is 5. The result is null only when every value is, so it's nullable
    only when every value's type is.
  - They're built as a conditional (`a >= b ? a : b`), so they translate everywhere, including SQL Server before 2022.
    Each operand appears twice in the SQL (a nullable one three times): free for columns, but a subquery operand
    (`Reviews|Count()`) may be computed more than once per row.
  - In memory, `NaN` isn't propagated the way `Math.Max` does it: `Greatest(NaN, 1)` is 1.

| Database | What its preset does |
|---|---|
| SQLite | `Round`, `Ceiling`, `Floor`, `Truncate`, `ToInt` and `ToLong` on a `decimal`, which SQLite stores as text, run in `double`: rounding has `double` precision there (`0.5015` rounds to `0.501`). |
| SQL Server | Every math function translates on every numeric type. |
| PostgreSQL | `Round` on a `double` or `float` runs in `numeric`, since PostgreSQL has `round(numeric, int)` but no `round(double, int)`, so rounding a `double` to digits works (`Reviews.Stars|Average()|Round(2)`). It converts through the value's text, so every digit is kept. A value stored just below a half rounds as it's written: `2.675` is 2.67499999… as a `double`, so C# gives 2.67, but PostgreSQL rounds `2.675` to 2.68 (also `1.005` → 1.01). A session that sets `extra_float_digits` to 0 or below cuts the text to 15 significant digits, and `Round` loses the ones past that. |

## Strings

- A string's length is its `Length` property: `Name|Length`, or `Name.Length`.
- `Concat`, `Compare`, `IsNullOrEmpty` and `IsNullOrWhiteSpace` handle a null value themselves; the other string
  functions give null on a null piped value.
- In memory these are the .NET methods: an argument that is null (`Name|Substring(MaybeIndex)`) throws, and so does a `Substring` past
  the end of the text. A database gives `null`, and the text there is. QueryShaper's uploads and blends do as a database does.
- `Contains`, `StartsWith`, `EndsWith` and equality are ordinal in memory and follow the column's collation in SQL.

## Dates

**Adding.** Each `Add…` function accepts only the date types that have that method: `AddYears`, `AddMonths` and
`AddDays` take `DateTime`, `DateTimeOffset` and `DateOnly`; `AddHours` and `AddMinutes` take `DateTime`,
`DateTimeOffset` and `TimeOnly`; `AddSeconds` and `AddMilliseconds` take `DateTime` and `DateTimeOffset`.

**Elapsed time.** `DiffDays`, `DiffHours`, `DiffMinutes`, `DiffSeconds` and `DiffWeeks` give the time from a start to
an end as a `double`, fractions included: `ShippedAt|DiffDays(CreatedAt)` is `(ShippedAt - CreatedAt).TotalDays`, and
is negative when the end comes first. Both sides must be the same type: two `DateTime`, two `DateTimeOffset` (compared
as instants, whatever their offsets) or two `DateOnly` (whole days). `TimeOnly` isn't accepted, since a time of day has
no direction across midnight. If either side is nullable the result is `double?`. Arithmetic stays numeric, so
`ShippedAt - CreatedAt` is rejected with a pointer to these functions.

```csharp
PropertySelector<Shipment> transit = "DeliveredAt|DiffHours(ShippedAt)";   // double? if DeliveredAt is nullable
PropertySelector<Order>    age     = "UtcNowOffset()|DiffDays(CreatedAt)"; // CreatedAt is a DateTimeOffset
```

**Complete months and years.** `DiffMonths` and `DiffYears` count whole units, as an `int` (`int?` with a nullable
side): the calendar months from start to end, less one while the end's day of the month and time of day haven't
reached the start's. Years are complete months / 12. So an age or a tenure reads as people expect, and a negative span
counts toward zero:

| Start → end | `DiffMonths` | `DiffYears` |
|---|---|---|
| 2025-01-15 10:00 → 2025-03-15 10:00 | 2 | 0 |
| 2025-01-15 10:00 → 2025-03-15 09:59 | 1 | 0 |
| 2025-01-31 → 2025-02-28 (day 31 not reached) | 0 | 0 |
| 2000-06-10 → 2026-06-09 / 2026-06-10 | 311 / 312 | 25 / 26 |
| 2024-02-29 → 2025-02-28 / 2025-03-01 | 11 / 12 | 0 / 1 |
| 2025-03-15 10:00 → 2025-01-15 10:00 | -2 | 0 |

A Feb 29 start completes its year on Mar 1 in a non-leap year, as PostgreSQL's `age()` does. A `DateOnly` has no time
of day, so only the day counts. A `DateTimeOffset` is read in UTC, so two values in different offsets are compared on
one calendar.

```csharp
PropertySelector<Customer>     age    = "Today()|DiffYears(BirthDate)";
PropertySelector<Subscription> tenure = "UtcNowOffset()|DiffMonths(StartedAt)";
```

**Now.** `Now()`, `UtcNow()` and `Today()` are `DateTime`; `NowOffset()` and `UtcNowOffset()` are `DateTimeOffset`.

| | SQLite | SQL Server | PostgreSQL |
|---|---|---|---|
| `Diff…` on two `DateTime` | yes, through `julianday()`, to about a millisecond | yes, exact (`DATEDIFF`, minutes then microseconds) | yes, exact |
| `Diff…` on two `DateTimeOffset` | **refused**: SQLite stores it as text | yes, exact; months and years read `AT TIME ZONE 'UTC'` | yes, exact |
| `Diff…` on two `DateOnly` | yes | yes | yes |
| `Add…` on a `DateTimeOffset` | **refused** | yes | yes |
| `Now()` against a column | yes | yes | **no**: `DateTime.Now` is a `timestamp`, a UTC column a `timestamptz`; use `UtcNow()` |
| `NowOffset()` against a column | **no** | yes | **no**: use `UtcNowOffset()` |

"Refused" is a 400 from the preset, at the function. "No" fails when the query runs.

## Null handling

`Coalesce` is in the [grammar](grammar.md#coalesce-a-default-for-null), since its typing rules are the grammar's.

## Conditional

`If` and `Switch` are in the [grammar](grammar.md#conditional-values-if-and-switch).

## Casts

The [grammar](grammar.md#casts) lists the casts. On SQLite, the preset runs `ToInt()` and `ToLong()` on a `decimal` in
`double`, as it does `Truncate()`. PostgreSQL's own cast rounds, so its preset truncates first for `ToInt()` and `ToLong()`;
without the preset, PostgreSQL rounds there.

**Not offered** yet. A cast can be added later without breaking anything, so each waits for a need. The first reason is
C#'s; the database findings in parentheses are why a preset would refuse it if it's added:
- Text to a number: `int.Parse` throws on one bad row and reads the current culture. Parse text in memory instead, as
  QueryShaper's row sets do. (No database agrees: SQLite doesn't translate it, SQL Server reads `""` as 0, PostgreSQL
  reads `"0x1F"` as 31.)
- A `double` to text: its text depends on the format, so it would need a fixed one. (SQL Server keeps six significant
  digits.)
- A `double` to `decimal`: clean in C#, but no one has needed it. (SQL Server keeps two decimals, SQLite gives text.)
- A `DateTimeOffset` to a `DateOnly` or `TimeOnly`: its local and UTC dates differ, so it would need to say which.
  (Only PostgreSQL translates it.) For a `DateOnly`, say it yourself: `CreatedAt.Date|ToDateOnly()` is the date at the value's
  own offset. It runs on SQL Server and on PostgreSQL, which stores UTC, so there it's the UTC date. SQLite reads no member of
  a `DateTimeOffset`, so its preset refuses it. A `DateTime` to a `TimeOnly`: no need yet. (SQLite doesn't translate it.)
- Other date conversions, `Guid`, `char` and enums: no need yet, and no probe covered them.
