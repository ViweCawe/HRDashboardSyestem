#!/usr/bin/env bash
set -euo pipefail

hr_script_dir="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
hr_repo_root="$(cd -- "$hr_script_dir/.." && pwd)"
cd "$hr_repo_root"

if ! command -v dotnet >/dev/null 2>&1; then
    echo "Install the .NET 10 SDK and reopen Git Bash before formatting." >&2
    exit 1
fi

hr_format_options=()
case "${1:-}" in
    "") ;;
    --check) hr_format_options+=(--verify-no-changes) ;;
    *) echo "Usage: bash scripts/format-code.sh [--check]" >&2; exit 2 ;;
esac
if [[ "$#" -gt 1 ]]; then
    echo "Usage: bash scripts/format-code.sh [--check]" >&2
    exit 2
fi

# Format authored C# only; preserve the template Identity code and generated files.
mapfile -d '' hr_sources < <(git ls-files --cached --others --exclude-standard -z -- \
    ':(glob)ClassLibrary/**/*.cs' \
    'HrDashboard/Program.cs' \
    ':(glob)HrDashboard/Security/**/*.cs' \
    ':(glob)HrDashboard/Diagnostics/**/*.cs' \
    ':(glob)HrDashboard/Components/Shared/**/*.cs' \
    ':(glob)tests/HrDashboard.Tests/**/*.cs' \
    ':(glob)tests/HrDashboard.DatabaseChecks/**/*.cs')

if [[ "${#hr_sources[@]}" -eq 0 ]]; then
    echo "No authored C# files found." >&2
    exit 1
fi

dotnet format whitespace --folder . --include "${hr_sources[@]}" "${hr_format_options[@]}"
