#!/usr/bin/env pwsh
# Regenerate from domain.dsl and verify against the committed generated-preview/ copies.
# Delegates to the cross-platform .NET CLI entry point in Generator/MainGenerator.cs.
#
#   ./verify-generated-preview.ps1          # verify (exit 1 on drift)
#   ./verify-generated-preview.ps1 -Update  # accept current output as the new snapshot
param(
    [switch]$Update
)

$ErrorActionPreference = "Stop"
Push-Location $PSScriptRoot
try {
    if ($Update -or ($args -contains "--update") -or ($args -contains "--update-preview")) {
        & dotnet run --nologo -- --update-preview
    }
    else {
        & dotnet run --nologo -- --verify-preview
    }
    exit $LASTEXITCODE
}
finally {
    Pop-Location
}
