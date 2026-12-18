#!/usr/bin/env bash
set -euo pipefail

usage() {
  cat >&2 <<'EOF'
Usage: ./audit-talkdsl-handoff.sh [--before] handoff.md [report.md]

  handoff.md  Handoff to audit (required)
  report.md   Where to write the report (default: audit-report-<handoff name>.md)
  --before    The handoff has not been run yet: audit it as a plan, so unchecked
              tasks are not reported as stale.

Examples:
  ./audit-talkdsl-handoff.sh --before handoff-new-feature.md
  ./audit-talkdsl-handoff.sh handoff-new-feature.md audit-after-run.md
EOF
}

MODE="after"
POSITIONAL=()
for arg in "$@"; do
  case "$arg" in
    --before) MODE="before" ;;
    -h|--help) usage; exit 0 ;;
    -*) echo "Error: unknown option '$arg'." >&2; usage; exit 1 ;;
    *) POSITIONAL+=("$arg") ;;
  esac
done

if [ "${#POSITIONAL[@]}" -gt 2 ]; then
  usage
  exit 1
fi

if [ "${#POSITIONAL[@]}" -eq 0 ]; then
  usage
  exit 1
fi

HANDOFF_PATH="${POSITIONAL[0]}"
HANDOFF_NAME="$(basename "$HANDOFF_PATH" .md)"
REPORT_PATH="${POSITIONAL[1]:-audit-report-$HANDOFF_NAME.md}"

if [ ! -f "$HANDOFF_PATH" ]; then
  echo "Error: handoff file '$HANDOFF_PATH' not found." >&2
  exit 1
fi
case "$HANDOFF_PATH" in
  docs/archive/*|./docs/archive/*|*/docs/archive/*)
    echo "Error: '$HANDOFF_PATH' is archived; move it out of docs/archive/ to audit it." >&2
    exit 1
    ;;
esac

if ! command -v agent >/dev/null 2>&1; then
  echo "Error: Cursor CLI ('agent') was not found in PATH." >&2
  exit 1
fi

if [ "$MODE" = "before" ]; then
  MODE_TEXT="The handoff has NOT been run yet. Audit it as a plan: check that every name, path, selector, type and diagnostic ID it relies on exists in the code today, that it does not contradict the rules, and that each task is concrete and verifiable. Do not report unchecked tasks or not-yet-built features as stale."
else
  MODE_TEXT="The handoff has already been run. Check that its checked-off tasks match the code, rules and skills as they are now, and report anything that drifted."
fi

PROMPT="Audit the handoff file $HANDOFF_PATH.
$MODE_TEXT
Read $HANDOFF_PATH, .cursor/rules/talkdsl-core.mdc, .cursor/rules/talkdsl-appir-primitives.mdc, and .cursor/skills/talkdsl-new-primitive/SKILL.md.
Also inspect CLAUDE.md (if present), .cursor/rules/*.mdc, and the TalkDSL compiler/analyzer/AppIr source files the handoff touches.
Do not read, search, cite, or report on anything under docs/archive/.
Do NOT modify or create any repository files.
Reply with only a structured Markdown report (no preamble) listing:
1. Collisions or stale names (such as SmallSharp or mismatched TDSL diagnostic IDs or attribute names),
2. Path/glob mismatches in talkdsl-appir-primitives.mdc and in paths the handoff names,
3. Rule overlaps or context bloat in alwaysApply rules, and
4. Exact proposed fixes with file paths and replacement blocks."

echo "Auditing $HANDOFF_PATH ($MODE run) ..."
agent -p --trust --output-format text "$PROMPT" > "$REPORT_PATH"
echo "Audit report written to $REPORT_PATH"
