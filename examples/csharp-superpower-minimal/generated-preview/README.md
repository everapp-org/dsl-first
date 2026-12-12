# Generated preview

These two files are **committed copies of what the build generates** — checked in
so you can read the output without installing the .NET SDK, Superpower, and Roslyn.

| File | Derived from |
|------|--------------|
| `AgentState.cs` | the `states { … }` block of [`../Resources/domain.dsl`](../Resources/domain.dsl) |
| `Agent.cs` | the `transitions { … }` block — one guarded method per transition |

**The build is the source of truth, not these files.** Running the pipeline writes
the real output to `bin/generated-sources/dsl/` (git-ignored) and overwrites
nothing here. If you change `domain.dsl`, regenerate and refresh this folder — never
hand-edit the `.cs` files (that is exactly the drift DSL-First exists to prevent).

## Keeping the snapshot honest (manual & CI workflow)

[`../Generator/MainGenerator.cs`](../Generator/MainGenerator.cs) provides built-in,
cross-platform preview verification (`--verify-preview` / `--update-preview`), wrapped by
[`../verify-generated-preview.ps1`](../verify-generated-preview.ps1) (PowerShell) and
[`../verify-generated-preview.sh`](../verify-generated-preview.sh) (bash).

```bash
cd ..                                  # the example root (has DslGenerator.csproj)

dotnet run -- --verify-preview         # verify on any OS: prints diff and exits 1 on drift
dotnet run -- --update-preview         # accept current output as the new snapshot
```

Or via the platform wrappers:

```powershell
# Windows (PowerShell)
./verify-generated-preview.ps1
./verify-generated-preview.ps1 -Update
```

```bash
# Linux / macOS (bash)
./verify-generated-preview.sh
./verify-generated-preview.sh --update
```

The discipline: **whenever you change `domain.dsl`, the grammar, or the generator,
run `--update-preview` and commit the refreshed `generated-preview/` in the same change.**
Run `--verify-preview` before committing to confirm there's nothing stale —
a non-zero exit means the snapshot no longer matches what the build produces.
