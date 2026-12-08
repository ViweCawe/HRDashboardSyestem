#!/usr/bin/env bash
set -euo pipefail

hr_script_dir="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
hr_repo_root="$(cd -- "$hr_script_dir/.." && pwd)"
cd "$hr_repo_root"

# Fixed local-only targets: never accept a production server or database here.
hr_instance="HRDashboard2025"
hr_test_database="HrDashboardTests_SingleCompany"
hr_dev_database="HrDashboardDev"
hr_dacpac="tests/DatabaseValidation/bin/Debug/DatabaseValidation.dacpac"
hr_artifacts="artifacts/database"
hr_checks_only=false
hr_configure_connection=false
for hr_option in "$@"; do
    case "$hr_option" in
        --checks-only) hr_checks_only=true ;;
        --configure-connection) hr_configure_connection=true ;;
        *) echo "Usage: bash scripts/setup-hr-database.sh [--checks-only | --configure-connection]" >&2; exit 2 ;;
    esac
done
if [[ "$hr_checks_only" == true && "$hr_configure_connection" == true ]]; then
    echo "--checks-only cannot configure the app connection. Choose one mode." >&2
    exit 2
fi

for hr_command in dotnet SqlLocalDB.exe; do
    if ! command -v "$hr_command" >/dev/null 2>&1; then
        echo "Required command not found: $hr_command. Run this from Git Bash with .NET 10 and SQL Server 2025 LocalDB installed." >&2
        exit 1
    fi
done

# Enumerate names rather than interpreting `info <name>` exit status as existence.
# Preserve output from both streams so a failed probe produces a useful diagnosis.
if ! hr_instance_names="$(SqlLocalDB.exe info 2>&1)"; then
    printf '%s\n' "$hr_instance_names" >&2
    echo "Unable to list LocalDB instances. No database has been published." >&2
    exit 1
fi
if ! printf '%s\n' "$hr_instance_names" | tr -d '\r' | sed 's/^[[:space:]]*//;s/[[:space:]]*$//' | grep -Fxiq -- "$hr_instance"; then
    SqlLocalDB.exe create "$hr_instance" 17.0
fi
if ! hr_instance_info="$(SqlLocalDB.exe info "$hr_instance" 2>&1)"; then
    printf '%s\n' "$hr_instance_info" >&2
    echo "Unable to inspect $hr_instance. No database has been published." >&2
    exit 1
fi
if ! printf '%s\n' "$hr_instance_info" | tr -d '\r' | grep -Eiq '^[[:space:]]*Version:[[:space:]]+17\.'; then
    printf '%s\n' "$hr_instance_info" >&2
    echo "Cannot confirm $hr_instance is SQL Server 2025 (17.x). The diagnostic output is shown above; the instance will not be upgraded or deleted." >&2
    exit 1
fi
SqlLocalDB.exe start "$hr_instance"
SqlLocalDB.exe info "$hr_instance"

hr_test_connection="Server=(localdb)\\$hr_instance;Database=$hr_test_database;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=True"
hr_dev_connection="Server=(localdb)\\$hr_instance;Database=$hr_dev_database;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=True"

# Keep Windows Git Bash from rewriting SqlPackage's /Action and /SourceFile options.
hr_sqlpackage() {
    MSYS_NO_PATHCONV=1 MSYS2_ARG_CONV_EXCL='*' dotnet tool run sqlpackage -- "$@"
}

dotnet tool restore --configfile NuGet.Config
dotnet build tests/DatabaseValidation/DatabaseValidation.sqlproj -m:1
dotnet build tests/HrDashboard.DatabaseChecks/HrDashboard.DatabaseChecks.csproj -m:1
if [[ ! -f "$hr_dacpac" ]]; then
    echo "The database build did not produce $hr_dacpac." >&2
    exit 1
fi
mkdir -p "$hr_artifacts"

hr_publish() {
    local hr_connection="$1"
    local hr_script_name="$2"
    hr_sqlpackage /Action:Script "/SourceFile:$hr_dacpac" "/TargetConnectionString:$hr_connection" "/OutputPath:$hr_artifacts/$hr_script_name" "/p:BlockOnPossibleDataLoss=True" "/p:DropObjectsNotInSource=False" "/p:DropExtendedPropertiesNotInSource=False"
    hr_sqlpackage /Action:Publish "/SourceFile:$hr_dacpac" "/TargetConnectionString:$hr_connection" "/p:BlockOnPossibleDataLoss=True" "/p:DropObjectsNotInSource=False" "/p:DropExtendedPropertiesNotInSource=False"
}

# Only synthetic fixtures are written to the disposable database.
hr_publish "$hr_test_connection" "test-deployment.sql"
HR_TEST_CONNECTION="$hr_test_connection" dotnet run --project tests/HrDashboard.DatabaseChecks --no-build

if [[ "$hr_checks_only" == true ]]; then
    echo "Database behaviour checks passed in HrDashboardTests_SingleCompany."
    echo "Checks only: no development database was published and no app connection was changed."
    exit 0
fi

# A failed SQL behaviour check exits above; it cannot reach development publication.
hr_publish "$hr_dev_connection" "dev-deployment.sql"
if [[ "$hr_configure_connection" == true ]]; then
    dotnet user-secrets set 'ConnectionStrings:HrConnection' "$hr_dev_connection" --project HrDashboard
fi

echo "Database behaviour checks passed."
echo "Development HR database: (localdb)\\$hr_instance / $hr_dev_database"
if [[ "$hr_configure_connection" == true ]]; then
    echo "HrConnection was explicitly configured for the development database above."
else
    echo "HrConnection was preserved. Use --configure-connection only to select the development database above."
fi
echo "DefaultConnection, existing LocalDB instances and Identity data were not changed."
echo "Deployment scripts: $hr_artifacts. Test fixtures remain only in $hr_test_database."
