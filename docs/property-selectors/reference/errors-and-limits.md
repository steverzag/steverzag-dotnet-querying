# Errors and limits

## `SelectorParseException`

Anything wrong with a selector's text is a `SelectorParseException`, which derives from `ArgumentException`. An HTTP
endpoint can catch that one type and answer 400. It carries:

| Property | Meaning |
|---|---|
| `Detail` | What is wrong, without the position: "Property 'Missing' was not found on type 'Order'." |
| `Selector` | The text the position refers to: the whole selector when it's parsed. |
| `Position` | 0-based offset into `Selector` of the token at fault, or `null` if it isn't known. |
| `Token` | The text at fault: a property name, a function name, an operator, an argument. |
| `Message` | `Detail` plus "Position N in '…'.", with the token added when `Detail` doesn't already name it. |

```text
"Lines|Missing"                    → Property 'Missing' was not found on type 'Line'. Position 6 in 'Lines|Missing'.
"Greatest(Amount, Sqrt(Missing))"  → the position is inside the nested argument
"Amount * 2 3"                     → Unexpected '3': an operator is missing before it. Position 11 in 'Amount * 2 3'.
"Name|Nope(1)"                     → Unknown function 'Nope()'. Position 5 in 'Name|Nope(1)'.
```

**Messages are written for clients.** Every message is one or two sentences: what's wrong, then what to do. Names and
values are in single quotes, types use C# names (`decimal`, `List<int>`), and no message carries a .NET type's full
name or your data. A client can show `Detail` as it is.

**A hidden member reads as a missing one.** Under a [selector policy](../guides/selector-policies.md), "Property
'Ticks' was not found on type 'DateTime'." is the same whether `Ticks` doesn't exist or the policy hides it, so a
client can't learn what's hidden. The real reason is in `InnerException`, for logs. A hidden function reads "'AddDays'
isn't available for a DateTimeOffset value."

### When errors are found

- **When the selector is parsed:** syntax errors (unbalanced parentheses, an unterminated string, an empty part such
  as `A||B`, an empty argument such as `f(a,,b)`, text after a function's closing `)`, an unexpected character or
  leftover operand), unknown functions, unknown properties in the generic form, invalid literals, argument count and
  type errors, ambiguous overloads, rejected pipes and the [limits](#limits).
- **When the expression is built,** in the non-generic form, which doesn't know the types when it parses: an unknown
  property, a non-numeric operand and a function's type mismatch. The exception is the same type with the generic
  form's message, and its `Position` points into the whole text: `Name|Trim()|Missing` reports position 12.
- **Positions** point at the token for syntax, property and arithmetic errors, at the argument for errors inside an
  argument, at the function for count and type errors, and at the operator for a non-numeric operand ("'+' needs
  numeric operands: '"a"' is string.").

### Function errors

A wrong count says which counts are accepted ("Round can't be called with 3 arguments: 'Round(1, 2, 3)'. It takes 1 or
2 arguments."). A wrong type names the argument, what it is, and what was expected ("Sqrt: argument 1 ('Name') must be
a number, not a string: 'Sqrt(Name)'."), the piped value ("the piped value 'Name' must be a number") or the target
("Sum must be applied to a collection of numbers, not a string").

## Limits

Selectors usually come from clients, so parsing has two limits. Both are checked when the selector is parsed, and
going over either is a `SelectorParseException`:

| Setting | Default | Meaning |
|---|---|---|
| `SelectorLimits.MaxLength` | 2,000 | Characters in the whole selector. Checked before anything else is read. |
| `SelectorLimits.MaxDepth` | 32 (at most `MaxDepthCeiling`, 256) | How deeply the selector nests. |

**Depth** is the depth of the expression the selector builds. A property path counts one level per segment
(`Next.Next.Age` is 3). A function, an arithmetic operation, a negation and a condition operator each count one, plus
their deepest operand. A chain step adds to what it receives: `Name|Trim()` is 2, and `Age|Greatest(Next.Age)` is 3.
So a flat sum of 33 terms is too deep, because each `+` wraps the sum before it. Parentheses count one level each.

Without these limits, a long or deeply nested selector could overflow the stack and end the process, which .NET can't
catch. The limits are global settings, read on every parse; raising them is allowed, up to the ceiling for depth. A
limit error has no `Position`, and its `Selector` is the whole text.

```text
"Sqrt(" × 32 + "Age" + ")" × 32  → The selector is nested more than 32 levels deep (SelectorLimits.MaxDepth).
a 2,001-character selector       → The selector is 2001 characters long; the limit is 2000 (SelectorLimits.MaxLength).
```

## What's left to you

PropertySelectors parses text into expressions; what runs them, and who may send them, is the app's:

- **Register your functions at startup,** before the first parse. See [custom functions](../guides/custom-functions.md).
- **Custom functions run on client input.** A function in the main registry can be used by any selector, so register
  only functions that are safe on untrusted text, and keep costly ones in a function set or behind a policy rule.
- **Hide what a client shouldn't reach** with a [selector policy](../guides/selector-policies.md); the default allows
  every public property and every function.
- **Running the expression** is the caller's: a database may not translate what .NET can express. QueryShaper's
  presets cover that for EF Core.
