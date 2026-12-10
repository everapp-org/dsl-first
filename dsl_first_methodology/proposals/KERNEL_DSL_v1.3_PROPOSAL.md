# Kernel DSL v1.3 — Proposal (accepted)

> **Origin**: Part of the [DSL-First Methodology](https://github.com/everapp-org/dsl-first) open-source project.
> **License**: Apache 2.0 — see [LICENSE](../../LICENSE)

**Status:** Accepted on 2026-12-10 (ToT node/ftmyuvi). Merged into [`KERNEL_DSL.md`](../KERNEL_DSL.md), which now defines Kernel DSL v1.3. This file is only a pointer. It does not define the language.

**What the owner decided:**
1. The two corrections (a condition stops before `//`, `else`, `emits` and `do`; one invariant on each line) are in v1.3 (option A). `KERNEL_DSL.md` §7.2 gives the narrow incompatibility.
2. When a model has no `initial`, the initial state is the first state of `states`.
3. The keyword `none` stays. It separates "the field has no value" from the empty string `""`.
4. The merge did not wait for a second generator. `KERNEL_DSL.md` §7.2 states that one codebase (IKC4) is the evidence so far.

**Where the content is now:**
- The language, the grammar, the rules and the list of what v1.3 adds: [`KERNEL_DSL.md`](../KERNEL_DSL.md) §3.3, §3.4, §4, §4.1, §5, §6 and §7.2.
- The example models: [`examples/kernel-dsl-v1.3/`](../../examples/kernel-dsl-v1.3/README.md).
- The check: `tools/check_kernel_grammar.py`.
- The full text of the proposal, with the problem of each finding and the alternatives that were not proposed: Git commit `9887b75` (`git show 9887b75:dsl_first_methodology/proposals/KERNEL_DSL_v1.3_PROPOSAL.md`).
