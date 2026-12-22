# Windows x64. Run from this repository with .NET 11, Node.js, GNU Rust and Zig.
param(
    [string]$Zig = 'zig',
    [string]$Rustc = 'rustc',
    [switch]$Recorded
)
$ErrorActionPreference='Stop'
function Assert-Exit { if ($LASTEXITCODE -ne 0) { throw "Benchmark command failed with code $LASTEXITCODE" } }
Push-Location "$PSScriptRoot/.."
try {
    $out='reports/bench'
    New-Item -ItemType Directory -Force $out | Out-Null
    if ($Recorded) { & ./Bench/Samples.ps1 }
    $root = & $Rustc --print sysroot
    Assert-Exit
    $linker = Join-Path $root 'lib/rustlib/x86_64-pc-windows-gnu/bin/rust-lld.exe'
    & $Rustc --edition=2021 --crate-type=lib --emit=obj -C opt-level=3 -C panic=abort Bench/kernel.rs -o "$out/rust.obj"
    Assert-Exit
    & $Zig c++ -O3 -ffp-contract=off -nostdinc++ -c Bench/kernel.cpp -o "$out/cpp.obj"
    Assert-Exit
    & $linker -flavor link /dll /noentry /export:period /export:period_rust "/out:$out/period.dll" "$out/cpp.obj" "$out/rust.obj"
    Assert-Exit
    & $Zig c++ -O3 -ffp-contract=off -target wasm32-freestanding -nostdlib '-Wl,--no-entry' '-Wl,--export=period' '-Wl,--export=__heap_base' Bench/kernel.cpp -o "$out/kernel.wasm"
    Assert-Exit
    dotnet restore Bench --locked-mode
    Assert-Exit
    dotnet build Bench -c Release --no-restore
    Assert-Exit
    Copy-Item "$out/period.dll" Bench/bin/Release/net11.0-windows
    Set-Location $out
    dotnet ../../Bench/bin/Release/net11.0-windows/Bench.dll
    Assert-Exit
    node ../../Bench/web.mjs
    Assert-Exit
} finally { Pop-Location }
