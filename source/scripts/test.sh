#!/usr/bin/env bash
# Runs every test project and writes a report.
# Usage: scripts/test.sh [--filter <test filter>]
. "$(dirname "$0")/_common.sh"

FILTER=""
while [ $# -gt 0 ]; do
  case "$1" in
    --filter) FILTER="$2"; shift 2 ;;
    *) echo "Unknown argument: $1" >&2; exit 2 ;;
  esac
done

case "$(host_rid)" in
  *-arm64) PLATFORM="ARM64" ;;
  *) PLATFORM="x64" ;;
esac
new_report "test"

PROJECTS="$(find "$SOURCE_DIR/tests" -name '*.Tests.csproj' | sort)"
report "Platform=$PLATFORM, $(echo "$PROJECTS" | grep -c .) test project(s)"
FAILED=0

while IFS= read -r project; do
  report "== $(basename "$project" .csproj)"
  set +e
  if [ -n "$FILTER" ]; then
    OUTPUT="$(dotnet test "$project" -c Debug -p:Platform="$PLATFORM" --filter "$FILTER" 2>&1)"
  else
    OUTPUT="$(dotnet test "$project" -c Debug -p:Platform="$PLATFORM" 2>&1)"
  fi
  CODE=$?
  set -e
  echo "$OUTPUT" | grep -E 'Passed!|Failed!|Skipped |\[FAIL\]|error |Error Message|Assert\.' | while IFS= read -r line; do report "  $line"; done || true

  if [ $CODE -ne 0 ]; then
    FAILED=$((FAILED + 1))
    report "  FAILED (exit $CODE)"
  fi
done <<< "$PROJECTS"

if [ $FAILED -eq 0 ]; then report "PASSED: all test projects"; else report "FAILED: $FAILED test project(s)"; fi
echo "Report: $REPORT"
exit $FAILED
