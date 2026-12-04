#!/usr/bin/env bash
set -euo pipefail
project_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
unity_version="$(awk '/^m_EditorVersion:/ { print $2; exit }' "$project_dir/ProjectSettings/ProjectVersion.txt")"
unity_editor="${UNITY_EDITOR:-$HOME/Unity/Hub/Editor/$unity_version/Editor/Unity}"
exec "$unity_editor" -projectPath "$project_dir" -force-vulkan "$@"
