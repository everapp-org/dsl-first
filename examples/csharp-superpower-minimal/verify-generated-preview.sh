#!/usr/bin/env bash
# Regenerate from domain.dsl and verify against the committed generated-preview/ copies.
# Delegates to the cross-platform .NET CLI entry point in Generator/MainGenerator.cs.
#
#   ./verify-generated-preview.sh           # verify (exit 1 on drift)
#   ./verify-generated-preview.sh --update  # accept current output as the new snapshot
set -euo pipefail

cd "$(dirname "$0")"

if ! command -v dotnet >/dev/null 2>&1 && [[ -x "$HOME/.dotnet/dotnet" ]]; then
  export PATH="$PATH:$HOME/.dotnet"
fi

if [[ "${1:-}" == "--update" || "${1:-}" == "--update-preview" ]]; then
  exec dotnet run --nologo -- --update-preview
else
  exec dotnet run --nologo -- --verify-preview
fi
