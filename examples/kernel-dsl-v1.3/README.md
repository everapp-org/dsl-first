# Kernel DSL v1.3: example models

Three model files in the text syntax of the [Kernel DSL](../../dsl_first_methodology/KERNEL_DSL.md) v1.3. They show the additions of v1.3 to the state machine (§3.3, §3.4, §7.2).

These three files are compiled and tested directly by the pure-.NET Kernel DSL v1.3 compiler & Roslyn Source Generator in [`dotnet/KernelDsl`](../../dotnet/KernelDsl/README.md) (`dotnet test` in `dotnet/KernelDsl/`).

| file | what it shows |
|---|---|
| [`invoice.dsl`](invoice.dsl) | each v1.3 addition once: `states in`, state values, `initial`, `final`, the source `*`, a comment after a condition and after an invariant |
| [`device.dsl`](device.dsl) | a state with no value (`none`), values with a hyphen, and a row that replaces one row of a wildcard |
| [`ikc4_tot.dsl`](ikc4_tot.dsl) | a model from a real codebase (IKC4), written in v1.3. It has 39 transitions in place of the 99 of its v1.2 form, and it gives the same 99 rows after the expansion of `*` |

`tools/check_kernel_grammar.py` builds a parser from the grammar of `KERNEL_DSL.md` §4 and reads each `.dsl` file of this folder. A file that does not parse stops the check.

```bash
pip install lark
python3 tools/check_kernel_grammar.py
```
