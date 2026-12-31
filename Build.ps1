# Windows PowerShell 5.1, .NET Framework 4.8 x64. Only the mock test executable runs.
$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$options = @('/nologo','/utf8output','/codepage:65001','/optimize+','/warn:4','/platform:x64',
    "/r:$framework\WPF\WindowsBase.dll","/r:$framework\WPF\UIAutomationTypes.dll",
    "/r:$framework\WPF\UIAutomationClient.dll",'/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:Microsoft.CSharp.dll')
Push-Location -LiteralPath $PSScriptRoot
try {
    & $compiler @options /target:exe /out:Checks.exe Engine.cs Session.cs Checks.cs
    if($LASTEXITCODE -ne 0){throw 'Tests did not compile.'}
    & .\Checks.exe
    if($LASTEXITCODE -ne 0){throw 'Tests failed.'}
    & $compiler @options /target:winexe /win32icon:Mic.ico /out:WeTypeBridge-4.1.exe Engine.cs Session.cs Bridge.cs Settings.cs
    if($LASTEXITCODE -ne 0){throw 'Compilation failed.'}
    Get-FileHash -Algorithm SHA256 -LiteralPath .\WeTypeBridge-4.1.exe
} finally {
    Pop-Location
}
