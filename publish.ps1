param(
    [ValidateSet("x64", "ARM64")] [string] $Arch = "x64",
    [string] $Version = ""
)

$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

$rid = if ($Arch -eq "ARM64") { "win-arm64" } else { "win-x64" }
$project = "src/DuhanRPC/DuhanRPC.csproj"

if (-not $Version) {
    $Version = ([xml](Get-Content $project)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
}

$out = "publish/$Arch"
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory -Force -Path "artifacts" | Out-Null

dotnet publish $project -c Release -r $rid -p:Platform=$Arch --self-contained true -p:Version=$Version -o $out
if ($LASTEXITCODE -ne 0) { throw "dotnet publish başarısız oldu." }

$zip = "artifacts/DuhanRPC-$Version-win-$Arch.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path "$out/*" -DestinationPath $zip

Write-Host ""
Write-Host "Hazır: $zip" -ForegroundColor Green
Write-Host "Kurulum sihirbazı için Inno Setup kuruluysa:"
Write-Host "  iscc /DAppVersion=$Version /DArch=$Arch installer\DuhanRPC.iss"
