#!/usr/bin/env bash
# One-shot health check: builds everything, runs the tests, saves a log you can paste back.
#   ./verify.sh            (Linux/macOS)     verify.cmd on Windows
set -u
cd "$(dirname "$0")"
LOG=verify-report.txt
{
  echo "== Aphelion Core verify ($(date)) =="
  dotnet --version || { echo "dotnet SDK not found (need .NET 8)"; exit 1; }
  echo; echo "== build =="
  dotnet build AphelionCore.sln -c Release --nologo -v q -clp:ErrorsOnly 2>&1
  BUILD=$?
  echo "build exit code: $BUILD"
  if [ $BUILD -eq 0 ]; then
    echo; echo "== tests =="
    dotnet test tests/Aphelion.Core.Tests -c Release --nologo --no-build 2>&1 | tail -n 60
  fi
} 2>&1 | tee "$LOG"
echo; echo "Saved to $LOG. If anything failed, paste the 'error' lines (or the whole file) back to me."
