# Builds Nanonium's shader cache without starting the game: bin\launch-nanonium.ps1 -Prewarm.
$launch = Join-Path $PSScriptRoot 'launch-nanonium.ps1'
& $launch -Prewarm @args
exit $LASTEXITCODE
