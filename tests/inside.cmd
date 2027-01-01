@echo off
rem Runs inside Windows Sandbox. Copies the tests in, runs each part, saves results, then closes the sandbox.
set PATH=C:\Python;%PATH%
set PYTHONIOENCODING=utf-8
set PYTHONUNBUFFERED=1
mkdir C:\t & xcopy /q /y C:\in\*.py C:\t\ >nul & copy /y C:\in\*.json C:\t\ >nul 2>&1 & copy /y C:\in\*.exe C:\t\ >nul 2>&1 & copy /y C:\in\*.ps1 C:\t\ >nul 2>&1 & cd /d C:\t
for %%p in (%~1) do (
  mkdir C:\t\%%p
  set RUNNER_TEMP=C:\t\%%p
  call :one %%p
)
echo done> C:\out\done.txt
shutdown /s /t 3
exit /b
:one
set RUNNER_TEMP=C:\t\%1
echo %time% start > C:\out\%1.txt
C:\Python\python.exe app_test.py %1 >> C:\out\%1.txt 2>&1
echo exit %errorlevel% at %time% >> C:\out\%1.txt
