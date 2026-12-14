# Uygulamayi derler, testleri calistirir ve ornek goruntuleri $Out klasorune yazar.
param([string]$Out = (Join-Path $env:TEMP 'CrimsonEye-build'), [switch]$Goruntu)
$ErrorActionPreference = 'Stop'
$src = Split-Path -Parent $PSScriptRoot
& "$src\build.ps1" -Out $Out
$meta = "$env:WINDIR\System32\WinMetadata"
$sources = @(Get-ChildItem $src -Filter *.cs | Where-Object { $_.Name -ne 'ShaderCompiler.cs' } | ForEach-Object { $_.FullName }) + "$PSScriptRoot\Tests.cs"
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /target:exe /platform:x64 /main:CrimsonEye.Tests "/out:$Out\Tests.exe" "/win32manifest:$src\app.manifest" `
    "/resource:$Out\eye-vs.cso,eye-vs.cso" "/resource:$Out\eye-ps.cso,eye-ps.cso" "/resource:$Out\eye-cells.cso,eye-cells.cso" "/resource:$Out\eye-scene.cso,eye-scene.cso" "/resource:$src\eye.ico,eye.ico" `
    /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Management.dll /reference:Accessibility.dll /reference:System.Runtime.dll /reference:System.Runtime.InteropServices.WindowsRuntime.dll `
    "/reference:$meta\Windows.Media.winmd" "/reference:$meta\Windows.Foundation.winmd" "/reference:$meta\Windows.Storage.winmd" $sources
if ($LASTEXITCODE) { throw 'Testler derlenemedi' }
if ($Goruntu) { & "$Out\Tests.exe" $Out goruntu } else { & "$Out\Tests.exe" $Out }
exit $LASTEXITCODE
