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

[CmdletBinding()]
param(
    [ValidateSet('win-x64', 'win-arm64', 'linux-x64', 'linux-arm64', 'osx-x64', 'osx-arm64')]
    [string] $Rid,
    [ValidateSet('Prepare', 'Build', 'Rebuild', 'Clean', 'Test', 'Stage', 'Check')]
    [string] $Action = 'Build'
)

$ErrorActionPreference = 'Stop'

. (Join-Path $PSScriptRoot 'shared/ffmpeg-tools.ps1')

$repo = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$project = Join-Path $repo 'src/OpenWave.NativeFFmpeg'
$entryScript = $PSCommandPath
$pins = Get-Content -LiteralPath (Join-Path $project 'cmake/pins.json') -Raw | ConvertFrom-Json
$upstream = 'https://github.com/microsoft/vcpkg.git'

function Invoke-FfmpegCheck {
    $head = & git ls-remote $upstream refs/heads/master

    if ($LASTEXITCODE -ne 0 -or -not $head) {
        throw 'Unable to query vcpkg upstream.'
    }

    $revision = ($head -split '\s+')[0]

    if ($revision -notmatch '^[0-9a-f]{40}$') {
        throw 'Unexpected vcpkg upstream revision.'
    }

    Write-Host "Pinned vcpkg: $($pins.vcpkgRevision); upstream: $revision"
    $ports = @(
        @{
            name = 'ffmpeg'
            pin = $pins.ffmpeg.version
        },
        @{
            name = 'mp3lame'
            pin = $pins.lame.version
        }
    )

    foreach ($entry in $ports) {
        $latest = Invoke-RestMethod -Uri "https://raw.githubusercontent.com/microsoft/vcpkg/$revision/ports/$($entry.name)/vcpkg.json"
        Write-Host "$($entry.name): pinned $($entry.pin), upstream port $($latest.version)"
    }
    Write-Host 'No pins, build inputs or artifacts changed. Compare upstream release/security notices before upgrading.'
}

if ($Action -eq 'Check') {
    Invoke-FfmpegCheck
    return
}

$hostRid = Get-FfmpegHostRid

if (-not $Rid) {
    $Rid = $hostRid
}

$Rid = $Rid.ToLowerInvariant()

if ($Rid.Split('-')[0] -ne $hostRid.Split('-')[0]) {
    throw 'Cross-operating-system builds are not supported.'
}

if ($Rid.StartsWith('linux-') -and $Rid -ne $hostRid) {
    throw 'Use a matching Linux architecture and glibc baseline.'
}

if ($hostRid -eq 'osx-x64' -and $Rid -eq 'osx-arm64' -and $Action -in @('Build', 'Rebuild', 'Test', 'Stage')) {
    throw 'Use an Apple Silicon host to build and execute ARM64 FFmpeg.'
}

if ($hostRid -eq 'win-x64' -and $Rid -eq 'win-arm64' -and $Action -in @('Build', 'Rebuild', 'Test', 'Stage')) {
    throw 'Use a Windows ARM64 host for executable validation; the build is not staged without target execution.'
}

$cache = Get-FfmpegCacheRoot $repo
$downloads = Join-Path $cache 'downloads'
$vcpkg = Join-Path $cache "vcpkg-$($pins.vcpkgRevision)"
$build = Join-Path $cache "build/$Rid"
$destination = Join-Path $repo "artifacts/ffmpeg/$Rid"
$projectDestinations = @(@('Desktop', 'Caster') | ForEach-Object {
    [IO.Path]::GetFullPath((Join-Path $repo "src/OpenWave.$_/Native/FFmpeg/$Rid"))
})
$triplet = "openwave-$Rid"
$installed = Join-Path $build 'installed'
$executable = if ($Rid.StartsWith('win-')) {
    'openwave-ffmpeg.exe'
} else {
    'openwave-ffmpeg'
}
$binary = Join-Path $installed "$triplet/tools/ffmpeg/$executable"
$overlay = Join-Path $build 'ports'
$triplets = Join-Path $build 'triplets'

function Assert-FfmpegPins {
    $revision = & git -C $vcpkg rev-parse HEAD

    if ($LASTEXITCODE -ne 0 -or $revision -ne $pins.vcpkgRevision) {
        throw 'Cached vcpkg checkout does not match the pinned revision.'
    }

    $changes = & git -C $vcpkg status --porcelain --untracked-files=no

    if ($LASTEXITCODE -ne 0 -or $changes) {
        throw 'Tracked vcpkg build recipes are modified. Use a clean pinned checkout.'
    }

    Test-FfmpegHash (Join-Path $downloads $pins.ffmpeg.file) $pins.ffmpeg.sha512
    Test-FfmpegHash (Join-Path $downloads $pins.lame.file) $pins.lame.sha256 SHA256
}

function Initialize-FfmpegSources {
    New-Item -ItemType Directory -Force -Path $downloads | Out-Null
    if (-not (Test-Path -LiteralPath (Join-Path $vcpkg '.git'))) {
        if (Test-Path -LiteralPath $vcpkg) {
            throw "Unexpected vcpkg cache directory: $vcpkg"
        }

        $pending = "$vcpkg.pending"

        if (Test-Path -LiteralPath $pending) {
            throw "Incomplete preparation: remove $pending and retry."
        }

        New-Item -ItemType Directory -Path $pending | Out-Null

        try {
            Invoke-FfmpegTool 'git' @('-C', $pending, 'init', '--quiet')
            Invoke-FfmpegTool 'git' @('-C', $pending, 'config', 'core.autocrlf', 'false')
            Invoke-FfmpegTool 'git' @('-C', $pending, 'fetch', '--depth=1', $upstream, $pins.vcpkgRevision)
            Invoke-FfmpegTool 'git' @('-C', $pending, 'checkout', '--detach', '--quiet', 'FETCH_HEAD')

            $head = & git -C $pending rev-parse HEAD

            if ($LASTEXITCODE -ne 0 -or $head -ne $pins.vcpkgRevision) {
                throw 'Unexpected vcpkg checkout.'
            }

            Move-Item -LiteralPath $pending -Destination $vcpkg
        } finally {
            Remove-Item -LiteralPath $pending -Recurse -Force -ErrorAction SilentlyContinue
        }
    }

    Get-FfmpegSource $pins.ffmpeg $downloads
    Get-FfmpegSource $pins.lame $downloads
    Assert-FfmpegPins
}

function Initialize-FfmpegOverlay {
    $sourcePort = Join-Path $vcpkg 'ports/ffmpeg'
    $manifest = Get-Content -LiteralPath (Join-Path $sourcePort 'vcpkg.json') -Raw | ConvertFrom-Json
    $lameSource = Join-Path $project 'cmake/ports/mp3lame'
    $lame = Get-Content -LiteralPath (Join-Path $lameSource 'vcpkg.json') -Raw | ConvertFrom-Json

    if ($manifest.version -ne $pins.ffmpeg.version -or $lame.version -ne $pins.lame.version) {
        throw 'Pinned port versions do not match the source manifest.'
    }

    $port = Join-Path $overlay 'ffmpeg'

    if (Test-Path -LiteralPath $port) {
        Remove-Item -LiteralPath $port -Recurse -Force
    }

    New-Item -ItemType Directory -Force -Path $overlay, $triplets | Out-Null
    Copy-Item -LiteralPath $sourcePort -Destination $port -Recurse

    $lamePort = Join-Path $overlay 'mp3lame'

    if (Test-Path -LiteralPath $lamePort) {
        Remove-Item -LiteralPath $lamePort -Recurse -Force
    }

    Copy-Item -LiteralPath $lameSource -Destination $lamePort -Recurse
    Copy-Item -LiteralPath (Join-Path $project 'cmake/pins.json') -Destination $lamePort
    Copy-Item -LiteralPath (Join-Path $project 'cmake/AudioProfile.cmake') -Destination $port
    $file = Join-Path $port 'portfile.cmake'
    $content = [IO.File]::ReadAllText($file)
    $anchor = 'message(STATUS "Building Options: ${OPTIONS}")'

    if ([regex]::Matches($content, [regex]::Escape($anchor)).Count -ne 1) {
        throw 'FFmpeg port configuration changed; review AudioProfile.cmake before changing the pin.'
    }

    $content = $content.Replace($anchor, 'include("${CMAKE_CURRENT_LIST_DIR}/AudioProfile.cmake")' + "`n" + $anchor)
    # Keep upstream's compilation targets and tool dependency collection intact.
    # The generated port installs the executable under OpenWave's distinct name.
    $toolAnchor = 'vcpkg_copy_tools(TOOL_NAMES ffmpeg AUTO_CLEAN)'

    if ([regex]::Matches($content, [regex]::Escape($toolAnchor)).Count -ne 1) {
        throw 'FFmpeg tool installation changed; review the pinned port before upgrading.'
    }

    $renameTool = 'file(RENAME "${CURRENT_PACKAGES_DIR}/tools/ffmpeg/ffmpeg${VCPKG_TARGET_EXECUTABLE_SUFFIX}" "${CURRENT_PACKAGES_DIR}/tools/ffmpeg/openwave-ffmpeg${VCPKG_TARGET_EXECUTABLE_SUFFIX}")'
    $content = $content.Replace($toolAnchor, $toolAnchor + "`n    " + $renameTool)
    [IO.File]::WriteAllText($file, $content, (New-Object Text.UTF8Encoding($false)))

    $arch = $Rid.Split('-')[1]
    $lines = @("set(VCPKG_TARGET_ARCHITECTURE $arch)", 'set(VCPKG_LIBRARY_LINKAGE static)', 'set(VCPKG_BUILD_TYPE release)')

    if ($Rid.StartsWith('win-')) {
        $lines += 'set(VCPKG_CRT_LINKAGE static)'
    }
    else {
        $lines += 'set(VCPKG_CRT_LINKAGE dynamic)'
    }

    if ($Rid.StartsWith('linux-')) {
        $lines += 'set(VCPKG_CMAKE_SYSTEM_NAME Linux)'
    }

    if ($Rid.StartsWith('osx-')) {
        $apple = if ($arch -eq 'x64') {
            'x86_64'
        } else {
            'arm64'
        }
        $lines += @('set(VCPKG_CMAKE_SYSTEM_NAME Darwin)', "set(VCPKG_OSX_ARCHITECTURES $apple)", 'set(VCPKG_OSX_DEPLOYMENT_TARGET 12.0)')
    }

    [IO.File]::WriteAllLines((Join-Path $triplets "$triplet.cmake"), [string[]]$lines, (New-Object Text.UTF8Encoding($false)))
}

function Initialize-FfmpegBackend {
    $tool = Join-Path $vcpkg $(if ($Rid.StartsWith('win-')) { 'vcpkg.exe' } else { 'vcpkg' })
    if (-not (Test-Path -LiteralPath $tool -PathType Leaf)) {
        if ($Rid.StartsWith('win-')) {
            Invoke-FfmpegTool (Join-Path $vcpkg 'bootstrap-vcpkg.bat') @('-disableMetrics')
        }
        else {
            Invoke-FfmpegTool 'bash' @((Join-Path $vcpkg 'bootstrap-vcpkg.sh'), '-disableMetrics')
        }
    }

    return $tool
}

function Get-FfmpegBuildIdentity {
    $files = @(
        (Join-Path $project 'cmake/pins.json'),
        (Join-Path $project 'cmake/AudioProfile.cmake'),
        $entryScript,
        (Join-Path $PSScriptRoot 'shared/ffmpeg-tools.ps1'),
        (Join-Path $PSScriptRoot 'test-ffmpeg.sh')
    )
    $files += @(Get-ChildItem -LiteralPath (Join-Path $project 'cmake/ports/mp3lame') -Recurse -File | Sort-Object FullName | ForEach-Object { $_.FullName })

    $hashes = foreach ($file in $files) {
        (Get-FileHash -LiteralPath $file -Algorithm SHA512).Hash
    }

    return ($hashes -join ':')
}

function Reset-ChangedFfmpegBuild {
    $stamp = Join-Path $build 'inputs.txt'

    if (-not (Test-Path -LiteralPath $build)) {
        return
    }

    if ((Test-Path -LiteralPath $stamp) -and (Get-Content -LiteralPath $stamp -Raw).Trim() -eq (Get-FfmpegBuildIdentity)) {
        return
    }

    Write-Host 'Build inputs changed or the previous build was incomplete. Clearing this RID build only.'
    Remove-Item -LiteralPath $build -Recurse -Force
}

function Assert-FfmpegBuildIdentity {
    $stamp = Join-Path $build 'inputs.txt'

    if (-not (Test-Path -LiteralPath $stamp) -or (Get-Content -LiteralPath $stamp -Raw).Trim() -ne (Get-FfmpegBuildIdentity)) {
        throw 'FFmpeg build inputs changed. Run Build before testing or staging.'
    }

    $expected = (Get-Content -LiteralPath (Join-Path $build 'binary.sha512') -Raw).Trim()
    Test-FfmpegHash $binary $expected
}

function Invoke-FfmpegBuild {
    Initialize-FfmpegSources
    Reset-ChangedFfmpegBuild
    Initialize-FfmpegOverlay
    $tool = Initialize-FfmpegBackend
    $hostArch = $hostRid.Split('-')[1]
    $hostOs = switch ($hostRid.Split('-')[0]) {
        'win' { 'windows' }
        'osx' { 'osx' }
        'linux' { 'linux' }
    }
    $hostTriplet = "$hostArch-$hostOs"
    # Explicit core suppresses all default features in classic mode.
    $features = 'ffmpeg[core,ffmpeg,avcodec,avformat,avfilter,swresample,swscale,mp3lame]'
    $arguments = @(
        'install',
        $features,
        '--classic',
        "--triplet=$triplet",
        "--host-triplet=$hostTriplet",
        "--overlay-ports=$overlay",
        "--overlay-triplets=$triplets",
        "--x-install-root=$installed",
        "--x-buildtrees-root=$(Join-Path $build 'buildtrees')",
        "--x-packages-root=$(Join-Path $build 'packages')",
        '--no-binarycaching',
        '--disable-metrics',
        "--vcpkg-root=$vcpkg"
    )

    Invoke-FfmpegTool $tool $arguments

    if (-not (Test-Path -LiteralPath $binary -PathType Leaf)) {
        throw 'vcpkg did not install the FFmpeg executable.'
    }

    Get-FfmpegBuildIdentity | Set-Content -LiteralPath (Join-Path $build 'inputs.txt') -Encoding ascii
    (Get-FileHash -LiteralPath $binary -Algorithm SHA512).Hash | Set-Content -LiteralPath (Join-Path $build 'binary.sha512') -Encoding ascii
}

function Assert-FfmpegVersions {
    $version = & $binary -version

    if ($LASTEXITCODE -ne 0 -or $version[0] -notmatch "^ffmpeg version $([regex]::Escape($pins.ffmpeg.version))([\s-]|$)") {
        throw 'Unexpected FFmpeg version.'
    }

    # Verify the installed target package, not the upstream registry port.
    $status = Get-Content -LiteralPath (Join-Path $installed 'vcpkg/status') -Raw
    $package = $status -split '(?:\r?\n){2,}' | Where-Object {
        $_ -match '(?m)^Package: mp3lame\r?$' -and $_ -match "(?m)^Architecture: $triplet\r?$"
    }

    if (-not ($package -match "(?m)^Version: $([regex]::Escape($pins.lame.version))\r?$")) {
        throw 'Unexpected installed LAME version.'
    }
}

function Invoke-FfmpegTests {
    if (-not (Test-Path -LiteralPath $binary -PathType Leaf)) {
        throw "FFmpeg for $Rid has not been built. Run Build first."
    }

    Assert-FfmpegBuildIdentity
    Assert-FfmpegVersions
    $bash = Get-FfmpegBash $downloads
    $test = Join-Path $PSScriptRoot 'test-ffmpeg.sh'

    if ($Rid.StartsWith('win-')) {
        $env:OPENWAVE_DUMPBIN = (Get-FfmpegDumpbin $env:VCPKG_VISUAL_STUDIO_PATH).Replace('\', '/')
        Invoke-FfmpegTool $bash @('--noprofile', '--norc', $test.Replace('\', '/'), $binary.Replace('\', '/'), $Rid)
    } else {
        Invoke-FfmpegTool $bash @($test, $binary, $Rid)
    }
}

function Copy-FfmpegSourceBundle([string] $SourceDir) {
    New-Item -ItemType Directory -Force -Path $SourceDir, (Join-Path $SourceDir '.github/scripts/shared'), (Join-Path $SourceDir 'src/OpenWave.NativeFFmpeg/cmake'), (Join-Path $SourceDir 'docs/technical') | Out-Null

    foreach ($source in @($pins.ffmpeg, $pins.lame)) {
        Copy-Item -LiteralPath (Join-Path $downloads $source.file) -Destination $SourceDir
    }

    Invoke-FfmpegTool 'git' @('-C', $vcpkg, 'archive', '--format=zip', "--output=$(Join-Path $SourceDir 'vcpkg-pinned.zip')", $pins.vcpkgRevision)

    foreach ($name in @('prepare-ffmpeg.ps1', 'test-ffmpeg.sh', 'prepare-ffmpeg-release.ps1', 'combine-ffmpeg-source.cs')) {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination (Join-Path $SourceDir '.github/scripts')
    }
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'shared/ffmpeg-tools.ps1') -Destination (Join-Path $SourceDir '.github/scripts/shared')

    foreach ($name in @('merge-macos-universal', 'merge-ffmpeg-macos-universal')) {
        $relative = ".github/actions/$name"
        $destination = Join-Path $SourceDir $relative
        New-Item -ItemType Directory -Force -Path $destination | Out-Null
        Copy-Item -LiteralPath (Join-Path $repo "$relative/$name.sh") -Destination $destination
    }

    foreach ($name in @('CMakeLists.txt', 'CMakePresets.json', 'README.md', 'FFmpeg.targets')) {
        Copy-Item -LiteralPath (Join-Path $project $name) -Destination (Join-Path $SourceDir 'src/OpenWave.NativeFFmpeg')
    }

    Copy-Item -LiteralPath (Join-Path $project 'cmake/AudioProfile.cmake'),(Join-Path $project 'cmake/pins.json') -Destination (Join-Path $SourceDir 'src/OpenWave.NativeFFmpeg/cmake')
    Copy-Item -LiteralPath (Join-Path $repo 'docs/technical/FFMPEG-BUILD.md') -Destination (Join-Path $SourceDir 'docs/technical')
    Copy-Item -LiteralPath (Join-Path $project 'cmake/ports') -Destination (Join-Path $SourceDir 'src/OpenWave.NativeFFmpeg/cmake') -Recurse
    Copy-Item -LiteralPath (Join-Path $overlay 'ffmpeg'),(Join-Path $overlay 'mp3lame'),$triplets -Destination $SourceDir -Recurse
    "$($pins.ffmpeg.sha512)  $($pins.ffmpeg.file)" | Set-Content -LiteralPath (Join-Path $SourceDir 'SHA512SUMS') -Encoding ascii
    "$($pins.lame.sha256)  $($pins.lame.file)" | Set-Content -LiteralPath (Join-Path $SourceDir 'SHA256SUMS') -Encoding ascii
}

function Write-FfmpegRuntime([string] $Pending) {
    $runtime = Join-Path $Pending 'Native/FFmpeg'
    $licenses = Join-Path $runtime 'licenses'
    New-Item -ItemType Directory -Force -Path $licenses | Out-Null
    Copy-Item -LiteralPath $binary -Destination $runtime
    Copy-Item -LiteralPath (Join-Path $installed "$triplet/share/ffmpeg/copyright") -Destination (Join-Path $licenses 'FFMPEG-LICENSE.txt')
    Copy-Item -LiteralPath (Join-Path $installed "$triplet/share/mp3lame/copyright") -Destination (Join-Path $licenses 'LAME-LICENSE.txt')
    $version = & $binary -version

    if ($LASTEXITCODE -ne 0 -or $version[0] -notmatch "^ffmpeg version $([regex]::Escape($pins.ffmpeg.version))([\s-]|$)") {
        throw 'Unexpected FFmpeg version.'
    }

    $version | Set-Content -LiteralPath (Join-Path $runtime 'BUILD-CONFIG.txt') -Encoding utf8
    @(
        "RID: $Rid",
        "vcpkg: $($pins.vcpkgRevision)",
        "LAME: $($pins.lame.version)",
        "Executable SHA-512: $((Get-FileHash -LiteralPath $binary -Algorithm SHA512).Hash)"
    ) | Add-Content -LiteralPath (Join-Path $runtime 'BUILD-CONFIG.txt') -Encoding utf8
    'The matching release asset is openwave-ffmpeg-source-<release-version>.tar.gz and includes all target build configurations. Download it from https://github.com/StevenJDH/OpenWave-P2P-Radio/releases' | Set-Content -LiteralPath (Join-Path $licenses 'SOURCE.txt') -Encoding ascii

    if (-not $Rid.StartsWith('win-')) {
        Invoke-FfmpegTool 'chmod' @('+x', (Join-Path $runtime $executable))
    }
}

function Copy-FfmpegBuildLogs([string] $Pending) {
    $diagnostics = Join-Path $Pending 'diagnostics'
    New-Item -ItemType Directory -Force -Path $diagnostics | Out-Null

    foreach ($port in @('ffmpeg', 'mp3lame')) {
        $directory = Join-Path $build "buildtrees/$port"

        if (-not (Test-Path -LiteralPath $directory)) {
            continue
        }

        $target = Join-Path $diagnostics $port
        New-Item -ItemType Directory -Force -Path $target | Out-Null
        Get-ChildItem -LiteralPath $directory -File -Filter '*.log' | Copy-Item -Destination $target
    }
}

# Replace an individual stage only after its complete new contents are ready.
function Move-FfmpegStage([string] $Pending, [string] $Target) {
    $backup = "$Pending.backup"

    if (Test-Path -LiteralPath $Target) {
        Move-Item -LiteralPath $Target -Destination $backup
    }

    try {
        Move-Item -LiteralPath $Pending -Destination $Target
    }
    catch {
        if (Test-Path -LiteralPath $backup) {
            Move-Item -LiteralPath $backup -Destination $Target
        }

        throw
    }

    if (Test-Path -LiteralPath $backup) {
        Remove-Item -LiteralPath $backup -Recurse -Force
    }
}

function New-FfmpegStagePath([string] $Target) {
    $parent = Split-Path -Parent $Target
    New-Item -ItemType Directory -Force -Path $parent | Out-Null
    return (Join-Path $parent ('.stage-' + $Rid + '-' + [Guid]::NewGuid().ToString('N')))
}

function Publish-FfmpegProjectRuntime([string] $Runtime, [string] $Target) {
    $pending = New-FfmpegStagePath $Target
    try {
        Copy-Item -LiteralPath $Runtime -Destination $pending -Recurse
        Test-FfmpegHash (Join-Path $pending $executable) ((Get-FileHash -LiteralPath $binary -Algorithm SHA512).Hash)

        if (-not $Rid.StartsWith('win-')) {
            Invoke-FfmpegTool 'chmod' @('+x', (Join-Path $pending $executable))
        }

        Move-FfmpegStage $pending $Target
        Write-Host "Verified project runtime staged: $Target"
    } finally {
        Remove-Item -LiteralPath $pending -Recurse -Force -ErrorAction SilentlyContinue
    }
}

function Publish-FfmpegRuntime {
    Assert-FfmpegPins
    Invoke-FfmpegTests
    $pending = New-FfmpegStagePath $destination
    try {
        Write-FfmpegRuntime $pending
        Copy-FfmpegSourceBundle (Join-Path $pending 'source')
        Copy-FfmpegBuildLogs $pending
        Move-FfmpegStage $pending $destination
        $runtime = [IO.Path]::GetFullPath((Join-Path $destination 'Native/FFmpeg'))
        Write-Host "Verified runtime staged: $runtime"

        foreach ($target in $projectDestinations) {
            Publish-FfmpegProjectRuntime $runtime $target
        }
    } finally {
        Remove-Item -LiteralPath $pending -Recurse -Force -ErrorAction SilentlyContinue
    }
}

function Clear-FfmpegBuild {
    foreach ($path in (@($build, $destination) + $projectDestinations)) {
        if (Test-Path -LiteralPath $path) {
            Remove-Item -LiteralPath $path -Recurse -Force
        }
    }
}

# Keep environment changes local to this invocation, even in an interactive PS session.
$names = @(
    'VCPKG_ROOT',
    'VCPKG_DOWNLOADS',
    'VCPKG_VISUAL_STUDIO_PATH',
    'VCPKG_OVERLAY_PORTS',
    'VCPKG_OVERLAY_TRIPLETS',
    'VCPKG_BINARY_SOURCES',
    'VCPKG_MAX_CONCURRENCY',
    'VCPKG_DISABLE_METRICS',
    'OPENWAVE_DUMPBIN'
)
$saved = @{}

foreach ($name in $names) {
    $saved[$name] = [Environment]::GetEnvironmentVariable($name, 'Process')
}

try {
    if ($Action -in @('Build', 'Rebuild', 'Test', 'Stage') -and $Rid.StartsWith('win-')) {
        $env:VCPKG_VISUAL_STUDIO_PATH = Get-FfmpegVisualStudio $Rid
    }

    $env:VCPKG_ROOT = $vcpkg
    $env:VCPKG_DOWNLOADS = $downloads
    $env:VCPKG_DISABLE_METRICS = '1'
    $env:VCPKG_OVERLAY_PORTS = $null
    $env:VCPKG_OVERLAY_TRIPLETS = $null
    $env:VCPKG_BINARY_SOURCES = 'clear'
    $jobs = if ($env:OPENWAVE_FFMPEG_JOBS) {
        $env:OPENWAVE_FFMPEG_JOBS
    } else {
        '4'
    }

    if ($jobs -notmatch '^[1-9][0-9]*$') {
        throw 'OPENWAVE_FFMPEG_JOBS must be a positive integer.'
    }

    $env:VCPKG_MAX_CONCURRENCY = $jobs
    Write-Host "FFmpeg $Action ($Rid), cache: $cache"
    switch ($Action) {
        'Prepare' {
            Initialize-FfmpegSources
        }
        'Build' {
            Invoke-FfmpegBuild
            Publish-FfmpegRuntime
        }
        'Rebuild' {
            Clear-FfmpegBuild
            Invoke-FfmpegBuild
            Publish-FfmpegRuntime
        }
        'Clean' {
            Clear-FfmpegBuild
        }
        'Test' {
            Invoke-FfmpegTests
        }
        'Stage' {
            Publish-FfmpegRuntime
        }
    }
} finally {
    foreach ($name in $names) {
        [Environment]::SetEnvironmentVariable($name, $saved[$name], 'Process')
    }
}
