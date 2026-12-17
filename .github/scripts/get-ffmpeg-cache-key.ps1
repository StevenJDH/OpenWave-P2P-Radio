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
    [Parameter(Mandatory)]
    [ValidateSet('win-x64', 'win-arm64', 'linux-x64', 'linux-arm64', 'osx-x64', 'osx-arm64')]
    [string] $Rid
)

$ErrorActionPreference = 'Stop'

. (Join-Path $PSScriptRoot 'shared/ffmpeg-tools.ps1')

$repo = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$hostRid = Get-FfmpegHostRid

if (-not $env:RUNNER_TEMP -or -not $env:GITHUB_OUTPUT) {
    throw 'This helper requires a GitHub Actions runner.'
}

# Use a stable native cache path independent of the checkout and release version.
$env:OPENWAVE_FFMPEG_CACHE = Join-Path $env:RUNNER_TEMP 'openwave-ffmpeg'
$root = Get-FfmpegCacheRoot $repo

function Get-CacheDigest([string[]] $Parts) {
    $bytes = [Text.Encoding]::UTF8.GetBytes(($Parts -join "`n"))
    return [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes)).ToLowerInvariant()
}

function Get-CacheFileParts([string[]] $Files) {
    foreach ($file in ($Files | Sort-Object -Unique)) {
        $relative = [IO.Path]::GetRelativePath($repo, $file).Replace('\', '/')
        "$relative=$((Get-FileHash -LiteralPath $file -Algorithm SHA512).Hash)"
    }
}

function Get-CacheToolOutput([string] $File, [string[]] $Arguments) {
    $output = & $File @Arguments 2>&1

    if ($LASTEXITCODE -ne 0) {
        throw "Unable to fingerprint native tool: $File $($Arguments -join ' ')"
    }

    return ($output | Out-String).Trim()
}

function Get-WindowsSdkIdentity {
    $kits = (Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Microsoft\Windows Kits\Installed Roots' -ErrorAction SilentlyContinue).KitsRoot10

    if (-not $kits) {
        $kits = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits/10'
    }

    $versions = @(Get-ChildItem -LiteralPath (Join-Path $kits 'Include') -Directory | Sort-Object Name | ForEach-Object { $_.Name })

    if (-not $versions.Count) {
        throw 'Unable to identify installed Windows SDK versions.'
    }

    return "Windows SDK: $kits; $($versions -join ',')"
}

function Get-WindowsCompilerIdentity {
    $vs = Get-FfmpegVisualStudio $Rid
    "Visual Studio: $vs"
    $tools = Join-Path $vs 'VC/Tools/MSVC'
    $compilers = @(Get-ChildItem -LiteralPath $tools -Recurse -File -Filter 'cl.exe' | Sort-Object FullName)

    if (-not $compilers.Count) {
        throw 'Unable to identify installed MSVC compilers.'
    }

    foreach ($compiler in $compilers) {
        "$($compiler.FullName): $($compiler.VersionInfo.FileVersion)"
    }

    $defaultVersion = Join-Path $vs 'VC/Auxiliary/Build/Microsoft.VCToolsVersion.default.txt'

    if (Test-Path -LiteralPath $defaultVersion) {
        Get-Content -LiteralPath $defaultVersion
    }

    Get-WindowsSdkIdentity
}

function Get-LinuxCompilerIdentity {
    Get-Content -LiteralPath '/etc/os-release' | Where-Object { $_ -match '^(ID|VERSION_ID)=' }
    Get-CacheToolOutput 'cc' @('--version')
    Get-CacheToolOutput 'gcc' @('--version')
    Get-CacheToolOutput 'clang' @('--version')
    Get-CacheToolOutput 'ld' @('--version')
    Get-CacheToolOutput 'getconf' @('GNU_LIBC_VERSION')
    Get-CacheToolOutput 'dpkg-query' @('-W', '-f=${Package}=${Version}\n', 'libc6-dev', 'linux-libc-dev')

    if ($Rid -eq 'linux-x64') {
        Get-CacheToolOutput 'nasm' @('-v')
    }
}

function Get-MacCompilerIdentity {
    Get-CacheToolOutput 'sw_vers' @('-productVersion')
    Get-CacheToolOutput 'xcode-select' @('-p')
    Get-CacheToolOutput 'xcodebuild' @('-version')
    Get-CacheToolOutput 'xcrun' @('--sdk', 'macosx', '--show-sdk-version')
    Get-CacheToolOutput 'xcrun' @('--sdk', 'macosx', 'clang', '--version')
    Get-CacheToolOutput 'nasm' @('-v')
}

$project = Join-Path $repo 'src/OpenWave.NativeFFmpeg/cmake'
$pinsFile = Join-Path $project 'pins.json'
$pins = Get-Content -LiteralPath $pinsFile -Raw | ConvertFrom-Json
$sourceFiles = @(
    $pinsFile,
    (Join-Path $PSScriptRoot 'prepare-ffmpeg.ps1'),
    (Join-Path $PSScriptRoot 'shared/ffmpeg-tools.ps1')
)
$sourceParts = @($hostRid, $root, $env:ImageOS) + @(Get-CacheFileParts $sourceFiles)
$sourceKey = "openwave-ffmpeg-sources-v1-$hostRid-$(Get-CacheDigest $sourceParts)"

# Match the inputs checked by prepare-ffmpeg.ps1. Include the CI identity helper
# itself so changes to the fingerprinting policy invalidate the compiled cache.
$buildFiles = $sourceFiles + @(
    (Join-Path $project 'AudioProfile.cmake'),
    (Join-Path $PSScriptRoot 'test-ffmpeg.sh'),
    $PSCommandPath
)
$buildFiles += @(Get-ChildItem -LiteralPath (Join-Path $project 'ports/mp3lame') -Recurse -File | ForEach-Object { $_.FullName })
$toolchain = if ($IsWindows) {
    @([System.Runtime.InteropServices.RuntimeInformation]::OSDescription) + @(Get-WindowsCompilerIdentity)
}
elseif ($IsLinux) {
    @(Get-LinuxCompilerIdentity)
}
elseif ($IsMacOS) {
    @(Get-MacCompilerIdentity)
}
else {
    throw 'Unsupported FFmpeg cache host.'
}

$buildParts = @($sourceKey, $Rid) + @(Get-CacheFileParts $buildFiles) + $toolchain
$buildKey = "openwave-ffmpeg-build-v1-$Rid-$(Get-CacheDigest $buildParts)"

# The sequential macOS targets share one source/tool directory. This marker is
# local to the job and is written only after successful validation and staging.
$marker = Join-Path $root 'sources-ready.txt'
$localSources = (Test-Path -LiteralPath $marker) -and ((Get-Content -LiteralPath $marker -Raw).Trim() -eq $sourceKey)
$root = $root.Replace('\', '/')
@(
    "root=$root",
    "vcpkg=$root/vcpkg-$($pins.vcpkgRevision)",
    "source-key=$sourceKey",
    "build-key=$buildKey",
    "local-sources=$($localSources.ToString().ToLowerInvariant())"
) |
    Add-Content -LiteralPath $env:GITHUB_OUTPUT -Encoding utf8
Write-Host "FFmpeg source cache: $sourceKey"
Write-Host "FFmpeg compiled cache: $buildKey"
