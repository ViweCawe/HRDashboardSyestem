#!/usr/bin/env bash
set -euo pipefail

hr_script_dir="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
hr_repo_root="$(cd -- "$hr_script_dir/.." && pwd)"
cd "$hr_repo_root"

# Check the working tree, including files with conflicts not yet staged.
hr_unmerged="$(git diff --name-only --diff-filter=U)"
if [[ -n "$hr_unmerged" ]]; then
    printf 'Resolve these Git conflicts before verification:\n%s\n' "$hr_unmerged" >&2
    exit 1
fi

hr_marker_pattern='^[[:blank:]]*(<{7,}|={7,}|>{7,}|\|{7,})([[:blank:]].*)?$'
if git grep --untracked -n -I -E "$hr_marker_pattern" -- '*.cs' '*.razor' '*.sql' '*.csproj' '*.sqlproj' '*.props' '*.targets' '*.json' '*.sh' '*.py' '*.yml' '*.yaml'; then
    echo "Unresolved merge-conflict markers found. Resolve the intended code before building." >&2
    exit 1
else
    hr_grep_status=$?
    if [[ "$hr_grep_status" -ne 1 ]]; then
        echo "Unable to check source files for conflict markers." >&2
        exit "$hr_grep_status"
    fi
fi

git diff --check
git diff --cached --check
echo "Source checks passed: no merge conflicts, conflict markers or whitespace errors."
