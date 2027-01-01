# Tests the app in Windows Sandbox: no internet, no clipboard, no graphics card, and only these test files visible.
# Parts: appfiles appapps applooks applost applight appspeed appscan applearn apptrust apppace appedge appmid appnew appold appnight appleave. Run appfiles, appscan and appspeed in separate runs: they use the same drive letter. applive opens the app on sample files and stays open.
param([string]$Parts = 'appfiles', [int]$MemoryMB = 2048, [double]$Minutes = 15, [string[]]$Also = @())
$exe = "$env:windir\System32\WindowsSandbox.exe"
if (-not (Test-Path $exe)) { 'Windows Sandbox is not turned on.'; exit 1 }
$root = Split-Path $PSScriptRoot; $app = "$root\app\bin\VHJanitor.exe"; if (-not (Test-Path $app)) { 'Build the app first: app\build.ps1'; exit 1 }
$w = Join-Path $env:TEMP "vh-sandbox-$(Get-Random)"; New-Item -ItemType Directory "$w\in", "$w\out" | Out-Null
Copy-Item (@($app, "$PSScriptRoot\app_test.py", "$PSScriptRoot\app_ui.ps1", "$PSScriptRoot\freeze_app.py", "$PSScriptRoot\inside.cmd", "$PSScriptRoot\sorter_check.json") + $Also) "$w\in"
$py = & python -c "import sys; print(sys.base_prefix)"
@"
<Configuration>
<Networking>Disable</Networking><VGpu>Disable</VGpu><ClipboardRedirection>Disable</ClipboardRedirection><AudioInput>Disable</AudioInput><VideoInput>Disable</VideoInput><PrinterRedirection>Disable</PrinterRedirection><MemoryInMB>$MemoryMB</MemoryInMB>
<MappedFolders>
<MappedFolder><HostFolder>$w\in</HostFolder><SandboxFolder>C:\in</SandboxFolder><ReadOnly>true</ReadOnly></MappedFolder>
<MappedFolder><HostFolder>$py</HostFolder><SandboxFolder>C:\Python</SandboxFolder><ReadOnly>true</ReadOnly></MappedFolder>
<MappedFolder><HostFolder>$w\out</HostFolder><SandboxFolder>C:\out</SandboxFolder><ReadOnly>false</ReadOnly></MappedFolder>
</MappedFolders>
<LogonCommand><Command>cmd.exe /c C:\in\inside.cmd "$Parts"</Command></LogonCommand>
</Configuration>
"@ | Out-File "$w\test.wsb" -Encoding utf8
Start-Process $exe "`"$w\test.wsb`""
$end = (Get-Date).AddMinutes($Minutes); while (-not (Test-Path "$w\out\done.txt") -and -not (Test-Path "$w\out\live.txt") -and (Get-Date) -lt $end) { Start-Sleep 3 }
Get-ChildItem "$w\out\*.txt" | ForEach-Object { "== $($_.BaseName)"; Get-Content $_.FullName -Encoding UTF8 }
if (-not (Test-Path "$w\out\done.txt") -and -not (Test-Path "$w\out\live.txt")) { 'Did not finish in time.' }
"results kept in $w\out"
