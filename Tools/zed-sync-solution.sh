#!/usr/bin/env bash
set -euo pipefail

project_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
unity_version="$(sed -n 's/^m_EditorVersion: //p' "$project_root/ProjectSettings/ProjectVersion.txt")"
unity_editor="${UNITY_EDITOR:-$(command -v Unity || command -v unity || true)}"

if [[ -z "$unity_editor" ]]; then
  for candidate in \
    "$HOME/Unity/Hub/Editor/$unity_version/Editor/Unity" \
    "/Applications/Unity/Hub/Editor/$unity_version/Unity.app/Contents/MacOS/Unity" \
    "C:/Program Files/Unity/Hub/Editor/$unity_version/Editor/Unity.exe"; do
    if [[ -x "$candidate" ]]; then
      unity_editor="$candidate"
      break
    fi
  done
fi

if [[ -z "$unity_editor" || ! -x "$unity_editor" ]]; then
  echo "Unity $unity_version was not found. Set UNITY_EDITOR to its executable." >&2
  exit 1
fi

exec "$unity_editor" \
  -batchmode \
  -quit \
  -projectPath "$project_root" \
  -executeMethod Packages.Rider.Editor.RiderScriptEditor.SyncSolution
