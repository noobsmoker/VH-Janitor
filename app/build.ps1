# Builds the app with the compiler that comes with Windows. No downloads.
$n = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"; $w = "$n\WPF"; $out = "$PSScriptRoot\bin"; New-Item -ItemType Directory -Force $out | Out-Null
$refs = "$w\PresentationFramework.dll", "$w\PresentationCore.dll", "$w\WindowsBase.dll", "$w\UIAutomationTypes.dll", 'System.Xaml.dll', 'System.Core.dll', 'System.Web.Extensions.dll', 'System.Management.dll', 'System.Windows.Forms.dll', 'System.Drawing.dll', 'Microsoft.CSharp.dll' | ForEach-Object { "/r:$_" }
$src = 'Scan', 'Learn', 'Engine', 'Dormant', 'Core', 'Draw', 'Ui', 'Program' | ForEach-Object { "$PSScriptRoot\$_.cs" }
& "$n\csc.exe" /nologo /optimize+ /warn:4 /target:winexe /platform:x64 "/win32manifest:$PSScriptRoot\app.manifest" "/resource:$PSScriptRoot\dormant_apps.json,apps.json" "/resource:$PSScriptRoot\sorter.json,sorter.json" "/out:$out\VHJanitor.exe" $refs $src
exit $LASTEXITCODE
