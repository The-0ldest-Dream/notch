# Builds a single-file, self-contained BoringNotch.exe (no .NET install needed to run it).
# Requires the .NET 8 SDK:  https://dotnet.microsoft.com/download/dotnet/8.0
$ErrorActionPreference = "Stop"
$proj = Join-Path $PSScriptRoot "BoringNotch.csproj"
$out  = Join-Path $PSScriptRoot "dist"

dotnet publish $proj -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -o $out

Write-Host ""
Write-Host "Done -> $out\BoringNotch.exe" -ForegroundColor Green
