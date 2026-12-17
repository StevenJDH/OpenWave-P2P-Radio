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

[CmdletBinding(DefaultParameterSetName = 'Release')]
param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('win-x64', 'win-arm64', 'linux-x64', 'linux-arm64', 'osx-x64', 'osx-arm64')]
    [string] $Rid,
    [Parameter(Mandatory = $true, ParameterSetName = 'Release')]
    [ValidatePattern('^[0-9]+\.[0-9]+\.[0-9]+\.[0-9]+$')]
    [string] $ReleaseVersion,
    [Parameter(Mandatory = $true, ParameterSetName = 'VerifyRuntime')]
    [string] $RuntimeDirectory,
    [Parameter(ParameterSetName = 'VerifyRuntime')]
    [string] $ReferenceDirectory
)

$ErrorActionPreference = 'Stop'

. (Join-Path $PSScriptRoot 'shared/ffmpeg-tools.ps1')

$Rid = $Rid.ToLowerInvariant()

function Get-FfmpegRuntimeFiles([string] $TargetRid) {
    $executable = if ($TargetRid.StartsWith('win-')) {
        'openwave-ffmpeg.exe'
    } else {
        'openwave-ffmpeg'
    }

    return @(
        $executable,
        'BUILD-CONFIG.txt',
        'licenses/FFMPEG-LICENSE.txt',
        'licenses/LAME-LICENSE.txt',
        'licenses/SOURCE.txt'
    )
}

function Assert-ReleaseFile([string] $Path) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf) -or (Get-Item -LiteralPath $Path).Length -eq 0) {
        throw "Missing or empty FFmpeg release file: $Path"
    }
}

function Assert-FfmpegBuildRecord([string] $Directory, [string] $TargetRid, [string] $Executable) {
    $record = Join-Path $Directory 'BUILD-CONFIG.txt'
    $content = @(Get-Content -LiteralPath $record)
    $ridLines = @($content -match '^RID:')
    $digestLines = @($content -match '^Executable SHA-512:')

    if ($ridLines.Count -ne 1 -or $ridLines[0] -cne "RID: $TargetRid") {
        throw "FFmpeg build record must contain exactly one RID matching ${TargetRid}: $record"
    }

    if ($digestLines.Count -ne 1 -or $digestLines[0] -cnotmatch '^Executable SHA-512: [0-9a-fA-F]{128}$') {
        throw "Missing, malformed, or duplicate FFmpeg executable digest: $record"
    }

    $digest = $digestLines[0].Substring('Executable SHA-512: '.Length)
    Test-FfmpegHash $Executable $digest
}

function Get-FfmpegPeMachine([string] $Path) {
    $reader = [IO.BinaryReader]::new([IO.File]::OpenRead($Path))
    $stream = $reader.BaseStream

    try {
        if ($stream.Length -lt 64 -or $reader.ReadUInt16() -ne 0x5A4D) {
            throw "Invalid FFmpeg PE header: $Path"
        }

        # The DOS header points to the PE signature and COFF file header.
        $stream.Position = 0x3C
        $offset = $reader.ReadUInt32()

        if ($offset -lt 64 -or $offset -gt ($stream.Length - 26)) {
            throw "Invalid FFmpeg PE header offset: $Path"
        }

        $stream.Position = $offset

        if ($reader.ReadUInt32() -ne 0x00004550) {
            throw "Invalid FFmpeg PE signature: $Path"
        }

        $machine = $reader.ReadUInt16()
        $stream.Position = [long] $offset + 20
        $optionalSize = $reader.ReadUInt16()
        $characteristics = $reader.ReadUInt16()

        # Require a 64-bit executable image rather than a DLL or COFF object.
        if ($optionalSize -lt 112 -or $stream.Position + $optionalSize -gt $stream.Length -or $reader.ReadUInt16() -ne 0x20B) {
            throw "Invalid FFmpeg PE32+ optional header: $Path"
        }

        if (($characteristics -band 0x0002) -eq 0 -or ($characteristics -band 0x2000) -ne 0) {
            throw "FFmpeg PE file is not an executable image: $Path"
        }

        return $machine
    } finally {
        $reader.Dispose()
    }
}

function Assert-FfmpegPeArchitecture([string] $Path, [string] $TargetRid) {
    $expected = if ($TargetRid -eq 'win-x64') {
        0x8664
    } else {
        0xAA64
    }
    $machine = Get-FfmpegPeMachine $Path

    if ($machine -ne $expected) {
        throw ('Unexpected FFmpeg PE architecture: 0x{0:X4} ({1})' -f $machine, $TargetRid)
    }
}

function Get-FfmpegHeaderOutput([string] $File, [string[]] $Arguments, [string] $FailureMessage) {
    # Handle native exit codes here so the diagnostic is retained in the exception.
    $PSNativeCommandUseErrorActionPreference = $false
    $output = @(& $File @Arguments 2>&1)
    $exitCode = $LASTEXITCODE

    if ($exitCode -ne 0) {
        $message = "$FailureMessage (exit code $exitCode)"
        $details = ($output -join "`n").Trim()

        if ($details) {
            $message = "$message`n$details"
        }

        throw $message
    }

    foreach ($line in $output) {
        if ($line -is [System.Management.Automation.ErrorRecord]) {
            Write-Warning ($line.ToString())
        } else {
            $line
        }
    }
}

function Assert-FfmpegElfArchitecture([string] $Path, [string] $TargetRid) {
    $expected = if ($TargetRid -eq 'linux-x64') {
        'Advanced Micro Devices X86-64'
    } else {
        'AArch64'
    }
    $header = @(Get-FfmpegHeaderOutput 'env' @('LC_ALL=C', 'readelf', '-h', '--', $Path) "Unable to read FFmpeg ELF header: $Path")

    $machine = @(($header -cmatch '^\s*Machine:\s*') -creplace '^\s*Machine:\s*', '')
    $class = @(($header -cmatch '^\s*Class:\s*') -creplace '^\s*Class:\s*', '')
    $data = @(($header -cmatch '^\s*Data:\s*') -creplace '^\s*Data:\s*', '')

    if ($machine.Count -ne 1 -or $machine[0].Trim() -cne $expected) {
        throw "Unexpected FFmpeg ELF architecture: $($machine -join ', ') ($TargetRid)"
    }

    if ($class.Count -ne 1 -or $class[0].Trim() -cne 'ELF64' -or $data.Count -ne 1 -or $data[0] -cnotmatch 'little endian') {
        throw "Expected a little-endian 64-bit FFmpeg ELF binary: $Path"
    }
}

function Assert-FfmpegMachArchitecture([string] $Path, [string] $TargetRid) {
    $expected = if ($TargetRid -eq 'osx-x64') {
        'x86_64'
    } else {
        'arm64'
    }
    $architectures = @(Get-FfmpegHeaderOutput 'lipo' @('-archs', $Path) "Unable to read FFmpeg Mach-O architectures: $Path")

    if (($architectures -join ' ').Trim() -cne $expected) {
        throw "Unexpected FFmpeg Mach-O architecture: $architectures ($TargetRid)"
    }
}

function Assert-FfmpegArchitecture([string] $Path, [string] $TargetRid) {
    switch -Wildcard ($TargetRid) {
        'win-*' { Assert-FfmpegPeArchitecture $Path $TargetRid }
        'linux-*' { Assert-FfmpegElfArchitecture $Path $TargetRid }
        'osx-*' { Assert-FfmpegMachArchitecture $Path $TargetRid }
        default { throw "Unsupported FFmpeg RID: $TargetRid" }
    }
}

function Assert-FfmpegReferenceFiles([string] $Directory, [string] $Reference, [string[]] $Names) {
    foreach ($name in $Names) {
        $original = Join-Path $Reference $name
        $published = Join-Path $Directory $name

        Assert-ReleaseFile $original
        Test-FfmpegHash $published ((Get-FileHash -LiteralPath $original -Algorithm SHA512).Hash)
    }
}

function Assert-FfmpegRuntime([string] $Directory, [string] $TargetRid, [string] $Reference = '') {
    $required = @(Get-FfmpegRuntimeFiles $TargetRid)

    foreach ($name in $required) {
        Assert-ReleaseFile (Join-Path $Directory $name)
    }

    $directory = (Resolve-Path -LiteralPath $Directory).ProviderPath
    $executable = Join-Path $directory $required[0]

    Assert-FfmpegBuildRecord $directory $TargetRid $executable
    Assert-FfmpegArchitecture $executable $TargetRid

    if ($Reference) {
        Assert-FfmpegReferenceFiles $directory $Reference $required
    }

    if (-not $TargetRid.StartsWith('win-')) {
        Invoke-FfmpegTool 'chmod' @('+x', $executable)
        Invoke-FfmpegTool 'test' @('-x', $executable)
    }

    Write-Host "Verified FFmpeg runtime ($TargetRid): $directory"
}

function New-FfmpegReleaseSourceArchive {
    $source = Join-Path $stage 'source'
    $pins = Get-Content -LiteralPath (Join-Path $repo 'src/OpenWave.NativeFFmpeg/cmake/pins.json') -Raw | ConvertFrom-Json
    Test-FfmpegHash (Join-Path $source $pins.ffmpeg.file) $pins.ffmpeg.sha512
    Test-FfmpegHash (Join-Path $source $pins.lame.file) $pins.lame.sha256 SHA256

    $requiredSourceFiles = @(
        'SHA512SUMS',
        'SHA256SUMS',
        'vcpkg-pinned.zip',
        'ffmpeg/portfile.cmake',
        'mp3lame/portfile.cmake',
        "triplets/openwave-$Rid.cmake",
        '.github/scripts/prepare-ffmpeg.ps1',
        'src/OpenWave.NativeFFmpeg/cmake/pins.json'
    )

    foreach ($name in $requiredSourceFiles) {
        Assert-ReleaseFile (Join-Path $source $name)
    }

    $assets = Join-Path $repo 'artifacts/ffmpeg-source-inputs'
    New-Item -ItemType Directory -Force -Path $assets | Out-Null
    $archive = Join-Path $assets "ffmpeg-source-input-$ReleaseVersion-$Rid.tar.gz"
    # Use the same .NET TAR implementation on all RIDs, including macOS.
    # The pack-input operation includes hidden source files and runtime notices only.
    $pending = "$archive.partial"

    try {
        $tool = Join-Path $PSScriptRoot 'combine-ffmpeg-source.cs'
        Invoke-FfmpegTool 'dotnet' @('run', '--file', $tool, '--', 'pack-input', $stage, $pending)
        Assert-ReleaseFile $pending
        Move-Item -LiteralPath $pending -Destination $archive -Force
        Write-Host "FFmpeg corresponding-source input archived: $archive"
    } finally {
        Remove-Item -LiteralPath $pending -Force -ErrorAction SilentlyContinue
    }
}

# The verification-only mode needs neither the native stage nor a release version.
if ($PSCmdlet.ParameterSetName -eq 'VerifyRuntime') {
    Assert-FfmpegRuntime $RuntimeDirectory $Rid $ReferenceDirectory
    return
}

$repo = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$stage = Join-Path $repo "artifacts/ffmpeg/$Rid"
$runtime = Join-Path $stage 'Native/FFmpeg'

# Validate the actual managed publish output, not merely the native staging directory.
Assert-FfmpegRuntime $runtime $Rid

foreach ($app in @('Desktop', 'Caster')) {
    Assert-FfmpegRuntime (Join-Path $repo "publish/$app/$Rid/FFmpeg") $Rid $runtime
}

foreach ($app in @('Relay', 'Discovery')) {
    if (Test-Path -LiteralPath (Join-Path $repo "publish/$app/$Rid/FFmpeg")) {
        throw "Unexpected FFmpeg bundle in $app publish output."
    }
}

New-FfmpegReleaseSourceArchive
