@echo off
if not exist "%~dp0dist\MedScribe-Windows-x64\MedScribe.exe" powershell.exe -NoProfile -File "%~dp0scripts\Build.ps1"
if exist "%~dp0dist\MedScribe-Windows-x64\MedScribe.exe" start "" "%~dp0dist\MedScribe-Windows-x64\MedScribe.exe"
