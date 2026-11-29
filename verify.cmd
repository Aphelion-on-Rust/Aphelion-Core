@echo off
rem One-shot health check: builds everything, runs the tests, saves verify-report.txt
cd /d "%~dp0"
(
  dotnet --version
  echo == build ==
  dotnet build AphelionCore.sln -c Release --nologo -v q -clp:ErrorsOnly
  echo build exit code: %ERRORLEVEL%
  if %ERRORLEVEL%==0 (
    echo == tests ==
    dotnet test tests\Aphelion.Core.Tests -c Release --nologo --no-build
  )
) > verify-report.txt 2>&1
type verify-report.txt
echo.
echo Saved to verify-report.txt. If anything failed, paste the error lines back to me.
