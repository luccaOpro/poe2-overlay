# Arma dist/PobOverlay-X.Y.Z.zip. Con -Publish crea el tag y el release en GitHub (necesita gh).
# Uso: powershell -ExecutionPolicy Bypass -File tools/release.ps1 -Version 0.2.0 [-Publish]
param(
    [Parameter(Mandatory)][string]$Version,
    [switch]$Publish
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root

if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "La version tiene que ser X.Y.Z, no '$Version'." }
if (git status --porcelain) { throw 'El arbol de git no esta limpio: hace commit o descarta los cambios antes.' }
$csproj = [xml](Get-Content src/PobOverlay.csproj -Raw)
$declared = $csproj.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if ($declared -ne $Version) { throw "El csproj dice $declared y se pidio $Version." }

$tmp = Join-Path ([IO.Path]::GetTempPath()) ("pob-release-" + [guid]::NewGuid().ToString('N'))
try {
    $dotnet = if (Test-Path "$env:USERPROFILE\.dotnet\dotnet.exe") { "$env:USERPROFILE\.dotnet\dotnet.exe" } else { 'dotnet' }
    & $dotnet build src -c Release -nologo -v q -o $tmp
    if ($LASTEXITCODE -ne 0) { throw 'Fallo el build.' }

    $zip = Join-Path $root "dist/PobOverlay-$Version.zip"
    New-Item -ItemType Directory -Force (Split-Path $zip) | Out-Null
    if (Test-Path $zip) { Remove-Item $zip }

    # Solo lo que la app necesita; sin .pdb (el simbolo va embebido en el exe).
    $files = @(Get-ChildItem $tmp -Recurse -File | Where-Object { $_.Extension -ne '.pdb' })
    foreach ($extra in 'LICENSE', 'LICENSE.txt', 'NOTICE', 'NOTICE.txt') {
        if (Test-Path (Join-Path $root $extra)) { Copy-Item (Join-Path $root $extra) $tmp; $files += Get-Item (Join-Path $tmp $extra) }
    }
    foreach ($need in 'PobOverlay.exe', 'engine\boot.lua', 'link\Launch.lua') {
        if (-not (Test-Path (Join-Path $tmp $need))) { throw "Falta $need en el build." }
    }

    Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
    $z = [IO.Compression.ZipFile]::Open($zip, 'Create')
    try {
        foreach ($f in $files) {
            $rel = $f.FullName.Substring($tmp.Length).TrimStart('\') -replace '\\', '/'
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($z, $f.FullName, $rel, 'Optimal')
        }
    } finally { $z.Dispose() }

    $hash = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLower()
    $size = (Get-Item $zip).Length
    "Zip:    $zip"
    "SHA256: $hash"
    "Tamano: $size bytes"
    if ($size -gt 50MB) { throw 'El zip pasa el limite de 50 MB que acepta el actualizador.' }

    if ($Publish) {
        $tag = "v$Version"
        git tag $tag
        if ($LASTEXITCODE -ne 0) { throw 'No se pudo crear el tag.' }
        git push origin $tag
        if ($LASTEXITCODE -ne 0) { throw 'No se pudo subir el tag.' }
        gh release create $tag $zip --title "PobOverlay $Version" --generate-notes
        if ($LASTEXITCODE -ne 0) { throw 'No se pudo crear el release.' }
    } else {
        'Sin -Publish: no se creo tag ni release.'
    }
} finally {
    if (Test-Path $tmp) { Remove-Item $tmp -Recurse -Force }
}
