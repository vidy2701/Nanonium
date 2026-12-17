#!/bin/sh
# Cross-build from Linux with mono's mcs against the .NET Framework 4.8 reference assemblies (NuGet
# Microsoft.NETFramework.ReferenceAssemblies.net48). Output runs on Windows' own .NET Framework.
set -e
R="${NET48_REFS:-/tmp/refs/net48/build/.NETFramework/v4.8}"
OUT="${1:-$(dirname "$0")/build}"
mkdir -p "$OUT"
mcs -langversion:5 -nostdlib -optimize+ -target:winexe -win32icon:"$(dirname "$0")/nanonium.ico" -out:"$OUT/Nanonium Launcher.exe" \
  -r:"$R/mscorlib.dll" -r:"$R/System.dll" -r:"$R/System.Core.dll" -r:"$R/System.Xml.dll" \
  -r:"$R/PresentationFramework.dll" -r:"$R/PresentationCore.dll" -r:"$R/WindowsBase.dll" -r:"$R/System.Xaml.dll" \
  -r:"$R/System.IO.Compression.dll" -r:"$R/System.IO.Compression.FileSystem.dll" -nowarn:1701 \
  "$(dirname "$0")"/src/*.cs
echo "built $OUT/Nanonium Launcher.exe"
