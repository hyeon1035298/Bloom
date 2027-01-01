# Brings tools/startup.mibc up to date with the .NET 10 SDK: the methods it names that are still there, and those this
# run compiles. Only this build includes the recorder. The demo opens the launcher and settings without activating
# them, with made-up data and no shortcuts, then closes by itself.
$ErrorActionPreference = 'Stop'
$project = Join-Path (Split-Path $PSScriptRoot -Parent) 'src\Bloom'
$out = Join-Path $project 'obj\startup-profile'
$data = Join-Path $out ([guid]::NewGuid().ToString('N'))
& dotnet publish (Join-Path $project 'Bloom.csproj') -c Release -r win-x64 --self-contained false -o $out `
    -p:BloomTrainStartup=true -p:IntermediateOutputPath=obj/startup-profile-build/ -nologo -v q
if ($LASTEXITCODE) { throw "Training build failed ($LASTEXITCODE)" }
$env:BLOOM_START_LIST = Join-Path $PSScriptRoot 'startup.mibc'
# Let the demo write its own files on exit, then include loading those files in the profile.
foreach ($pass in 'seed', 'profile') {
    $capture = Join-Path $data $pass
    & (Join-Path $out 'Bloom.exe') --demo --no-tray --no-hook --lang ko --data $data --capture $capture --qa-set startup-profile | Out-Null
    $errorFile = Join-Path $capture 'error.txt'
    if (Test-Path -LiteralPath $errorFile) { throw (Get-Content -LiteralPath $errorFile -Raw) }
    if ($LASTEXITCODE) { throw "Training run failed ($LASTEXITCODE)" }
}
Copy-Item -LiteralPath (Join-Path $capture 'startup.mibc') -Destination $PSScriptRoot -PassThru
