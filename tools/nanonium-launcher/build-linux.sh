#!/bin/sh
# Cross-build from Linux with mono's mcs against the .NET Framework 4.8 reference assemblies (NuGet
# Microsoft.NETFramework.ReferenceAssemblies.net48). Output runs on Windows' own .NET Framework.
set -e
D="$(dirname "$0")"
R="${NET48_REFS:-/tmp/refs/net48/build/.NETFramework/v4.8}"
OUT="${1:-$D/build}"
mkdir -p "$OUT"
mcs -langversion:5 -nostdlib -optimize+ -target:winexe -win32icon:"$D/nanonium.ico" -out:"$OUT/Nanonium Launcher.exe" \
  -resource:"$D/assets/logo.png,logo.png" -resource:"$D/manifests/nanonium-1.0.sha256,nanonium-1.0.sha256" \
  -r:"$R/mscorlib.dll" -r:"$R/System.dll" -r:"$R/System.Core.dll" -r:"$R/System.Xml.dll" \
  -r:"$R/PresentationFramework.dll" -r:"$R/PresentationCore.dll" -r:"$R/WindowsBase.dll" -r:"$R/System.Xaml.dll" \
  -r:"$R/System.IO.Compression.dll" -r:"$R/System.IO.Compression.FileSystem.dll" -r:"$R/System.Web.Extensions.dll" -nowarn:1701 \
  "$D"/src/*.cs
echo "built $OUT/Nanonium Launcher.exe"
