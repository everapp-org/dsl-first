# Kernel DSL v1.3 — Proposal

> **Origin**: Part of the [DSL-First Methodology](https://github.com/everapp-org/dsl-first) open-source project.
> **License**: Apache 2.0 — see [LICENSE](../../LICENSE)

**Status:** Proposal. It does not change [`KERNEL_DSL.md`](../KERNEL_DSL.md). The owner approved this write-up on 2026-12-09 (ToT node/gkr6bv3). The owner must accept each change before it goes into `KERNEL_DSL.md`.
**Base:** Kernel DSL v1.2.
**Scope:** the state machine of a model (§3.4), the grammar (§4), the transformations (§5) and the well-formedness rules (§6). This proposal does not change services, operations, status or wiring.

## TL;DR

The first generator that reads the v1.2 text syntax found seven gaps. Six of them are in the state machine. One is in the grammar of comments. This proposal closes each gap with a small, optional addition.

| # | gap in v1.2 | v1.3 proposal | compatible with v1.2 |
|---|---|---|---|
| 1 | No initial state | `initial NAME`. When it is absent, the initial state is the first state of `states`. | yes |
| 2 | No final states | `final NAME, NAME` | yes |
| 3 | No value for a state, and no hyphen in a state name | `Name = "value"` or `Name = none` in `states` | yes |
| 4 | No wildcard source | `* -> Target on trigger` | yes |
| 5 | A `//` comment after a condition is a part of the condition | the condition stops at `//`, `else`, `emits` and `do` | yes, with one narrow exception (§2.5) |
| 6 | The whole `invariants` block is one invariant, comments included | one invariant on each line, comments ignored | yes, with one narrow exception (§2.6) |
| 7 | No field holds the state, and a condition has no meaning | `states in FIELD`. A condition that is one name is a named predicate. | yes |

**Two corrections need a decision.** Changes 5 and 6 change the meaning of a v1.2 model in one rare case each. §2.5 and §2.6 give the two options.

---

## 1. Where the findings come from

IKC4 is a knowledge application. Its generator (`ikc4-codegen`, Rust) is the first generator that reads the v1.2 text syntax of §4. It reads one model file, `dsl/tot.dsl`, with two state machines. From that file the generator makes a Rust enum, a TypeScript type, a Python module, a transition table, conformance tests and a reference page.

The generator has a hand-written parser of the whole §4 grammar. A second check reads the same file with a lark parser built from the EBNF of `KERNEL_DSL.md` §4. The two parsers agree.

Where the grammar had no place for a fact, IKC4 wrote a convention in a comment at the top of the model file:

```text
// IKC4 conventions (the grammar has no place for them, see the plan):
//   - The first state of `states` is the initial state.
//   - The wire value of a state is its name in kebab-case: MainLine -> "main-line".
//     The state `Unset` is the absent value: no `@status:` token, or "".
//   - The state type is the type of the field `status`, or of a field that
//     ends in `_state` or `_status`.
//   - A condition after `if` is the name of a predicate that the host evaluates.
//   - A `do` name is an action that the host performs.
```

A convention in a comment is a rule that no program reads. Each convention below becomes either a part of the grammar or a part of the semantics.

---

## 2. The findings

Each finding has the same parts: the problem, a minimal example, the proposed syntax, the new §6 rules, the compatibility, and the IKC4 convention that it replaces.

### 2.1 Initial state

**Problem.** A state machine has a start. v1.2 cannot write it. Each generator must guess, and two generators can guess differently. The reachability check ("each state can be reached") also needs a start.

```text
model Order {
    states { Cancelled, Draft, Placed }   // Which state is the start?
}
```

**Proposed syntax.** A new model element `initial NAME`.

```kotlin
model Order {
    fields {
        id: OrderId
        state: OrderState
    }
    states { Cancelled, Draft, Placed }
    initial Draft
    transitions {
        Draft -> Placed on place
        Draft -> Cancelled on cancel
    }
}
```

When a model has `states` and no `initial`, the initial state is the first state of `states`.

**New §6 rules.**
- A model has at most one `initial`. The named state is in `states`.
- When a model declares `initial`, each state can be reached from the initial state.

**Compatibility.** Yes. `initial` was not a valid model element in v1.2, so no v1.2 model contains it. A state named `initial` stays valid. The default "first state" gives a meaning where v1.2 gave none. It does not change a meaning that v1.2 gave. The reachability rule applies only to a model that declares `initial`. Thus a v1.2 model does not become invalid.

**Replaces the IKC4 convention** "the first state of `states` is the initial state". IKC4 can keep its file as it is, because that convention becomes the default.

### 2.2 Final states

**Problem.** §6 of v1.2 already has the rule *"No transitions emanate from declared final states (if finality is defined)"*. But the grammar cannot declare a final state. So no tool can apply the rule.

```text
model Invoice {
    states { Sent, Paid }
    transitions {
        Sent -> Paid on pay
        Paid -> Sent on pay   // A defect. Paid is the end. No v1.2 tool can know it.
    }
}
```

**Proposed syntax.** A new model element `final NAME, NAME`.

```kotlin
model Invoice {
    states { Sent, Paid, Void }
    initial Sent
    final Paid, Void
    transitions {
        Sent -> Paid on pay
        Sent -> Void on cancel
    }
}
```

**New §6 rules.**
- A model has at most one `final`. Each named state is in `states`.
- The initial state is not a final state.
- No transition has a final state as its source. This is the v1.2 rule. It now has a declaration to read.

**Compatibility.** Yes. `final` was not a valid model element in v1.2. A state named `final` stays valid.

**Replaces** no IKC4 convention. The IKC4 models have no final state. The gap is in the specification: §6 named a rule that the grammar could not feed.

**Not proposed:** a prefix in the state list, as in `states { initial Draft, Placed, final Done }`. In v1.2 the comma between state names is optional. So v1.2 reads `initial Draft` as two states, `initial` and `Draft`. The prefix would change the meaning of a valid v1.2 model.

### 2.3 The value of a state

**Problem.** A state has a name in the model and a value in data: in a file, in a database column, in a message. The two are often different. v1.2 has no place for the value. Thus the generator invents a rule, and every reader of the data must know that rule.

Two forms show the problem:

```text
states { main-line, explored }   // refused: a NAME has no hyphen
states { MainLine, Explored }    // accepted, but the value "main-line" is not in the model
```

A related case: one state often means "the field has no value". v1.2 cannot say that.

**Proposed syntax.** An optional value after each state name. The value is a string, or the word `none`. `none` means "the field has no value".

```kotlin
model Door {
    fields {
        id: DoorId
        lock_status: LockStatus?
    }
    states in lock_status {
        Unknown = none
        Locked = "locked"
        ForcedOpen = "forced-open"
    }
    initial Unknown
    transitions {
        Unknown -> Locked on report
        Locked -> ForcedOpen on sensorOpen
    }
}
```

(`states in` is in §2.7.)

**New §6 rules.**
- If one state of a model has a value, each state of that model has a value.
- Two states of one model do not have the same value.
- At most one state of a model has the value `none`.
- If a state has the value `none`, the field that holds the state is optional (`T?` or `Optional<T>`).

**Compatibility.** Yes. A state with no value has the v1.2 meaning: the generator decides the value. A state named `none` stays valid. The word `none` is a keyword only after `=`.

**Replaces the IKC4 conventions** "the wire value of a state is its name in kebab-case" and "the state `Unset` is the absent value". With v1.3 the value is in the model. A reader of the data does not need to know a rule of the generator.

**Not proposed:** a hyphen in `NAME`. A state name becomes an identifier in each host language: an enum member, a type, a constant. Most host languages refuse a hyphen in an identifier. A hyphen in `NAME` also makes `A-B` mean two things. The value carries the hyphen. The name stays an identifier.

### 2.4 Wildcard source

**Problem.** Some operations accept every state as a source. Examples are a manual override, a reset, and a cancel that is possible until the end. v1.2 needs one transition for each source state. The table becomes large, and a reader cannot find the one row that is different.

IKC4 has a manual override that changes every state to every state. With six states, that is 36 rows for one operation. The IKC4 file has 99 transitions for two state machines.

```text
transitions {
    Unset -> Open on override
    Pending -> Open on override
    Open -> Open on override
    MainLine -> Open on override
    // ... one row for each state, for each target
}
```

**Proposed syntax.** The source `*` means "each state that is not final".

```kotlin
model Ticket {
    states { New, Assigned, Resolved, Closed }
    initial New
    final Closed
    transitions {
        New -> Assigned on assign
        Assigned -> Resolved on resolve
        * -> Closed on close
            emits TicketClosed
        // This row replaces the row `Resolved -> Closed on close` of the wildcard.
        Resolved -> Closed on close
            if reporter_agrees
            emits TicketClosed
    }
}
```

**Meaning.**
- A transition with the source `*` gives one transition for each state that is not final. The target and the clauses (`if`, `else`, `emits`, `do`) are the same in each.
- A transition with a named source replaces the transition of a wildcard that has the same source, target and trigger.
- A tool expands each `*` before it applies the other rules and before it generates code.

**New §6 rules.**
- A model with a `*` source has `states`.
- After the expansion, all the v1.2 rules apply to each transition.

**Compatibility.** Yes. `*` was not valid as a source in v1.2.

**Replaces** no convention. It removes repetition. The IKC4 model in v1.3 (`kernel_dsl_v1.3_examples/ikc4_tot.v1.3.dsl`) has 39 transitions in place of 99. After the expansion it gives the same 99 rows (§5 of this proposal).

**Not proposed:** a wildcard target (`A -> * on x`). A wildcard target means "the target comes from a parameter". That is a different idea, and it needs its own design. The IKC4 model does not need it: one line for each target is clear.

### 2.5 A comment after a condition

**Problem.** The notes of §4 say *"Single-line `//` comments are ignored"*. But the terminal `condition_expr = /[^{}\n]+/` accepts each character to the end of the line. A lark parser prefers the terminal to the `%ignore COMMENT` rule. So a comment after a condition becomes a part of the condition.

```text
transitions {
    Sent -> Paid on pay if amount > 0 // the host checks this
}
```

The v1.2 grammar reads the condition as `amount > 0 // the host checks this`.

The same terminal has a second defect of the same kind. It also takes the words `else`, `emits` and `do` on the same line:

```text
    Sent -> Paid on pay if amount > 0 else Sent
```

The v1.2 grammar reads the condition as `amount > 0 else Sent`, and the transition has no `else`. The v1.2 examples always put `else` on a new line, so they do not show this defect.

**Proposed syntax.** The condition stops before `//`, and before the words `else`, `emits` and `do`.

```ebnf-fragment
condition_expr  = /(?:(?!\/\/|\b(?:else|emits|do)\b)[^{}\n])+/
```

A tool removes the spaces at the start and at the end of the condition.

```kotlin
model Invoice {
    states { Sent, Paid }
    transitions {
        Sent -> Paid on pay(amount) if amount > 0 // the host checks this
        Paid -> Sent on refund if refund_allowed else Paid emits Refunded
    }
}
```

**New §6 rules.** None.

**Compatibility.** Yes, with one narrow exception. A v1.2 condition that contains `//`, or the word `else`, `emits` or `do`, changes its meaning. Examples are an integer division `a // b`, or the condition text `if user can do it`. In v1.2 the first case is a comment by the notes of §4, and a condition by the grammar. The specification contradicts itself. The second case is a hidden `else` that the v1.2 grammar takes as text.

There are two options:

| option | cost | result |
|---|---|---|
| **A. Correction in v1.3 (recommended)** | One rare model can change its meaning. A tool can find such a model: it looks for `//`, `else`, `emits` or `do` after `if` on one line. | The grammar agrees with the notes of §4. It is the same kind of correction as the two corrections of v1.2 (§7.1 of `KERNEL_DSL.md`). |
| B. Keep the v1.2 terminal, mark the fix for v2 | No meaning changes. | The defect stays. Each generator must refuse `//` in a condition by itself, as IKC4 does now. |

**Replaces** an IKC4 parser rule. The IKC4 parser refuses `//` in a condition with the message "a `//` comment after a condition is a part of the condition in the KERNEL_DSL.md §4 grammar. Put the comment on its own line".

### 2.6 Comments in invariants

**Problem.** The terminal `invariant = /[^}]+/` accepts each character up to `}`. This includes new lines and comments. So the whole block is one invariant, and each comment is a part of it. The rule `invariant+` suggests more than one invariant, but the terminal gives no place where one invariant stops.

```text
invariants {
    // The total is never negative.
    total >= 0
    count <= 10
}
```

The v1.2 grammar reads one invariant: `// The total is never negative.\n total >= 0\n count <= 10`.

**Proposed syntax.** One invariant is one line. It does not start with `//`. It stops at the end of the line, at `}`, or at `//`.

```ebnf-fragment
invariant       = /(?!\/\/)[^}\s](?:(?!\/\/)[^}\n])*/
```

A tool removes the spaces at the end of the invariant.

```kotlin
model Account {
    states { Open, Closed }
    invariants {
        // A comment is not an invariant.
        balance >= 0
        An account that is Closed has a balance of 0.   // a comment after an invariant
    }
}
```

The v1.3 grammar reads two invariants, `balance >= 0` and `An account that is Closed has a balance of 0.`

**New §6 rules.** None.

**Compatibility.** Yes, with one narrow exception. One v1.2 invariant that a person wrote on two lines becomes two invariants. Text after `//` in an invariant becomes a comment. v1.2 gave no clear meaning to the number of invariants, because the terminal took the whole block. There are two options, the same as in §2.5:

| option | cost | result |
|---|---|---|
| **A. Correction in v1.3 (recommended)** | An invariant on two lines must go on one line. | The rule `invariant+` and the notes of §4 on comments become true. |
| B. Keep the v1.2 terminal, mark the fix for v2 | No meaning changes. | Each generator splits the block by itself, as IKC4 does now. Two generators can split it differently. |

**Replaces** an IKC4 parser rule. The IKC4 parser takes the one terminal and splits it into one invariant on each line.

### 2.7 Which field holds the state, and what a condition is

**Problem 1: the field.** A model with `states` has fields. v1.2 does not say which field holds the state. A generator must find it by a rule of names.

```text
model Turn {
    fields {
        status: TurnStatus?
        review_state: ReviewState
    }
    states { Pending, Open }   // Is the state in `status` or in `review_state`?
}
```

**Proposed syntax.** An optional field name after `states`.

```kotlin
model Turn {
    fields {
        id: TurnId
        status: TurnStatus?
    }
    states in status { Pending, Open }
}
```

The type of that field, with no `?` and no `Optional<...>`, is the name of the state type.

**New §6 rule.** The field after `states in` is a field of the model.

**Problem 2: the condition.** The notes of §4 say *"You decide how to interpret types and conditions in your generators"*. §5.1 says *"Generate action stubs/hooks for each `do`"*. But no text says what a condition is. A generator cannot generate a guard from free text. So a generator that generates guards must choose its own meaning.

**Proposed semantics (no grammar change).** Add to §3.4:

- A condition that is one `NAME` (for example `if payment_covers_total`) is a **named predicate**. The host evaluates it. A generator generates one predicate hook for each name, as it generates one action hook for each `do` name.
- A condition that is not one `NAME` (for example `if amount > 0`) is free text, as in v1.2. The generator decides its meaning.
- A `do` name is an action that the host performs after the change of state. §5.1 of v1.2 already generates a hook for each `do` name. v1.3 also states the meaning in §3.4.
- `else NAME` gives a second transition. It has the same source and trigger. Its condition is the negation of the condition of the first transition.

**Compatibility.** Yes. `states in` was not valid in v1.2. A model with no `states in` keeps the v1.2 meaning: the generator decides. The named predicate gives a meaning to a case where v1.2 said "you decide". A generator that read `if ready` as a boolean field `ready` stays correct: the host predicate `ready` can read that field.

**Replaces the IKC4 conventions** "the state type is the type of the field `status`, or of a field that ends in `_state` or `_status`", "a condition after `if` is the name of a predicate", and "a `do` name is an action that the host performs".

**Not proposed:** a grammar for conditions (`and`, `or`, `not`, comparisons). The v1.2 text is permissive on purpose. A named predicate is enough for a generator. A host language already has a grammar for the predicate body.

**Not proposed:** the IKC4 convention "a trigger that is not an operation of the contract is an internal trigger". That convention joins the state machine to the operations of another model file. It is a good candidate for a later proposal. One codebase is not enough evidence for it.

---

## 3. Proposed §4 Formal Grammar (EBNF), v1.3

The changed rules are `model_body`, `states`, `state_decl`, `state_value`, `initial`, `final`, `transition`, `source`, `condition_expr` and `invariant`. The other rules are the same as v1.2.

```ebnf
start           = domain+

domain          = "domain" NAME "{" domain_body "}"
domain_body     = (description | level | constraints | wiring)*

description     = "description" STRING

level           = "level" NAME "{" level_body+ "}"
level_body      = (model | service)+

model           = "model" NAME "{" model_body+ "}"
model_body      = (description | fields | states | initial | final | transitions | invariants)+

fields          = "fields" "{" field+ "}"
field           = NAME ":" TYPE

TYPE            = /[A-Za-z0-9_<>,.\[\]? ]+/

states          = "states" [ "in" NAME ] "{" state_decl ([","] state_decl)* "}"
state_decl      = NAME [ "=" state_value ]
state_value     = STRING | NONE
NONE            = "none"

initial         = "initial" NAME
final           = "final" name_list

transitions     = "transitions" "{" transition+ "}"
transition      = source "->" NAME "on" NAME ("(" param_list? ")")?
                  [ "if" condition_expr ]
                  [ "else" NAME ]
                  [ "emits" name_list ]
                  [ "do" name_list ]
source          = NAME | ANY_STATE
ANY_STATE       = "*"

param_list      = NAME ("," NAME)*

name_list       = NAME ("," NAME)*

condition_expr  = /(?:(?!\/\/|\b(?:else|emits|do)\b)[^{}\n])+/

invariants      = "invariants" "{" invariant+ "}"
invariant       = /(?!\/\/)[^}\s](?:(?!\/\/)[^}\n])*/

service         = "service" NAME "{" service_body+ "}"
service_body    = (description | operation)+

operation       = "operation" NAME ("(" typed_param_list? ")")?
                  [ "returns" ["many"] "(" typed_param_list ")" ]
                  [ "status" STATUS [ "reason" STRING ] ]

typed_param_list = typed_param ("," typed_param)*
typed_param     = NAME [":" PARAM_TYPE]

PARAM_TYPE      = /[A-Za-z0-9_.<>\[\]?]+/
STATUS          = "ready" | "in-progress" | "not-built"

wiring          = "wiring" NAME "{" [description] "from" endpoint "to" endpoint "}"
endpoint        = NAME "." NAME "." NAME

constraints     = "constraints" "{" constraint+ "}"
constraint      = ("forbid" | "allow") "imports" "from" ("package" PATTERN | "domain" NAME)

PATTERN         = /[A-Za-z0-9_.*]+/

NAME            = /[A-Za-z_][A-Za-z0-9_]*/
STRING          = ESCAPED_STRING

%import common.ESCAPED_STRING
%import common.WS
%ignore WS
COMMENT         : "//" /[^\n]*/
%ignore COMMENT
```

*Proposed notes (to add to the notes of §4): `condition_expr` stops before `//` and before the words `else`, `emits` and `do`. `invariant` is one line, and it stops before `//`. A tool removes the spaces at the ends of both. The words `in`, `initial`, `final` and `none` are keywords only in the positions that the grammar gives them. A state can still have one of these names. `NONE` and `ANY_STATE` are named terminals, so that a parse tree keeps them.*

---

## 4. Proposed §6 rules, all in one list

Since v1.3:
- A model has at most one `initial` and at most one `final`. Each state that they name is in `states`.
- When a model has `states` and no `initial`, the initial state is the first state of `states`.
- When a model declares `initial`, each state can be reached from the initial state.
- The initial state is not a final state.
- A transition with the source `*` expands to one transition for each state that is not final. A transition with a named source replaces the expanded transition that has the same source, target and trigger. The other rules apply after the expansion.
- No transition has a final state as its source. (This is the v1.2 rule. It now has a declaration.)
- If one state of a model has a value, each state of that model has a value. Two states do not have the same value. At most one state has the value `none`.
- The field after `states in` is a field of the model. If a state has the value `none`, that field is optional.

## 5. Proposed additions to §5 Transformations

§5.1 Model → Code:
- Expand each `*` source before generation.
- Generate the state enum with the declared values. Map `none` to the absent value of the host (for example `null`, `None` or an empty optional).
- Generate one predicate hook for each named condition, as for each `do` action.
- Start a new instance in the initial state.

§5.2 Model → Tests:
- Generate one test for each expanded transition.
- Generate one test that each final state refuses each trigger.

§5.3 Model → Documentation:
- In a Mermaid state diagram, draw `[*] --> Initial` and `Final --> [*]`.
- Show the value of each state beside its name.

Draft rows for the data-hosted table of §4.1:

| Kernel DSL v1.3 | data-hosted key (draft) |
|---|---|
| `initial Draft` | `initial: Draft` |
| `final Paid, Void` | `final: [Paid, Void]` |
| `states { Draft = "draft" }` | `states: {Draft: draft}` (a map in place of a list) |
| `Unknown = none` | `Unknown: null` (YAML), `:unknown nil` (EDN) |
| `states in status` | `state_field: status` |
| `* -> Void on cancel` | `from: "*"` |

## 6. Draft §7.2 What v1.3 adds

| addition | section | why |
|---|---|---|
| `initial NAME` | §3.4, §6 | a state machine has a declared start. Reachability has a start to measure from. |
| `final name_list` | §3.4, §6 | the v1.2 rule "no transition from a final state" has a declaration to read |
| a value on a state (`= "text"` or `= none`) | §3.4 | the value in data is in the model, not in a rule of the generator |
| the source `*` | §3.4, §6 | an operation that accepts each state is one line, not one line for each state |
| `states in FIELD` | §3.3 | the field that holds the state is declared, not found by its name |
| named predicate, `do` action, `else` as negation | §3.4 | a generator can generate guards with the same meaning in each host |

**Two corrections of the grammar** (if the owner selects option A in §2.5 and §2.6):

| v1.2 | v1.3 |
|---|---|
| `condition_expr` takes the rest of the line, with a `//` comment and with `else`, `emits`, `do` | the condition stops before `//`, `else`, `emits` and `do` |
| `invariant` takes the whole block as one terminal, with comments | one invariant on each line. Comments are ignored. |

**Compatibility.** Each v1.2 model is a valid v1.3 model. Each v1.2 construct keeps its meaning, with two exceptions: a condition that contains `//`, `else`, `emits` or `do`, and an invariant that a person wrote on more than one line. No v1.2 construct was removed.

**How the guideline "verify across multiple domains" was met, and where it was not.** All seven findings come from one codebase (IKC4) and one generator. That is one domain. The guideline asks for more than one. This proposal does not meet the guideline yet. To reduce the risk, each addition is optional, it is orthogonal to the others, and it names no concept of IKC4. The examples use five more domains (orders, invoices, tickets, doors, accounts). But a person wrote those examples for this proposal. They are not evidence from a second codebase. Recommendation: before the merge into `KERNEL_DSL.md`, use the additions in one more generator or one more runnable example of this repository.

---

## 7. How this was checked

A scratch script (not in this repository) builds a lark parser from the EBNF block of §3 of this proposal. It uses the same conversion as `tools/check_kernel_grammar.py` (`grammar_of`). It also builds the v1.2 parser from `KERNEL_DSL.md`, to compare.

Results on 2026-12-09 (lark 1.3.1, Earley parser):

| check | result |
|---|---|
| (a) The 8 examples of `KERNEL_DSL.md` v1.2 (the tool does not read the 2 sketches with `...`) and the 4 VALID models of `tools/check_kernel_grammar.py` | all parse with the v1.3 grammar |
| (a) A v1.2 model with states named `initial`, `final`, `in` and `none` | parses |
| (a) The 8 INVALID models of `tools/check_kernel_grammar.py` | all refused by the v1.3 grammar |
| (b) IKC4 `dsl/tot.dsl` (v1.2 syntax, 99 transitions) | parses |
| (c) The 7 examples of this proposal and the 3 files in `kernel_dsl_v1.3_examples/` | all parse. The v1.2 grammar refuses the 3 files. |
| (c) 8 new planted failures: a hyphen in a state name, a wildcard target, a value that is a number or a bare word, `initial` with two states, `final` with no state, `states in` with no field, `initial` in a level | all refused |
| (d) `A -> B on go if ready // the host checks this` | v1.2: condition `ready // the host checks this`. v1.3: condition `ready`. |
| (d) `A -> B on go if ready else A emits Gone do log` | v1.2: condition `ready else A emits Gone do log`. v1.3: condition `ready`, with `else`, `emits` and `do`. |
| (d) an `invariants` block with a comment line, an inline comment and two invariants | v1.2: one invariant with the comments. v1.3: `total >= 0` and `count <= 10`. |
| (e) A small model reader applies the new §6 rules to each example | all examples are well-formed |
| (e) 8 planted failures of the new §6 rules | all found |
| (f) IKC4 `tot.dsl` in v1.2 and its v1.3 form, after the expansion of `*` | `TotTurn`: 90 transitions in v1.2, 30 in v1.3, the same 90 rows. `EpicReview`: 9 and 9, the same rows. |

The check reads the grammar only, and the §6 rules through a small reader. It does not run a generator. No generator reads v1.3 yet.

---

## 8. Open questions for the owner

1. **Corrections 5 and 6.** Option A (a correction in v1.3) or option B (keep v1.2, fix in v2)? The recommendation is A.
2. **The default initial state.** Is "the first state of `states`" the default, or must a model with transitions declare `initial`? The recommendation is the default, because it keeps each v1.2 model valid.
3. **`none`.** Is one keyword for "the field has no value" correct for each host? An alternative is the empty string `""` only, with no keyword.
4. **The second domain.** Which second generator or example must use v1.3 before the merge into `KERNEL_DSL.md`?
