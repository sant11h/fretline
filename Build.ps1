param([switch]$MiniFuse, [switch]$Gateway)

$ErrorActionPreference = 'Stop'
function Invoke-DotnetChecked {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet $args failed with code $LASTEXITCODE" }
}

Push-Location $PSScriptRoot
try {
    Invoke-DotnetChecked restore Fretline.slnx --locked-mode
    Invoke-DotnetChecked build Fretline.slnx --no-restore -c Release
    $device = @()
    if ($MiniFuse) { $device = @('--device','MiniFuse') }
    if ($Gateway) { $device += '--gateway' }
    Invoke-DotnetChecked Checks/bin/Release/net10.0-windows/Checks.dll @device
    Invoke-DotnetChecked publish Desktop -c Release -r win-x64 --self-contained true --no-restore -o artifacts/Fretline
    $folder = Join-Path $PSScriptRoot "reports/$([guid]::NewGuid().ToString('N'))"
    $options = "--smoke `"$folder`""
    if ($MiniFuse) { $options += ' --minifuse' }
    if ($Gateway) { $options += ' --gateway' }
    $app = Start-Process -WindowStyle Hidden -FilePath "$PSScriptRoot/artifacts/Fretline/Fretline.exe" -ArgumentList $options -PassThru
    if (!$app.WaitForExit(30000)) { throw "Smoke check timed out. See $folder" }
    if ($app.ExitCode -ne 0 -or !(Test-Path "$folder/passed.txt")) {
        if (Test-Path "$folder/failed.txt") { Get-Content "$folder/failed.txt" }
        throw "Desktop verification failed. See $folder"
    }
    Get-Content "$folder/passed.txt"
    Write-Host "Verified. Screenshots in $folder"
}
finally { Pop-Location }
