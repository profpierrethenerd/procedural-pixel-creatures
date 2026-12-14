#!/usr/bin/env bash
# Shared helpers for the Linux/macOS scripts. Finds the Godot .NET 4.5.2 executable:
#   1. $GODOT (full path to the editor/binary)
#   2. "godot" / "godot4" / "Godot_v4.5.2-stable_mono_linux.x86_64" in PATH
set -euo pipefail
REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"

find_godot() {
  if [[ -n "${GODOT:-}" && -x "${GODOT}" ]]; then echo "${GODOT}"; return 0; fi
  for c in godot godot4 Godot_v4.5.2-stable_mono_linux.x86_64 Godot_v4.5.2-stable_mono_linux.arm64; do
    if command -v "$c" >/dev/null 2>&1; then command -v "$c"; return 0; fi
  done
  echo "Godot .NET 4.5.2 not found. Set GODOT=/path/to/Godot_v4.5.2-stable_mono_linux.x86_64" >&2
  return 1
}

build_csharp() {
  # dotnet build is the fastest path; without the .NET SDK (or if it fails, e.g. offline before the Godot
  # editor registered its bundled NuGet packages) Godot builds the solution itself
  if command -v dotnet >/dev/null 2>&1; then
    if dotnet build "${REPO_ROOT}/ProceduralPixelCreatures.sln" -nologo -v q; then return 0; fi
    echo "dotnet build failed, trying the build via Godot ..." >&2
  fi
  "$(find_godot)" --headless --path "${REPO_ROOT}" --build-solutions --quit
}

sync_git() {
  # Best-effort automatic sync: fetch origin, then fast-forward main only when
  # the working tree is clean. Never rewrites local commits or dirty files.
  if ! command -v git >/dev/null 2>&1; then
    echo "Git not found, skipping automatic sync."
    return 0
  fi
  git fetch origin >/dev/null 2>&1 || true
  if [[ -n "$(git status --porcelain)" ]]; then
    echo "Git sync: working tree is dirty, skipping pull."
    return 0
  fi
  local branch
  branch="$(git rev-parse --abbrev-ref HEAD)"
  if [[ "$branch" != "main" ]]; then return 0; fi
  local remote local
  remote="$(git rev-parse origin/main 2>/dev/null || true)"
  local="$(git rev-parse HEAD 2>/dev/null || true)"
  if [[ -z "$remote" || "$remote" == "$local" ]]; then return 0; fi
  if git merge --ff-only origin/main; then
    echo "Git sync: pulled origin/main (fast-forward)."
  fi
}
