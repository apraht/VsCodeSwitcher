#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
code_cli="${VSCODE_CLI:-/Applications/Visual Studio Code.app/Contents/Resources/app/bin/code}"
fixture_root="$PWD/.build/live-fixtures"
mkdir -p "$fixture_root/Alpha" "$fixture_root/Beta" "$fixture_root/profile/User" "$fixture_root/extensions"
printf '# Alpha\n\nVS Code Switcher test window A.\n' > "$fixture_root/Alpha/README.md"
printf '# Beta\n\nVS Code Switcher test window B.\n' > "$fixture_root/Beta/README.md"
cat > "$fixture_root/profile/User/settings.json" <<'JSON'
{
  "workbench.startupEditor": "none",
  "window.restoreWindows": "none",
  "telemetry.telemetryLevel": "off",
  "workbench.enableExperiments": false
}
JSON
for project in Alpha Beta; do
  "$code_cli" --user-data-dir "$fixture_root/profile" --extensions-dir "$fixture_root/extensions" --disable-extensions --sync off --new-window "$fixture_root/$project"
done
printf 'Opened two test windows using an isolated profile: %s\n' "$fixture_root/profile"
