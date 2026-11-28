$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
dotnet restore Shrine.csproj
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
dotnet build Shrine.csproj -c Release --no-restore
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Copy-Item bin/Release/net472/ShrineNomad.dll ../ShrineBeta/ShrineNomad.dll -Force
# Refresh SHA256SUMS.json for the whole mod folder (informational; the game does not read it).
try {
    $root = (Resolve-Path ../ShrineBeta).Path
    $sums = [ordered]@{}
    Get-ChildItem $root -Recurse -File | Where-Object { $_.Name -ne 'SHA256SUMS.json' } |
        Sort-Object { $_.FullName.Substring($root.Length + 1).Replace('\', '/') } -CaseSensitive | ForEach-Object {
            $rel = $_.FullName.Substring($root.Length + 1).Replace('\', '/')
            $sums[$rel] = (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLower()
        }
    ($sums | ConvertTo-Json) | Out-File (Join-Path $root 'SHA256SUMS.json') -Encoding ascii
} catch { Write-Warning "SHA256SUMS.json not refreshed: $_" }
Write-Host "Built ShrineNomad.dll into ..\ShrineBeta"
