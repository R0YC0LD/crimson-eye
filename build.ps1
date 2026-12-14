# Windows ile gelen .NET Framework derleyicisi yeterlidir; ek kurulum gerekmez.
param([string]$Out = (Join-Path $env:TEMP 'CrimsonEye-build'))
$ErrorActionPreference = 'Stop'
$src = $PSScriptRoot
New-Item -ItemType Directory -Force $Out | Out-Null
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$meta = "$env:WINDIR\System32\WinMetadata"

& $csc /nologo "/out:$Out\ShaderCompiler.exe" "$src\ShaderCompiler.cs"
if ($LASTEXITCODE) { throw 'Shader araci derlenemedi' }
& "$Out\ShaderCompiler.exe" $src $Out
if ($LASTEXITCODE) { throw 'Shader derlenemedi' }

$sources = Get-ChildItem $src -Filter *.cs | Where-Object { $_.Name -ne 'ShaderCompiler.cs' } | ForEach-Object { $_.FullName }
& $csc /nologo /codepage:65001 /target:winexe /platform:x64 /optimize+ /warn:4 "/out:$Out\CrimsonEye.exe" "/win32icon:$src\eye.ico" "/win32manifest:$src\app.manifest" `
    "/resource:$Out\eye-vs.cso,eye-vs.cso" "/resource:$Out\eye-ps.cso,eye-ps.cso" "/resource:$Out\eye-cells.cso,eye-cells.cso" "/resource:$Out\eye-scene.cso,eye-scene.cso" "/resource:$src\eye.ico,eye.ico" `
    /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Management.dll /reference:Accessibility.dll /reference:System.Runtime.dll /reference:System.Runtime.InteropServices.WindowsRuntime.dll `
    "/reference:$meta\Windows.Media.winmd" "/reference:$meta\Windows.Foundation.winmd" "/reference:$meta\Windows.Storage.winmd" $sources
if ($LASTEXITCODE) { throw 'Uygulama derlenemedi' }
Write-Output "Hazir: $Out\CrimsonEye.exe"
