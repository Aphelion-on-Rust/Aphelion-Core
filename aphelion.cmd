@echo off
rem Launcher for the Aphelion CLI from a source checkout:   aphelion dev samples\CafeSample
set APHELION_ROOT=%~dp0
dotnet run --project "%~dp0tools\Aphelion.Cli" -c Release --nologo -v q -- %*
