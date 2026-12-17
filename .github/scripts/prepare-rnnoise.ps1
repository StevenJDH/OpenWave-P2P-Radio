# This file is part of OpenWave P2P Radio <https://github.com/StevenJDH/OpenWave-P2P-Radio>.
# Copyright (C) 2026-2027 Steven Jenkins De Haro.
#
# OpenWave P2P Radio is free software: you can redistribute it and/or modify
# it under the terms of the GNU General Public License as published by
# the Free Software Foundation, either version 3 of the License, or
# (at your option) any later version.
#
# OpenWave P2P Radio is distributed in the hope that it will be useful,
# but WITHOUT ANY WARRANTY; without even the implied warranty of
# MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
# GNU General Public License for more details.
#
# You should have received a copy of the GNU General Public License
# along with OpenWave P2P Radio.  If not, see <http://www.gnu.org/licenses/>.

# Checks for updates, prepares, builds, tests and stages official Xiph.Org RNNoise.
# OpenWave's CMake overlay builds the upstream kernels with safe SIMD dispatch.
# Stages the matching native library and upstream license for OpenWave.Desktop.
[CmdletBinding()]
param(
    [ValidateSet('win-x64','win-arm64','linux-x64','linux-arm64','osx-x64','osx-arm64')]
    [string] $Rid,
    [ValidateSet('Prepare','Build','Rebuild','Clean','Test','Stage','Check')]
    [string] $Action = 'Build',
    # Explicit opt-out for cross builds that cannot execute the target binary.
    [switch] $SkipRuntimeValidation
)
$ErrorActionPreference = 'Stop'

function Get-WindowsArchitecture {
    if ($PSVersionTable.PSVersion.Major -ge 7) {
        return [System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString()
    }
    # Windows PowerShell 5.1 can be 32-bit or emulated. Prefer the native
    # architecture reported by Windows rather than the current process.
    if ($env:PROCESSOR_ARCHITEW6432) { return $env:PROCESSOR_ARCHITEW6432 }
    return $env:PROCESSOR_ARCHITECTURE
}

function Get-HostRid {
    if ($env:OS -eq 'Windows_NT') {
        $architecture = Get-WindowsArchitecture
        $os = 'win'
    }
    else {
        $architecture = [System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString()
        if ($IsLinux) { $os = 'linux' }
        elseif ($IsMacOS) { $os = 'osx' }
        else { throw 'Unsupported RNNoise host operating system.' }
    }
    switch ($architecture) {
        { $_ -in @('AMD64','X64') } { return "$os-x64" }
        'ARM64' { return "$os-arm64" }
        default { throw "Unsupported RNNoise host architecture: $architecture. Specify -Rid with an appropriate toolchain." }
    }
}

if ($SkipRuntimeValidation -and $Action -notin @('Build','Rebuild')) {
    throw '-SkipRuntimeValidation is supported only for Build and Rebuild.'
}
$upstream = 'https://github.com/xiph/rnnoise.git'
$sourceRevision = '70f1d256acd4b34a572f999a05c87bf00b67730d'
$expectedModelHash = '0a8755f8e2d834eff6a54714ecc7d75f9932e845df35f8b59bc52a7cfe6e8b37'

function Assert-ApplicationAvailable([string] $Name) {
    if (-not (Get-Command -Name $Name -CommandType Application -ErrorAction SilentlyContinue)) {
        throw "Required tool '$Name' was not found on PATH. Install it and reopen your terminal."
    }
}

function Invoke-CheckGit([string] $Repository, [string[]] $GitArguments) {
    & git --no-pager -C $Repository @GitArguments
    if ($LASTEXITCODE -ne 0) {
        throw "RNNoise upstream check failed: git $($GitArguments -join ' ') (exit $LASTEXITCODE). Check network access and upstream history."
    }
}

function Get-UpstreamModelHash([string] $Repository, [string] $Revision) {
    $hash = ((Invoke-CheckGit $Repository @('show', "${Revision}:model_version")) -join "`n").Trim()
    if ($hash -notmatch '^[0-9a-fA-F]{64}$') {
        throw "Unexpected model_version at $Revision. Review the upstream model format manually."
    }
    return $hash.ToLowerInvariant()
}

function Write-UpstreamComparison([string] $Repository, [string] $Candidate) {
    $counts = (Invoke-CheckGit $Repository @('rev-list','--left-right','--count',"$sourceRevision...$Candidate")) -split '\s+'
    $pinnedOnly = [int]$counts[0]
    $upstreamOnly = [int]$counts[1]
    if ($Candidate -eq $sourceRevision) {
        Write-Host 'Status: up to date with the upstream default branch.'
        return
    }
    if ($pinnedOnly -gt 0) {
        Write-Warning "The pinned revision is not an ancestor of the candidate ($pinnedOnly pinned-only commits). Review history before changing the pin."
    }
    else { Write-Host "Status: $upstreamOnly new upstream commit(s) available for review." }
    if ($upstreamOnly -gt 0) {
        Write-Host "`nUpstream-only commits (up to 30, newest first):"
        Invoke-CheckGit $Repository @('log','--oneline','--no-decorate','--max-count=30',"$sourceRevision..$Candidate") | ForEach-Object { Write-Host $_ }
    }
    Write-Host "`nChanged files (pinned revision compared with candidate):"
    Invoke-CheckGit $Repository @('diff','--stat','--no-renames','--no-ext-diff',$sourceRevision,$Candidate,'--') | ForEach-Object { Write-Host $_ }
}

function Invoke-RnnoiseCheck {
    Assert-ApplicationAvailable 'git'
    # Fetch source history only into an isolated, temporary bare repository.
    # No working-tree checkout, model archive, build or staged file is changed.
    $temporary = Join-Path ([System.IO.Path]::GetTempPath()) ("openwave-rnnoise-check-" + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $temporary | Out-Null
    try {
        Write-Host "Checking official RNNoise upstream: $upstream"
        Invoke-CheckGit $temporary @('clone','--bare','--single-branch','--no-tags','--quiet',$upstream,'.')
        $branch = (Invoke-CheckGit $temporary @('symbolic-ref','--short','HEAD')).Trim()
        $candidate = (Invoke-CheckGit $temporary @('rev-parse','HEAD')).Trim()
        # The default branch may have changed or been rewritten since pinning.
        & git -C $temporary rev-parse --verify --quiet "${sourceRevision}^{commit}" | Out-Null
        if ($LASTEXITCODE -ne 0) {
            Invoke-CheckGit $temporary @('fetch','--quiet','--no-tags','origin',$sourceRevision)
        }
        if ((Get-UpstreamModelHash $temporary $sourceRevision) -ne $expectedModelHash) {
            throw 'Pinned model checksum does not match upstream model_version. Review the existing pin before upgrading.'
        }
        $candidateModel = Get-UpstreamModelHash $temporary $candidate
        $modelChanged = if ($candidateModel -eq $expectedModelHash) { 'No' } else { 'Yes' }
        Write-Host "Pinned revision:       $sourceRevision"
        Write-Host "Upstream branch:       $branch"
        Write-Host "Candidate revision:    $candidate"
        Write-Host "Pinned model SHA-256:  $expectedModelHash"
        Write-Host "Candidate model hash:  $candidateModel"
        Write-Host "Model checksum changed: $modelChanged"
        Write-UpstreamComparison $temporary $candidate
        Write-Host "`nNo pins or native artifacts changed. Review the upgrade instructions in docs/technical/RNNOISE-BUILD.md."
    }
    finally {
        Remove-Item -LiteralPath $temporary -Recurse -Force
    }
}

# Upstream checking is independent of any build RID or native toolchain.
if ($Action -eq 'Check') {
    Invoke-RnnoiseCheck
    return
}

if (-not $Rid) { $Rid = Get-HostRid }
$Rid = $Rid.ToLowerInvariant()
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$cmakeProject = Join-Path $repoRoot 'src/OpenWave.NativeRNNoise'
$cache = Join-Path $cmakeProject '.cache'
$source = Join-Path $cache 'rnnoise-xiph-source'
$archive = Join-Path $cache "rnnoise_data-$expectedModelHash.tar.gz"
$build = Join-Path $cmakeProject "build/$Rid"
$destination = Join-Path $repoRoot "src/OpenWave.Desktop/Native/RNNoise/$Rid"

function Find-VsWhere {
    # The installer lives under Program Files (x86), independent of VS edition
    # or install location. Fall back to PATH for separately installed vswhere.
    foreach ($directory in @(${env:ProgramFiles(x86)}, $env:ProgramFiles, $env:ProgramW6432)) {
        if (-not $directory) { continue }
        $candidate = Join-Path $directory 'Microsoft Visual Studio/Installer/vswhere.exe'
        if (Test-Path -LiteralPath $candidate -PathType Leaf) { return $candidate }
    }
    $command = Get-Command vswhere.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($command) { return $command.Source }
}

function Get-VisualStudioInstances {
    $vswhere = Find-VsWhere
    if (-not $vswhere) { return }
    # Include Build Tools and preview instances; use actual executable paths
    # below instead of assuming every instance includes the CMake component.
    # Read UTF-8 from a redirected process without changing console encoding
    # (also works when the caller has no interactive console).
    $startInfo = New-Object System.Diagnostics.ProcessStartInfo
    $startInfo.FileName = $vswhere
    $startInfo.Arguments = '-products * -prerelease -format json -utf8'
    $startInfo.UseShellExecute = $false
    $startInfo.CreateNoWindow = $true
    $startInfo.RedirectStandardOutput = $true
    $startInfo.StandardOutputEncoding = [System.Text.Encoding]::UTF8
    $process = $null
    try {
        $process = [System.Diagnostics.Process]::Start($startInfo)
        $json = $process.StandardOutput.ReadToEnd()
        $process.WaitForExit()
        if ($process.ExitCode -ne 0) { throw 'vswhere could not enumerate Visual Studio installations.' }
        $instances = $json | ConvertFrom-Json
        $instances | Sort-Object { [version]$_.installationVersion } -Descending
    }
    catch { Write-Verbose "Visual Studio discovery failed: $_" }
    finally { if ($process) { $process.Dispose() } }
}

function Get-RequestedGenerator {
    $cacheFile = Join-Path $build 'CMakeCache.txt'
    if ($Action -ne 'Rebuild' -and (Test-Path -LiteralPath $cacheFile -PathType Leaf)) {
        $entry = Get-Content -LiteralPath $cacheFile | Where-Object { $_ -match '^CMAKE_GENERATOR:INTERNAL=' } | Select-Object -First 1
        if ($entry) { return $entry.Substring('CMAKE_GENERATOR:INTERNAL='.Length) }
    }
    return $env:CMAKE_GENERATOR
}

function Assert-GeneratorSupported($Capabilities, [string] $Generator, $Instances) {
    $available = @($Capabilities.generators)
    if ($env:OS -eq 'Windows_NT') {
        $available = @($available | Where-Object { $_.platformSupport -and $_.name -match '^Visual Studio \d+' })
    }
    if ($Generator) {
        $available = @($available | Where-Object { $_.name -eq $Generator })
    }
    if ($env:OS -eq 'Windows_NT' -and $Instances.Count -gt 0) {
        $installedMajors = @($Instances | ForEach-Object { ([version]$_.installationVersion).Major })
        $available = @($available | Where-Object { $_.name -match '^Visual Studio (\d+)' -and [int]$Matches[1] -in $installedMajors })
    }
    if ($available.Count -eq 0) {
        throw "No compatible CMake generator found for '$Rid' (requested: '$Generator'). On Windows use a supported Visual Studio generator; VS 2026 requires CMake 4.2 or newer."
    }
}

function Get-CMakeToolPair([string] $CMakePath, [string] $Generator, $Instances, [bool] $CheckGenerator) {
    $ctestName = if ($env:OS -eq 'Windows_NT') { 'ctest.exe' } else { 'ctest' }
    $ctestPath = Join-Path (Split-Path -Parent $CMakePath) $ctestName
    if (-not (Test-Path -LiteralPath $ctestPath -PathType Leaf)) {
        throw "Matching CTest not found alongside $CMakePath."
    }
    $json = & $CMakePath -E capabilities
    if ($LASTEXITCODE -ne 0) { throw 'Unable to query CMake capabilities.' }
    $capabilities = ($json -join "`n") | ConvertFrom-Json
    $version = [version]"$($capabilities.version.major).$($capabilities.version.minor).$($capabilities.version.patch)"
    if ($version -lt [version]'3.21') { throw "CMake $version is too old; 3.21 or newer is required." }
    $ctestVersion = & $ctestPath --version
    if ($LASTEXITCODE -ne 0 -or ($ctestVersion | Select-Object -First 1) -ne "ctest version $($capabilities.version.string)") {
        throw 'CMake and CTest must be from the same version.'
    }
    if ($CheckGenerator) { Assert-GeneratorSupported $capabilities $Generator $Instances }
    return [pscustomobject]@{ CMake = $CMakePath; CTest = $ctestPath; Version = $capabilities.version.string }
}

function Resolve-CMakeTools([bool] $CheckGenerator) {
    $instances = @()
    if ($env:OS -eq 'Windows_NT') { $instances = @(Get-VisualStudioInstances) }
    $generator = if ($CheckGenerator) { Get-RequestedGenerator }
    if ($generator -and $env:OS -eq 'Windows_NT' -and $generator -notmatch '^Visual Studio \d+') {
        throw "Windows RNNoise presets require a Visual Studio generator, not '$generator'. Unset CMAKE_GENERATOR or clean the incompatible RID cache before rebuilding."
    }
    # Prefer the caller's PATH, then the CMake binaries bundled with VS. Never
    # mix a PATH CMake with CTest from another install or modify the user's PATH.
    $candidates = @(Get-Command cmake -CommandType Application -All -ErrorAction SilentlyContinue | ForEach-Object { $_.Source })
    foreach ($instance in $instances) {
        $candidate = Join-Path $instance.installationPath 'Common7/IDE/CommonExtensions/Microsoft/CMake/CMake/bin/cmake.exe'
        if (Test-Path -LiteralPath $candidate -PathType Leaf) { $candidates += $candidate }
    }
    $failures = @()
    foreach ($candidate in ($candidates | Select-Object -Unique)) {
        try {
            $tools = Get-CMakeToolPair $candidate $generator $instances $CheckGenerator
            Write-Host "RNNoise: using CMake $($tools.Version) at $($tools.CMake)"
            return $tools
        }
        catch { $failures += "${candidate}: $_" }
    }
    $hint = 'Install CMake 3.21 or newer with CTest on PATH.'
    if ($env:OS -eq 'Windows_NT') {
        $hint = 'Install the Visual Studio C++ CMake tools for Windows component (Microsoft.VisualStudio.Component.VC.CMake.Project), or put a compatible standalone CMake/CTest pair on PATH. VS 2026 needs CMake 4.2 or newer.'
    }
    throw ("No usable CMake/CTest installation found. $hint`n" + ($failures -join "`n"))
}

function Initialize-RequiredTools {
    if ($Action -eq 'Clean') { return }
    if ($Action -in @('Prepare','Build','Rebuild','Stage')) { Assert-ApplicationAvailable 'git' }
    if ($Action -in @('Prepare','Build','Rebuild')) {
        if (-not (Test-Path (Join-Path $source 'src/rnnoise_data.c')) -or
            -not (Test-Path (Join-Path $source 'src/rnnoise_data.h'))) {
            Assert-ApplicationAvailable 'tar'
        }
    }
    if ($Action -ne 'Prepare') {
        return Resolve-CMakeTools ($Action -in @('Build','Rebuild'))
    }
}

function Initialize-UpstreamSource {
    New-Item -ItemType Directory -Force -Path $cache | Out-Null
    if (-not (Test-Path (Join-Path $source '.git'))) {
        if (Test-Path $source) { throw "Existing RNNoise source directory is not a Git checkout: $source" }
        & git clone $upstream $source
        if ($LASTEXITCODE -ne 0) { throw 'Cannot clone official Xiph.Org RNNoise source.' }
    }
    $remote = & git -C $source remote get-url origin
    if ($LASTEXITCODE -ne 0 -or ([string]$remote).Trim() -notmatch '^https://github\.com/xiph/rnnoise(?:\.git)?$') {
        throw "Unexpected RNNoise Git remote: $remote"
    }
    & git -C $source checkout --detach $sourceRevision
    if ($LASTEXITCODE -ne 0) { throw 'Cannot check out the pinned official RNNoise revision.' }
    $checkedOutRevision = & git -C $source rev-parse HEAD
    if ($LASTEXITCODE -ne 0 -or ([string]$checkedOutRevision).Trim() -ne $sourceRevision) {
        throw "RNNoise checkout does not match pinned revision $sourceRevision"
    }
}

function Initialize-ModelArchive {
    # Official Xiph source intentionally keeps its pretrained model outside Git.
    # Read its pinned model_version, download the corresponding C weights archive,
    # and always verify SHA-256 before extracting it (no model training required).
    $modelHash = (Get-Content -LiteralPath (Join-Path $source 'model_version') -Raw).Trim()
    if ($modelHash -ne $expectedModelHash) {
        throw "Unexpected RNNoise model hash $modelHash at revision $sourceRevision"
    }
    if (-not (Test-Path -LiteralPath $archive)) {
        $modelUrl = "https://media.xiph.org/rnnoise/models/rnnoise_data-$modelHash.tar.gz"
        $partial = "$archive.download"
        try {
            Write-Host "Downloading official RNNoise pretrained model: $modelUrl"
            Invoke-WebRequest -UseBasicParsing -Uri $modelUrl -OutFile $partial
            Move-Item -LiteralPath $partial -Destination $archive -Force
        }
        finally {
            if (Test-Path -LiteralPath $partial) { Remove-Item -LiteralPath $partial -Force }
        }
    }
}

function Assert-ModelArchive {
    if (-not (Test-Path -LiteralPath $archive -PathType Leaf)) {
        throw 'RNNoise model archive is missing. Run -Action Prepare first.'
    }
    $actualHash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($actualHash -ne $expectedModelHash) {
        throw "RNNoise model SHA-256 mismatch: expected $expectedModelHash, got $actualHash. Delete $archive and retry."
    }
}

function Expand-WindowsModel {
    # Windows tar.exe can reject extraction through a junction/reparse-point
    # ancestor of the repository ("Cannot extract through symlink"). Extract
    # only the required model C sources in an independent temporary directory,
    # then copy them into the checkout. Never disable tar's path safety checks.
    $staging = Join-Path ([System.IO.Path]::GetTempPath()) ("openwave-rnnoise-" + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Force -Path $staging | Out-Null
    try {
        & tar -xzf $archive -C $staging 'src/rnnoise_data.c' 'src/rnnoise_data.h'
        if ($LASTEXITCODE -ne 0) { throw 'Could not extract verified RNNoise model archive into temporary staging.' }
        foreach ($modelFile in @('src/rnnoise_data.c', 'src/rnnoise_data.h')) {
            $extracted = Join-Path $staging $modelFile
            if (-not (Test-Path -LiteralPath $extracted -PathType Leaf)) {
                throw "Required RNNoise model source is missing from the archive: $modelFile"
            }
            Copy-Item -LiteralPath $extracted -Destination (Join-Path $source $modelFile) -Force
        }
    }
    finally {
        Remove-Item -LiteralPath $staging -Recurse -Force -ErrorAction SilentlyContinue
    }
}

function Initialize-ModelSources {
    if (-not (Test-Path (Join-Path $source 'src/rnnoise_data.c')) -or
        -not (Test-Path (Join-Path $source 'src/rnnoise_data.h'))) {
        if ($env:OS -eq 'Windows_NT') {
            Expand-WindowsModel
        }
        else {
            & tar -xzf $archive -C $source 'src/rnnoise_data.c' 'src/rnnoise_data.h'
            if ($LASTEXITCODE -ne 0) { throw 'Could not extract verified RNNoise model archive.' }
        }
    }
    foreach ($required in @('src/rnnoise_data.c', 'src/rnnoise_data.h')) {
        if (-not (Test-Path (Join-Path $source $required))) {
            throw "Required RNNoise model source was not extracted: $required"
        }
    }
}

function Initialize-RnnoiseDependencies {
    Initialize-UpstreamSource
    Initialize-ModelArchive
    Assert-ModelArchive
    Initialize-ModelSources
    Write-Host "Official Xiph.Org RNNoise $sourceRevision and regular model prepared in $cache"
}

function Assert-PreparedDependencies {
    if (-not (Test-Path -LiteralPath (Join-Path $source '.git'))) {
        throw 'RNNoise source is not prepared. Run -Action Prepare first.'
    }
    $revision = & git -C $source rev-parse HEAD
    if ($LASTEXITCODE -ne 0 -or ([string]$revision).Trim() -ne $sourceRevision) {
        throw "RNNoise checkout does not match pinned revision $sourceRevision. Run -Action Prepare."
    }
    foreach ($required in @('src/rnnoise_data.c','src/rnnoise_data.h','COPYING')) {
        if (-not (Test-Path -LiteralPath (Join-Path $source $required) -PathType Leaf)) {
            throw "Missing prepared RNNoise source file: $required. Run -Action Prepare."
        }
    }
    Assert-ModelArchive
}

function Clear-RnnoiseBuild {
    # Only this RID's build and staged files; keep the shared downloads and other RIDs.
    foreach ($path in @($build, $destination)) {
        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Recurse -Force }
    }
    Write-Host "Cleaned RNNoise build and staged files for $Rid (if present)."
}

function Invoke-RnnoiseBuild {
    # Presets own the RID, compiler architecture, cache paths and Release settings.
    & ($cmakeTools.CMake) --preset $Rid
    if ($LASTEXITCODE -ne 0) { throw 'Official RNNoise CMake configuration failed.' }
    & ($cmakeTools.CMake) --build --preset $Rid --parallel
    if ($LASTEXITCODE -ne 0) { throw 'Official RNNoise native build failed.' }
}

function Invoke-RnnoiseTests {
    if (-not (Test-Path -LiteralPath (Join-Path $build 'CMakeCache.txt') -PathType Leaf)) {
        throw "RNNoise for $Rid has not been configured. Build it first."
    }
    $ridEntry = Get-Content -LiteralPath (Join-Path $build 'CMakeCache.txt') |
        Where-Object { $_ -match '^OPENWAVE_RNNOISE_RID:[^=]+=' }
    if (([string]$ridEntry) -notmatch "^OPENWAVE_RNNOISE_RID:[^=]+=$Rid$") {
        throw "CMake cache does not match $Rid. Clean and configure the correct preset."
    }
    & ($cmakeTools.CTest) --preset $Rid --no-tests=error --verbose
    if ($LASTEXITCODE -ne 0) {
        throw "RNNoise runtime validation failed for $Rid. Check the test log and target execution support (including Rosetta for macOS x64 on ARM64)."
    }
}

function Publish-RnnoiseLibrary {
    $libraryName = if ($Rid.StartsWith('win-')) { 'rnnoise.dll' } elseif ($Rid.StartsWith('osx-')) { 'librnnoise.dylib' } else { 'librnnoise.so' }
    $built = Join-Path (Join-Path $build 'artifacts/Release') $libraryName
    if (-not (Test-Path -LiteralPath $built -PathType Leaf)) {
        throw "Official RNNoise library $libraryName was not generated at $built. Build the Release preset first."
    }
    New-Item -ItemType Directory -Force -Path $destination | Out-Null
    Copy-Item -LiteralPath $built -Destination (Join-Path $destination $libraryName) -Force
    Copy-Item -LiteralPath (Join-Path $source 'COPYING') -Destination (Join-Path $destination 'RNNOISE-LICENSE.txt') -Force
    Write-Host "Official Xiph.Org RNNoise $sourceRevision, model $expectedModelHash, RID $Rid staged in $destination"
}

function Invoke-RnnoisePreparation {
    Initialize-RnnoiseDependencies
    Invoke-RnnoiseBuild
    # Validate the freshly built library before staging it. On Apple Silicon the
    # x64 executable needs Rosetta; real cross builds can opt out explicitly.
    if ($SkipRuntimeValidation) {
        Write-Warning "RNNoise runtime validation skipped for $Rid; do not release until tested on a compatible runner."
    }
    else { Invoke-RnnoiseTests }
    Publish-RnnoiseLibrary
}

# Check only the tools needed for this action before downloading or cleaning.
$cmakeTools = Initialize-RequiredTools

# Presets are located in the native project, independent of the caller's cwd.
Push-Location -LiteralPath $cmakeProject
try {
    switch ($Action) {
        'Prepare' { Initialize-RnnoiseDependencies }
        'Build' { Invoke-RnnoisePreparation }
        'Rebuild' { Clear-RnnoiseBuild; Invoke-RnnoisePreparation }
        'Clean' { Clear-RnnoiseBuild }
        'Test' { Invoke-RnnoiseTests }
        'Stage' { Assert-PreparedDependencies; Invoke-RnnoiseTests; Publish-RnnoiseLibrary }
    }
}
finally { Pop-Location }
