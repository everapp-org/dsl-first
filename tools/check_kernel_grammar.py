#!/usr/bin/env python3
"""Parse the grammar of KERNEL_DSL.md, so the specification cannot drift from itself.

    pip install lark
    python3 tools/check_kernel_grammar.py   # Windows: python (or py) tools/check_kernel_grammar.py

This is a gate on the specification (Gates Guide, "a rule is a program").
It reads the EBNF block of dsl_first_methodology/KERNEL_DSL.md, builds a parser
from it, and requires that:

  - every example in the specification parses. A fragment, such as one
    model or one service, is put inside a small domain first;
  - each .dsl file in examples/kernel-dsl-v1.3/ parses;
  - each VALID model below parses. One of them is a v1.1 model and one is a
    v1.2 model, so the claims "every v1.1 model is a valid v1.2 model" and
    "every v1.2 model is a valid v1.3 model" have a check;
  - each INVALID model below is REFUSED. These are the planted failures: a
    grammar that accepts everything would parse the valid models too;
  - each READS model below gives the expected conditions and invariants.
    This is the check of the two corrections of v1.3: a condition stops
    before `//`, `else`, `emits` and `do`, and an invariant is one line.

It checks the grammar only. The well-formedness rules of section 6 (a status
has a reason, the two ends of a wiring agree) need a model reader, and the
runnable examples implement them as gates.

This tool is for people who change the specification. Nobody needs it to USE
the methodology.
"""
from __future__ import annotations

import re
import sys
from pathlib import Path

try:
    from lark import Lark
    from lark.exceptions import LarkError
except ImportError:
    sys.exit("This check needs the parser library: pip install lark")

ROOT = Path(__file__).resolve().parent.parent
SPEC = ROOT / "dsl_first_methodology" / "KERNEL_DSL.md"
EXAMPLES = ROOT / "examples" / "kernel-dsl-v1.3"

VALID = {
    "a v1.1 model, unchanged": '''
        domain Billing {
            description "Invoices."
            level domain {
                model Invoice {
                    description "One invoice."
                    fields {
                        id: InvoiceId
                        lines: List<Line, Tax>
                    }
                    states { Sent Paid Error }
                    transitions {
                        Sent -> Paid on receivePayment(amount)
                            if amount > 0
                            emits InvoicePaid, LedgerUpdated
                            do updateLedger
                        Sent -> Error on receivePayment(amount)
                            if amount <= 0
                            else Sent
                    }
                    invariants { total >= 0 }
                }
                service Billing {
                    description "Operations."
                    operation send(invoiceId)
                    operation close
                }
            }
            constraints {
                forbid imports from package billing.ui.*
            }
        }''',
    "v1.2: typed parameters, a result, each status, a wiring": '''
        domain Tasks {
            level application {
                service TaskService {
                    operation listTasks returns many (task_id: Int, title: String)
                    operation createTask(title: String) returns (task_id: Int) status ready
                    operation completeTask(task_id: Int) returns (task_id: Int, done: Bool)
                        status in-progress
                    operation archiveTask(task_id: Int)
                        status not-built reason "No decision yet."
                    operation mixed(a, b: List<Int>, c: String[])
                }
            }
            wiring completeFromList {
                description "The list row gives the id."
                from TaskService.listTasks.task_id
                to   TaskService.completeTask.task_id
            }
            wiring second { from A.b.c to D.e.f }
        }''',
    "single-line // comments throughout a model": '''
        // Leading file comment
        domain Notes {
            description "Commented model."
            level domain {
                // Entity comment
                model Note {
                    fields {
                        id: NoteId // inline field comment
                        title: String
                    }
                    states { Draft, Published }
                    transitions {
                        // Publish transition
                        Draft -> Published on publish
                            emits NotePublished
                    }
                }
            }
            level application {
                service NoteService {
                    // Operation comment
                    operation listNotes returns many (note_id: NoteId, title: String)
                    operation publishNote(note_id: NoteId)
                }
            }
            // Wiring comment
            wiring publishFromList {
                from NoteService.listNotes.note_id
                to   NoteService.publishNote.note_id
            }
        }''',
    "optional ? suffix type shorthand alongside Optional<T>": '''
        domain Tasks {
            level domain {
                model Task {
                    fields {
                        id: TaskId
                        parentId: TaskId?
                        assignee: Optional<UserId>
                        labels: List<String?>
                    }
                    states { Open, Done }
                }
            }
            level application {
                service TaskService {
                    operation assignTask(task_id: TaskId, parent_id: TaskId?, assignee: Optional<UserId>)
                        returns (task_id: TaskId, parent_id: TaskId?)
                }
            }
        }''',
    "a v1.2 model with states named initial, final, in and none": '''
        domain D {
            level l {
                model M {
                    states { initial final, in none }
                    transitions {
                        initial -> final on go
                        in -> none on stop
                    }
                }
            }
        }''',
    "v1.3: states in, values, none, initial, final, the source *": '''
        domain Billing {
            level domain {
                model Invoice {
                    fields {
                        id: InvoiceId
                        state: InvoiceState?
                    }
                    states in state {
                        Unknown = none
                        Draft = "draft", Sent = "sent"
                        Paid = "paid" Void = "void"
                    }
                    initial Draft
                    final Paid, Void
                    transitions {
                        Draft -> Sent on send
                        Sent -> Paid on pay(amount) if payment_covers_total else Sent emits InvoicePaid do notify
                        * -> Void on cancel
                            emits InvoiceVoided
                    }
                    invariants {
                        // A comment line.
                        total >= 0   // a comment after an invariant
                        A paid invoice has no open line.
                    }
                }
            }
        }''',
    "v1.3: final with one state, and no initial": '''
        domain D { level l { model M { states { A, B } final B transitions { A -> B on go } } } }''',
}

INVALID = {
    "a status outside the closed set":
        'domain D { level l { service S { operation a status planned } } }',
    "a reason with no status":
        'domain D { level l { service S { operation a reason "why" } } }',
    "a status before returns":
        'domain D { level l { service S { operation a status ready returns (x: Int) } } }',
    "returns with no fields":
        'domain D { level l { service S { operation a returns () } } }',
    "a wiring endpoint of two parts":
        'domain D { wiring w { from S.a to S.b.c } }',
    "a wiring with no `to`":
        'domain D { wiring w { from S.a.b } }',
    "a wiring inside a level":
        'domain D { level l { wiring w { from S.a.b to S.c.d } } }',
    "a parameter type with a space":
        'domain D { level l { service S { operation a(x: Big Int) } } }',
    "v1.3: a hyphen in a state name":
        'domain D { level l { model M { states { main-line, Open } } } }',
    "v1.3: a wildcard target":
        'domain D { level l { model M { states { A } transitions { A -> * on go } } } }',
    "v1.3: a state value that is a number":
        'domain D { level l { model M { states { A = 1 } } } }',
    "v1.3: a state value that is a bare word":
        'domain D { level l { model M { states { A = open } } } }',
    "v1.3: initial with two states":
        'domain D { level l { model M { states { A, B } initial A, B } } }',
    "v1.3: final with no state":
        'domain D { level l { model M { states { A } final } } }',
    "v1.3: states in with no field":
        'domain D { level l { model M { states in { A } } } }',
    "v1.3: initial in a level":
        'domain D { level l { initial A } }',
    "v1.3: an empty condition before else":
        'domain D { level l { model M { states { A, B } transitions { A -> B on go if else A } } } }',
    "v1.3: an empty condition before a comment":
        'domain D { level l { model M { states { A, B } transitions { A -> B on go if // c\n } } } }',
    "v1.3: an empty condition before emits":
        'domain D { level l { model M { states { A, B } transitions { A -> B on go if emits E } } } }',
    "v1.3: an empty condition before do":
        'domain D { level l { model M { states { A, B } transitions { A -> B on go if do y } } } }',
}

# Each model below must parse, and give these conditions and invariants.
READS = {
    "v1.3: a // comment after a condition is a comment": (
        'domain D { level l { model M { states { A, B } transitions {\n'
        '    A -> B on go if ready // the host checks this\n'
        '} } } }',
        ["ready"], []),
    "v1.3: else, emits and do on the line of the condition": (
        'domain D { level l { model M { states { A, B } transitions {\n'
        '    A -> B on go if ready else A emits Gone do log\n'
        '} } } }',
        ["ready"], []),
    "v1.3: a condition word that only contains do or else": (
        'domain D { level l { model M { states { A, B } transitions {\n'
        '    A -> B on go if is_done_or_elsewhere\n'
        '} } } }',
        ["is_done_or_elsewhere"], []),
    "v1.3: one invariant on each line, comments ignored": (
        'domain D { level l { model M { states { A } invariants {\n'
        '    // The total is never negative.\n'
        '    total >= 0 // an inline comment\n'
        '    count <= 10\n'
        '} } } }',
        [], ["total >= 0", "count <= 10"]),
}


def grammar_of(text: str) -> str:
    block = re.search(r"```ebnf\n(.*?)```", text, re.S)
    if not block:
        sys.exit("KERNEL_DSL.md has no ```ebnf block")
    # The specification writes `name = body`, and continues a long rule on the
    # next line with an indent. The parser library writes `name: body` on one line.
    joined = re.sub(r"\n[ \t]+(?=\S)", " ", block.group(1))
    return re.sub(r"(?m)^([A-Za-z_]+)(\s*)=", r"\1\2:", joined)


WRAP = {
    "domain": "{}",
    "model": "domain D {{ level l {{ {} }} }}",
    "service": "domain D {{ level l {{ {} }} }}",
    "transitions": "domain D {{ level l {{ model M {{ {} }} }} }}",
    "constraints": "domain D {{ {} }}",
    "wiring": "domain D {{ {} }}",
}


def models_in(text: str) -> dict:
    """Every example of the specification. A fragment (a model, a service, ...)
    is put inside the smallest domain that can hold it. A block that holds
    `...` is a sketch, not a model, and is not read. A block that starts with a
    word WRAP does not know is a failure, so no example is left out silently."""
    found = {}
    for number, block in enumerate(re.findall(r"```kotlin\n(.*?)```", text, re.S), 1):
        first = block.split(None, 1)[0]
        if "..." in block:
            continue
        if first not in WRAP:
            found[f"specification example {number} ({first})"] = None
            continue
        found[f"specification example {number} ({first})"] = WRAP[first].format(block)
    return found


def texts_of(tree, rule: str) -> list:
    """The text of each `rule` node of a parse tree, with no spaces at the ends."""
    return [str(node.children[0]).strip() for node in tree.iter_subtrees_topdown()
            if node.data == rule]


def main() -> int:
    text = SPEC.read_text(encoding="utf-8")
    parser = Lark(grammar_of(text), start="start", parser="earley")
    from_spec = models_in(text)
    from_files = {f"example file {path.relative_to(ROOT)}": path.read_text(encoding="utf-8")
                  for path in sorted(EXAMPLES.glob("*.dsl"))}
    if len(from_files) < 3:
        print(f"FAIL read {len(from_files)} files in {EXAMPLES.relative_to(ROOT)}, and it must read at least 3")
        return 1
    if len(from_spec) < 8:
        print(f"FAIL read {len(from_spec)} examples in the specification, and it must read at least 8")
        return 1
    bad = 0
    for name, model in {**from_spec, **from_files, **VALID}.items():
        if model is None:
            bad += 1
            print(f"FAIL     {name} starts with a word that WRAP does not know. Add it to WRAP.")
            continue
        try:
            parser.parse(model)
            print(f"parses   {name}")
        except LarkError as error:
            bad += 1
            print(f"FAIL     {name} must parse: {str(error).splitlines()[0]}")
    for name, model in INVALID.items():
        try:
            parser.parse(model)
            bad += 1
            print(f"FAIL     {name} must be refused, and the grammar accepts it")
        except LarkError:
            print(f"refused  {name}")
    for name, (model, conditions, invariants) in READS.items():
        try:
            tree = parser.parse(model)
        except LarkError as error:
            bad += 1
            print(f"FAIL     {name} must parse: {str(error).splitlines()[0]}")
            continue
        got = (texts_of(tree, "condition_expr"), texts_of(tree, "invariant"))
        if got == (conditions, invariants):
            print(f"reads    {name}")
        else:
            bad += 1
            print(f"FAIL     {name}: expected {(conditions, invariants)}, got {got}")
    total = len(from_spec) + len(from_files) + len(VALID)
    print(f"\n{total} valid models, {len(INVALID)} invalid models, "
          f"{len(READS)} read checks, {bad} failure(s)")
    return 1 if bad else 0


if __name__ == "__main__":
    sys.exit(main())
