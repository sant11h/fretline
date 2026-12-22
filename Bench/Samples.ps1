$ErrorActionPreference='Stop'
$revision='8dcb7ea9116f417273ef8c030d15e7b3aa654301'
Push-Location "$PSScriptRoot/.."
try {
    if (!(Test-Path artifacts/bass-yr)) {
        git clone --quiet https://github.com/freepats/electric-bass-YR.git artifacts/bass-yr
        if ($LASTEXITCODE) { throw "Sample download failed" }
        git -C artifacts/bass-yr checkout --quiet $revision
    }
    if ((git -C artifacts/bass-yr rev-parse HEAD) -ne $revision) { throw 'Check the FreePats revision' }
    New-Item -ItemType Directory -Force reports/bench/yr | Out-Null
    foreach ($bank in Get-ChildItem artifacts/bass-yr/*.sfz) {
        foreach ($line in Get-Content -LiteralPath $bank.FullName) {
            if ($line -match '^\s*(key|pitch_keycenter)=(\d+)') { $note=$Matches[2] }
            if ($line -match '^\s*sample=(samples/(finger|pick)/.+\.flac)') {
                ffmpeg -v error -y -i "artifacts/bass-yr/$($Matches[1])" -t 0.45 -ac 1 -ar 44100 -f f32le "reports/bench/yr/$($Matches[2])-$note.raw"
                if ($LASTEXITCODE) { throw "Conversion failed" }
            }
        }
    }
} finally { Pop-Location }
