# Builds the release copy of Bloom into dist\app and checks it.
#   framework-dependent win-x64 (needs the .NET 10 Desktop Runtime, already on this PC).
#   By default precompile the methods on startup.mibc's path through the launcher (tools/profile-start.ps1).
#   The SDK restores crossgen2 from NuGet. -ReadyToRun compiles everything; -ReadyToRun:$false skips it.
#   -Addon <folder>[,<folder>...] puts add-on bundles (folders with addon.json) in dist\app\addons\<id>, for a local
#   install or a test build; Bloom uses them until a later release of one is downloaded. Releases carry none
#   (Settings > Add-ons downloads them from the latest release of each repository addons\catalog.json lists).
#   -Out <folder> builds there instead of dist\app (the release workflow's publish folder); it is emptied first.
param([switch]$ReadyToRun, [string[]]$Addon, [string]$Out)
$ErrorActionPreference = 'Stop'

$root = Split-Path $PSScriptRoot -Parent
$proj = Join-Path $root 'src\Bloom\Bloom.csproj'
$out = if ($Out) { $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Out) } else { Join-Path $root 'dist\app' }

if (Test-Path -LiteralPath $out) { Remove-Item -LiteralPath $out -Recurse -Force }
$publish = @('publish', $proj, '-c', 'Release', '-r', 'win-x64', '--self-contained', 'false', '-o', $out, '-nologo', '-v', 'q')
$startupProfile = Join-Path $PSScriptRoot 'startup.mibc'
$r2r = if ($ReadyToRun) { 'true' } else { 'false' }
if (-not $PSBoundParameters.ContainsKey('ReadyToRun') -and (Test-Path -LiteralPath $startupProfile -PathType Leaf)) {
    # Do not reuse a full ReadyToRun image from another publish. The SDK tracks the profile as an input.
    try {
        & dotnet @publish -p:PublishReadyToRun=true "-p:BloomStartupProfile=$startupProfile" -p:PublishReadyToRunCrossgen2ExtraArgs=--partial -p:IntermediateOutputPath=obj/startup-r2r/
        if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)" }
        $r2r = 'profile'
    } catch {
        Write-Warning "Could not precompile the startup profile. Retrying without ReadyToRun. $_"
    }
}
if ($r2r -ne 'profile') {
    & dotnet @publish "-p:PublishReadyToRun=$r2r"
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)" }
}
# the elevated Win-key helper (issue #3), NativeAOT beside Bloom.exe: needs the C++ build tools (Visual Studio's
# "Desktop development with C++" or the Build Tools)
& dotnet publish (Join-Path $root 'src\WinKeyHelper\WinKeyHelper.csproj') -c Release -r win-x64 -o $out -nologo -v q
if ($LASTEXITCODE -ne 0) { throw "WinKeyHelper publish failed ($LASTEXITCODE)" }

# what the installed copy needs
foreach ($name in 'Bloom.exe', 'Bloom.dll', 'Bloom.runtimeconfig.json', 'WinKeyHelper.exe') {
    if (-not (Test-Path -LiteralPath (Join-Path $out $name))) { throw "missing $name" }
}
# the helper is native (no .NET host reading the user's DOTNET_* variables when it runs elevated) and its file
# version's major number is the protocol Bloom checks
if (Test-Path -LiteralPath (Join-Path $out 'WinKeyHelper.dll')) { throw 'WinKeyHelper is not NativeAOT' }
$proto = [regex]::Match((Get-Content -LiteralPath (Join-Path $root 'src\WinKeyHelper\Shared\WinKeyProtocol.cs') -Raw), 'const string Version = "(\d+)"').Groups[1].Value
if ([Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $out 'WinKeyHelper.exe')).FileMajorPart -ne [int]$proto) { throw 'WinKeyHelper.exe file version is not the protocol' }
$rc = Get-Content -LiteralPath (Join-Path $out 'Bloom.runtimeconfig.json') -Raw | ConvertFrom-Json
$gc = $rc.runtimeOptions.configProperties
if ($gc.'System.GC.Concurrent' -ne $false -or $gc.'System.GC.ConserveMemory' -ne 5) { throw 'runtimeconfig lacks the GC settings' }
# the embedded Everything (third_party\Everything): voidtools' exe byte for byte, the SHA-256 Bloom checks before it
# copies or runs it (EverythingSetup.ExeSha256) and voidtools' valid signature, with its license as published
$evDir = Join-Path $out 'Everything'
$evExe = Join-Path $evDir 'Everything.exe'
foreach ($name in 'Everything.exe', 'License.txt') {
    if (-not (Test-Path -LiteralPath (Join-Path $evDir $name))) { throw "missing Everything\$name" }
}
$evWant = [regex]::Match((Get-Content -LiteralPath (Join-Path $root 'src\WinKeyHelper\Shared\EverythingSetup.cs') -Raw), 'const string ExeSha256 = "([0-9a-f]{64})"').Groups[1].Value
if (-not $evWant) { throw 'EverythingSetup.ExeSha256 not found' }
$evHash = (Get-FileHash -LiteralPath $evExe -Algorithm SHA256).Hash
if ($evHash -ne $evWant) { throw "Everything.exe SHA256 $evHash is not EverythingSetup.ExeSha256 $evWant" }
$evSig = Get-AuthenticodeSignature -LiteralPath $evExe
$evSigner = if ($evSig.SignerCertificate) { $evSig.SignerCertificate.GetNameInfo([Security.Cryptography.X509Certificates.X509NameType]::SimpleName, $false) } else { '' }
if ($evSig.Status -ne 'Valid' -or $evSigner -ne 'voidtools PTY LTD') { throw "Everything.exe signature: $($evSig.Status), signer '$evSigner'" }
$evLicenseWant = [regex]::Match((Get-Content -LiteralPath (Join-Path $root 'src\WinKeyHelper\Shared\EverythingSetup.cs') -Raw), 'const string LicenseSha256 = "([0-9a-f]{64})"').Groups[1].Value
if (-not $evLicenseWant) { throw 'EverythingSetup.LicenseSha256 not found' }
$evLicense = (Get-FileHash -LiteralPath (Join-Path $evDir 'License.txt') -Algorithm SHA256).Hash
if ($evLicense -ne $evLicenseWant) { throw "Everything\License.txt SHA256 $evLicense is not EverythingSetup.LicenseSha256" }
if ((Get-FileHash -LiteralPath (Join-Path $root 'third_party\Everything\License.txt') -Algorithm SHA256).Hash -ne $evLicenseWant) { throw 'third_party\Everything\License.txt is not EverythingSetup.LicenseSha256' }
'Everything\Everything.exe: SHA256 {0}, signed by {1}; License.txt SHA256 {2}' -f $evHash, $evSigner, $evLicense
# the built-in OCR (Ocr\RapidOcr.cs): ONNX Runtime's native library beside Bloom.exe, and in Ocr\ every model and the
# license of third_party\RapidOCR, byte for byte (Bloom falls back to Windows OCR without them: a build must not)
if (-not (Test-Path -LiteralPath (Join-Path $out 'onnxruntime.dll'))) { throw 'missing onnxruntime.dll' }
# ONNX Runtime's import libraries are for C++ builds only (Bloom.csproj, BloomNoImportLibs)
if (Get-ChildItem -LiteralPath $out -Filter '*.lib' -File) { throw 'import libraries (*.lib) in the output' }
$ocrFrom = Join-Path $root 'third_party\RapidOCR'
$ocrFiles = @(Get-ChildItem -LiteralPath $ocrFrom -File | Where-Object { $_.Extension -eq '.onnx' -or $_.Name -eq 'License.txt' })
if (@($ocrFiles | Where-Object { $_.Extension -eq '.onnx' }).Count -ne 5) { throw 'third_party\RapidOCR should hold 5 models' }
foreach ($f in $ocrFiles) {
    $to = Join-Path $out "Ocr\$($f.Name)"
    if (-not (Test-Path -LiteralPath $to)) { throw "missing Ocr\$($f.Name)" }
    if ((Get-FileHash -LiteralPath $to -Algorithm SHA256).Hash -ne (Get-FileHash -LiteralPath $f.FullName -Algorithm SHA256).Hash) { throw "Ocr\$($f.Name) differs from third_party\RapidOCR" }
}
$ocrMb = (@(Get-ChildItem -LiteralPath (Join-Path $out 'Ocr') -File) + @(Get-Item -LiteralPath (Join-Path $out 'onnxruntime.dll')) | Measure-Object Length -Sum).Sum / 1MB
'Ocr\: {0} files and onnxruntime.dll, {1:0.0} MB' -f $ocrFiles.Count, $ocrMb
# the Visual C++ runtime for a PC whose own is too old for ONNX Runtime (Ocr\OcrRuntime.cs names the files): Microsoft's,
# unchanged, from the folder Visual Studio keeps for handing them on with a program, and no older than what built
# onnxruntime.dll (its linker's version)
$vcNames = @([regex]::Matches((Get-Content -LiteralPath (Join-Path $root 'src\Bloom\Ocr\OcrRuntime.cs') -Raw), '"(\w+\.dll)"') | ForEach-Object { $_.Groups[1].Value })
if (-not $vcNames) { throw 'OcrRuntime.Files not found' }
function VersionOf([string]$path) {
    $v = [Diagnostics.FileVersionInfo]::GetVersionInfo($path)
    [version]::new($v.FileMajorPart, $v.FileMinorPart, $v.FileBuildPart, $v.FilePrivatePart)
}
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$vcFrom = & $vswhere -products * -find "VC\Redist\MSVC\*\x64\Microsoft.VC*.CRT\$($vcNames[0])" | Sort-Object { VersionOf $_ } | Select-Object -Last 1
if (-not $vcFrom) { throw "Visual Studio's redistributable C++ files were not found (component Microsoft.VisualStudio.Component.VC.Redist.14.Latest)" }
$onnx = [IO.File]::ReadAllBytes((Join-Path $out 'onnxruntime.dll'))
$pe = [BitConverter]::ToInt32($onnx, 0x3c)
$built = [version]::new($onnx[$pe + 26], $onnx[$pe + 27])
$vcTo = Join-Path $out 'Ocr\Runtime'
New-Item -ItemType Directory -Path $vcTo | Out-Null
foreach ($name in $vcNames) {
    $to = Join-Path $vcTo $name
    Copy-Item -LiteralPath (Join-Path (Split-Path $vcFrom) $name) -Destination $to
    $sig = Get-AuthenticodeSignature -LiteralPath $to
    if ($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Subject -notmatch 'O=Microsoft Corporation') { throw "Ocr\Runtime\$name signature: $($sig.Status)" }
    if ((VersionOf $to) -lt $built) { throw "Ocr\Runtime\$name $(VersionOf $to) is older than what built onnxruntime.dll ($built)" }
}
'Ocr\Runtime\: {0} files, {1}, onnxruntime.dll built with {2}' -f $vcNames.Count, (VersionOf $to), $built
# no debug leftovers
$pdb = @(Get-ChildItem -LiteralPath $out -Filter *.pdb)
foreach ($f in $pdb) { Remove-Item -LiteralPath $f.FullName }

# each add-on: only the files its addon.json lists, each with the SHA-256 it gives, and a host protocol this Bloom
# speaks. LICENSE and SOURCE.txt are notices addon.json does not hash; they go along when the bundle has them.
foreach ($a in @($Addon | Where-Object { $_ })) {
    # addon.json is UTF-8 with no BOM; Windows PowerShell 5.1 reads that as the system code page unless told
    $manifest = Get-Content -LiteralPath (Join-Path $a 'addon.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($manifest.id -notmatch '^[a-z0-9-]+$') { throw "add-on id '$($manifest.id)' is not lowercase letters, digits and -" }
    $known = [regex]::Match((Get-Content -LiteralPath (Join-Path $root 'src\Bloom\Addons\AddonProtocol.cs') -Raw), 'const int Version = (\d+);').Groups[1].Value
    if ($manifest.host.protocol -ne [int]$known) { throw "add-on host protocol $($manifest.host.protocol), this Bloom speaks $known" }
    $dir = Join-Path $out "addons\$($manifest.id)"
    if (Test-Path -LiteralPath $dir) { throw "add-on '$($manifest.id)' is given twice" }
    New-Item -ItemType Directory -Path $dir | Out-Null
    foreach ($f in $manifest.files.PSObject.Properties) {
        if ($f.Name -notmatch '^[\w.-]+$') { throw "add-on file '$($f.Name)' is not a plain file name" }
        $from = Join-Path $a $f.Name
        if ((Get-FileHash -LiteralPath $from -Algorithm SHA256).Hash -ne $f.Value) { throw "$($f.Name) does not match addon.json" }
        Copy-Item -LiteralPath $from -Destination $dir
    }
    Copy-Item -LiteralPath (Join-Path $a 'addon.json') -Destination $dir
    $notices = @('LICENSE', 'SOURCE.txt' | Where-Object { Test-Path -LiteralPath (Join-Path $a $_) })
    foreach ($n in $notices) { Copy-Item -LiteralPath (Join-Path $a $n) -Destination $dir -Force }
    if (-not (Test-Path -LiteralPath (Join-Path $dir $manifest.host.exe))) { throw 'the host exe is not among the files' }
    $noticeText = if ($notices.Count) { $notices -join ', ' } else { 'none' }
    'addons\{0}: {1} ({2}), {3} files, notices: {4}' -f $manifest.id, $manifest.version, $manifest.license, @($manifest.files.PSObject.Properties).Count, $noticeText
}

$files = @(Get-ChildItem -LiteralPath $out -Recurse -File)
$mb = ($files | Measure-Object Length -Sum).Sum / 1MB
$hash = (Get-FileHash -LiteralPath (Join-Path $out 'Bloom.dll') -Algorithm SHA256).Hash
'{4}: {0} files, {1:0.0} MB, ReadyToRun {2}, Bloom.dll SHA256 {3}' -f $files.Count, $mb, $r2r, $hash, $out
