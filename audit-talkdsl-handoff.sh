#!/usr/bin/env bash
set -euo pipefail

if ! command -v agent >/dev/null 2>&1; then
  echo "Error: Cursor CLI ('agent') was not found in PATH." >&2
  exit 1
fi

REPORT_PATH="${1:-audit-report-handoff.md}"

PROMPT=$(cat <<'EOF'
Read handoff-cursor-architecture.md, .cursor/rules/talkdsl-core.mdc, .cursor/rules/talkdsl-appir-primitives.mdc, and .cursor/skills/talkdsl-new-primitive/SKILL.md.
Also inspect existing handoff*.md, CLAUDE.md, .cursor/rules/*.mdc, and the TalkDSL compiler/analyzer/AppIr source files.
Do NOT modify or create any repository files.
Reply with only a structured Markdown report (no preamble) listing:
1. Collisions or stale names (such as SmallSharp or mismatched TDSL diagnostic IDs or attribute names),
2. Path/glob mismatches in talkdsl-appir-primitives.mdc,
3. Rule overlaps or context bloat in alwaysApply rules, and
4. Exact proposed fixes with file paths and replacement blocks.
EOF
)

agent -p --trust --output-format text "$PROMPT" > "$REPORT_PATH"
echo "Audit report written to $REPORT_PATH"
