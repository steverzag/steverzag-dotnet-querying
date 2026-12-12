# C# semantics review (working doc, 2026-12-11)

The owner's revisit of how rounding half away from zero, and built-ins like it, are kept equal across .NET and each
database (ROADMAP, Prerelease sprint step 8). Settled one point at a time; each settled point becomes a decision.

**Frame (owner, 2026-12-11):** PropertySelectors is a C# library: its built-ins mean what C# means, except for
documented grammar safety rules. It knows nothing about providers. A provider's preset (QueryShaper's EF packages)
adapts a built-in to its database, and the kit records where a database can't match C#.

Each item is one of:
- **C#**: means what C# means. Keep.
- **DB-shaped**: departs from C# to match the databases. Move the adaptation to the presets, or decide to keep it.
- **Safety**: departs from C# so a selector doesn't fail on one row. Keep, documented as a grammar rule.
- **Grammar's own**: a function C# doesn't have; its definition is the grammar's.

## PropertySelectors' built-ins

| # | Built-in | Today | C# | Kind | To settle |
|---|---|---|---|---|---|
| P1 ✅ 138 | `Round` | Half away from zero (101) | `Math.Round`: half to even | DB-shaped | Restore C#; what each preset does about SQL's `ROUND` (away from zero): match C# or document the difference |
| P2 ✅ 139 | `CountDistinct` | Drops nulls first, like SQL's `COUNT(DISTINCT x)` | `Distinct().Count()` counts null as a value | Grammar's own (settled: C# has no `CountDistinct`) | Restore C#, and check what EF translates `Distinct().Count()` to |
| P3 ✅ 143 | Casts not offered (text → number, `double` → `decimal`, `double` → text, some date casts) | Left out because the databases disagree | All exist in C# | DB-shaped | Offer them with C#'s meaning and let each preset refuse, or keep them out |
| P4 ✅ 141 | `ToInt()` / `ToLong()` out of range | `ConvertChecked`: an `OverflowException` | An explicit cast is unchecked by default: wraps (integers) or is unspecified (`double`) | Safety or DB-shaped | Keep checked as a safety rule ("never a wrapped value"), or follow C# |
| P5 ✅ 140 | `ToInt()` / `ToLong()` of a `double` or `decimal` | `Math.Truncate` first, then the cast | The cast truncates | C# (the `Truncate` is for PostgreSQL, whose cast rounds) | The extra `Truncate` is a database concern inside the grammar: move it to PostgreSQL's preset? |
| P6 ✅ 142 | Division by zero | `null` (120); the type becomes nullable | `int`, `decimal`: throws; `double`: ±Infinity or NaN | Safety | Keep for `int` and `decimal`; is `double` (which doesn't throw in C#) included on purpose? |
| P7 | Null propagation (`Customer.Name` through a null `Customer`) | `null` | `NullReferenceException` | Safety | Keep |
| P8 | `Min`, `Max`, `Average` of an empty collection | `null` (lifted to nullable) | Throws on a non-nullable element | Safety | Keep |
| P9 | `First`, `Last`, `ElementAt` with no element | `null` or the type's default | Throws | Safety | Keep |
| P10 | `Greatest`, `Least` | Ignore nulls; built as a conditional; `Greatest(NaN, 1)` is 1 | `Math.Max` has no null form, and propagates `NaN` | Grammar's own | Keep; the conditional is a translation choice made in the grammar |
| P11 | `DiffMonths`, `DiffYears` | Complete units, Feb 29 as PostgreSQL's `age()` | No C# counterpart | Grammar's own | Keep; the docs cite a database only as an example |
| P12 | `Contains`, `StartsWith`, `EndsWith`, equality on text | Ordinal in memory | Ordinal | C# | Keep; SQL follows the column's collation (documented) |
| P13 | Arithmetic types (promotion, `decimal` with `double` refused, integer division) | As C# | | C# | Keep |

## The presets' rewrites

| # | Preset | Rewrite | Where it can still run in .NET | Same result as C#? | Kit |
|---|---|---|---|---|---|
| R1 ✅ 138 | SQL Server | `PlainRound`: drops `AwayFromZero` so EF translates `ROUND` | Not after 135 (calls that read no row are skipped; in-memory sources get no preset) | Only because P1 rounds away from zero, like `ROUND`. With P1 as C#, it goes away, and `ROUND` differs from C# at a half | `ColumnFreeRoundProviderTests`, `MapProviderTests` |
| R2 ✅ 138 | PostgreSQL | `RoundInNumeric`: drops `AwayFromZero`; a `double` rounds in `numeric`, since PostgreSQL has no `round(double, int)` | As R1 | As R1; also a `double` is rounded as a decimal (`2.675` is 2.68 in `numeric`, 2.67 in `double`) | as R1 |
| R3 ✅ 138 | SQLite | `DecimalMathAsDouble`: `Round`, `Ceiling`, `Floor`, `Truncate`, `ToInt`, `ToLong` on a `decimal` run in `double`; drops `AwayFromZero` | As R1 | No: `double` precision (`0.5015` rounds to 0.501); documented | Provider tests |
| R4 | SQLite | `DateDifference`: `Diff…` on `DateTime` through ticks (`julianday()`); `TimeOfDay` comparisons through ticks | Column-free calls (not skipped) | Yes in .NET (ticks are exact); in SQL about a millisecond off | Provider tests |
| R5 | SQL Server | `DateDifference`: `DATEDIFF` in minutes, then microseconds; `AT TIME ZONE 'UTC'` for months and years of a `DateTimeOffset`; `DateOnly` days through `DATEDIFF` | No: `EF.Functions` never runs in .NET | Yes (exact) | Provider tests |
| R6 | SQL Server | `InlineValuesOf(decimal)`: decimal values written into the SQL, not as parameters | No | Yes (keeps the scale C# has) | Provider tests |
| R7 | SQL Server, PostgreSQL | `FoldAccents`: an accent-insensitive collation; `unaccent()` | No | Each database's folding, not .NET's (`ß`, ligatures) | Provider tests |

The rest of each preset hides members and functions, refuses conditions or types, or recognizes data errors. They
refuse rather than change a meaning, so they're outside this review.

## Order proposed

P1 with R1–R3 (`Round`), then P2, P5, P4, P6, P3. The safety rules (P7–P9) and the grammar's own functions
(P10–P12) are listed to confirm the frame, not to change.
