# Builds Nanonium Launcher.exe with the C# compiler that ships with Windows (.NET Framework 4.x), nothing to install.
param([string]$Out = (Join-Path $PSScriptRoot 'build'))
$ErrorActionPreference = 'Stop'
$fw = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
New-Item -ItemType Directory -Force $Out | Out-Null
$src = Get-ChildItem (Join-Path $PSScriptRoot 'src') -Filter *.cs | ForEach-Object { $_.FullName }
& "$fw\csc.exe" /nologo /target:winexe /platform:anycpu /optimize "/win32icon:$(Join-Path $PSScriptRoot 'nanonium.ico')" "/out:$Out\Nanonium Launcher.exe" `
    "/resource:$(Join-Path $PSScriptRoot 'assets\logo.png'),logo.png" "/resource:$(Join-Path $PSScriptRoot 'manifests\nanonium-1.0.sha256'),nanonium-1.0.sha256" `
    "/reference:$fw\WPF\PresentationFramework.dll" "/reference:$fw\WPF\PresentationCore.dll" "/reference:$fw\WPF\WindowsBase.dll" `
    "/reference:$fw\System.Xaml.dll" /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll /reference:System.Web.Extensions.dll $src
if ($LASTEXITCODE -ne 0) { throw 'build failed' }
Write-Host "built $Out\Nanonium Launcher.exe"
