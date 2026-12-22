# Called by Build.ps1 after the self-contained executable passes its smoke test.
param([Parameter(Mandatory)][string]$Executable, [Parameter(Mandatory)][version]$Version)

$ErrorActionPreference = 'Stop'
$exe = Get-Item -LiteralPath $Executable
if ($exe.VersionInfo.ProductVersion.Split('+')[0] -ne $Version.ToString()) {
    throw "Fretline.exe does not match release version $Version"
}

# Stage an explicit list in an empty directory. Never package a local profile or plug-in.
$stage = New-Item -ItemType Directory -Path "reports/package-$([guid]::NewGuid().ToString('N'))"
Copy-Item -LiteralPath $exe.FullName, 'LICENSE', 'Packaging/Readme.txt', 'Packaging/Notices.txt' -Destination $stage.FullName
$licenses = New-Item -ItemType Directory -Path "$stage/Licenses"
$assets = Get-Content Desktop/obj/project.assets.json -Raw | ConvertFrom-Json
function Copy-PackageNotice([string]$Package, [string]$File, [string]$Target) {
    foreach ($root in $assets.packageFolders.PSObject.Properties.Name) {
        $source = Join-Path $root "$Package/$File"
        if (Test-Path -LiteralPath $source) {
            Copy-Item -LiteralPath $source -Destination "$licenses/$Target"
            return
        }
    }
    throw "Missing $File from $Package"
}

$packs = $assets.project.frameworks.PSObject.Properties.Value.downloadDependencies
foreach ($name in 'Microsoft.NETCore.App', 'Microsoft.WindowsDesktop.App') {
    $id = "$name.Runtime.win-x64"
    $pack = $packs | Where-Object name -eq $id
    if (!$pack) { throw "Missing runtime pack $id" }
    $runtime = $pack.version.TrimStart('[').Split(',')[0]
    $path = "$id/$runtime"
    if ($name -eq 'Microsoft.NETCore.App') {
        Copy-PackageNotice $path LICENSE.TXT dotnet.txt
        Copy-PackageNotice $path THIRD-PARTY-NOTICES.TXT dotnet-third-party.txt
    } else {
        Copy-PackageNotice $path LICENSE desktop.txt
    }
}
$tensors = ($assets.libraries.PSObject.Properties | Where-Object Name -like 'System.Numerics.Tensors/*').Value.path
Copy-PackageNotice $tensors LICENSE.TXT tensors.txt
Copy-PackageNotice $tensors THIRD-PARTY-NOTICES.TXT tensors-third-party.txt

$zip = Join-Path $PSScriptRoot '../artifacts/Fretline-win-x64.zip'
Compress-Archive -Path "$stage/*" -DestinationPath $zip -CompressionLevel Optimal -Force
$hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
"$hash  Fretline-win-x64.zip" | Set-Content -LiteralPath "$zip.sha256" -Encoding ascii
Write-Host "Packaged Fretline $Version  ($hash)"
