# Baut die eine Datei fuer ein neues GitHub-Release: release\GHubLogicals.exe
# Vorher <Version> in GHubLogicals.csproj erhoehen. Geraetefotos werden bewusst nicht eingebettet.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$version = ([xml](Get-Content GHubLogicals.csproj -Encoding UTF8)).Project.PropertyGroup.Version
dotnet publish GHubLogicals.csproj -c Release -nologo -v q -o release\bau -p:Fotos=false -p:SelfContained=true -p:EnableCompressionInSingleFile=true -p:DebugType=none
if ($LASTEXITCODE) { throw 'Bauen fehlgeschlagen' }
Copy-Item release\bau\GHubLogicals.exe release\GHubLogicals.exe -Force
Write-Host "Fertig: release\GHubLogicals.exe (Version $version)"
Write-Host "Veroeffentlichen:  gh release create v$version release\GHubLogicals.exe --title v$version --notes `"Was ist neu`""
