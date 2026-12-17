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
param()

$ErrorActionPreference = 'Stop'
# Exercise the verifier's own exit-code diagnostics for expected native-tool failures.
$PSNativeCommandUseErrorActionPreference = $false

. (Join-Path $PSScriptRoot 'shared/ffmpeg-tools.ps1')

$verifier = Join-Path $PSScriptRoot 'prepare-ffmpeg-release.ps1'
$root = Join-Path ([IO.Path]::GetTempPath()) "openwave ffmpeg verification $([guid]::NewGuid().ToString('N'))"
$architecture = [System.Runtime.InteropServices.RuntimeInformation]::ProcessArchitecture.ToString().ToLowerInvariant()
$otherArchitecture = if ($architecture -eq 'x64') {
    'arm64'
} else {
    'x64'
}
$os = if ($IsWindows) {
    'win'
} elseif ($IsLinux) {
    'linux'
} elseif ($IsMacOS) {
    'osx'
} else {
    throw 'Unsupported FFmpeg verification test host.'
}
$rid = "$os-$architecture"
$otherRid = "$os-$otherArchitecture"
$executable = if ($IsWindows) {
    'openwave-ffmpeg.exe'
} else {
    'openwave-ffmpeg'
}
$source = if ($IsWindows) {
    Join-Path $PSHOME 'pwsh.exe'
} else {
    Join-Path $PSHOME 'pwsh'
}

function Write-TestRecord([string] $Directory, [string] $TargetRid) {
    $hash = (Get-FileHash -LiteralPath (Join-Path $Directory $executable) -Algorithm SHA512).Hash
    @("RID: $TargetRid", "Executable SHA-512: $hash") |
        Set-Content -LiteralPath (Join-Path $Directory 'BUILD-CONFIG.txt') -Encoding ascii
}

function New-TestRuntime([string] $Name, [string] $TargetRid = $rid, [string] $Binary = $source) {
    $directory = Join-Path $root $Name
    $licenses = Join-Path $directory 'licenses'

    New-Item -ItemType Directory -Path $licenses -Force | Out-Null
    Copy-Item -LiteralPath $Binary -Destination (Join-Path $directory $executable)

    foreach ($notice in @('FFMPEG-LICENSE.txt', 'LAME-LICENSE.txt', 'SOURCE.txt')) {
        Set-Content -LiteralPath (Join-Path $licenses $notice) -Value "Test notice: $notice" -Encoding ascii
    }

    Write-TestRecord $directory $TargetRid

    return $directory
}

function Assert-TestVerification([string] $Directory, [string] $TargetRid = $rid, [string] $ExpectedError = '', [string] $Reference = '', [switch] $ExpectNativeDiagnostic) {
    $arguments = @{ Rid = $TargetRid; RuntimeDirectory = $Directory }

    if ($Reference) {
        $arguments.ReferenceDirectory = $Reference
    }

    try {
        & $verifier @arguments 2>&1 | ForEach-Object {
            if ($_ -is [System.Management.Automation.ErrorRecord]) {
                throw "Unexpected FFmpeg verification error output: $_"
            }

            $_
        }
    } catch {
        if (-not $ExpectedError -or $_.Exception.Message -like 'Unexpected FFmpeg verification error output:*' -or
            $_.Exception.Message -notlike "*$ExpectedError*") {
            throw
        }

        if ($ExpectNativeDiagnostic -and $_.Exception.Message -notmatch '\(exit code -?[1-9][0-9]*\)\r?\n\s*\S') {
            throw "Expected a native exit code and diagnostic in the verification exception: $_"
        }

        Write-Host "Rejected as expected: $Directory ($ExpectedError)"
        return
    }

    if ($ExpectedError) {
        throw "Verification unexpectedly accepted $Directory (expected: $ExpectedError)."
    }
}

function Initialize-TestBinary {
    # Use a real native binary. On macOS, reduce a universal pwsh to its current slice.
    if (-not $IsMacOS) {
        return $source
    }

    $architectures = & lipo -archs $source

    if ($LASTEXITCODE -ne 0) {
        throw 'Unable to inspect the macOS test executable.'
    }

    $slice = if ($architecture -eq 'x64') {
        'x86_64'
    } else {
        'arm64'
    }

    if (($architectures -join ' ').Trim() -eq $slice) {
        return $source
    }

    $thin = Join-Path $root 'pwsh-thin'
    Invoke-FfmpegTool 'lipo' @($source, '-thin', $slice, '-output', $thin)

    return $thin
}

function Test-LinuxForeignArchitecture {
    # Header-only fixtures exercise readelf for both Linux RIDs without executing them.
    foreach ($target in @('linux-x64', 'linux-arm64')) {
        $machine = if ($target -eq 'linux-x64') {
            62
        } else {
            183
        }
        $binary = Join-Path $root "$target.elf"
        $header = New-Object byte[] 64
        $ident = [byte[]] @(0x7F, 0x45, 0x4C, 0x46, 2, 1, 1)
        [Array]::Copy($ident, $header, $ident.Length)
        $header[16] = 2       # ET_EXEC
        $header[18] = $machine
        $header[20] = 1       # EV_CURRENT
        $header[52] = 64      # ELF64 header size
        [IO.File]::WriteAllBytes($binary, $header)

        $directory = New-TestRuntime "$target header fixture" $target $binary
        Assert-TestVerification $directory $target
    }
}

try {
    New-Item -ItemType Directory -Path $root -Force | Out-Null
    $source = Initialize-TestBinary
    $reference = New-TestRuntime 'reference runtime'
    $valid = New-TestRuntime 'matching published runtime'

    if (-not $IsWindows) {
        Invoke-FfmpegTool 'chmod' @('-x', (Join-Path $valid $executable))
    }

    Assert-TestVerification $reference
    Assert-TestVerification $valid -Reference $reference

    if (-not $IsWindows) {
        Invoke-FfmpegTool 'test' @('-x', (Join-Path $valid $executable))
    }

    $missingExecutable = New-TestRuntime 'missing executable'
    Remove-Item -LiteralPath (Join-Path $missingExecutable $executable) -Force
    Assert-TestVerification $missingExecutable -ExpectedError 'Missing or empty FFmpeg release file'

    $missingNotice = New-TestRuntime 'missing notice'
    Remove-Item -LiteralPath (Join-Path $missingNotice 'licenses/SOURCE.txt')
    Assert-TestVerification $missingNotice -ExpectedError 'Missing or empty FFmpeg release file'

    $emptyNotice = New-TestRuntime 'empty notice'
    Clear-Content -LiteralPath (Join-Path $emptyNotice 'licenses/LAME-LICENSE.txt')
    Assert-TestVerification $emptyNotice -ExpectedError 'Missing or empty FFmpeg release file'

    $missingRecord = New-TestRuntime 'missing build record'
    Remove-Item -LiteralPath (Join-Path $missingRecord 'BUILD-CONFIG.txt')
    Assert-TestVerification $missingRecord -ExpectedError 'Missing or empty FFmpeg release file'

    $wrongRid = New-TestRuntime 'wrong recorded RID' $otherRid
    Assert-TestVerification $wrongRid -ExpectedError 'exactly one RID matching'

    $duplicateRid = New-TestRuntime 'duplicate RID'
    Add-Content -LiteralPath (Join-Path $duplicateRid 'BUILD-CONFIG.txt') -Value "rid: $rid"
    Assert-TestVerification $duplicateRid -ExpectedError 'exactly one RID matching'

    $missingDigest = New-TestRuntime 'missing digest'
    Set-Content -LiteralPath (Join-Path $missingDigest 'BUILD-CONFIG.txt') -Value "RID: $rid"
    Assert-TestVerification $missingDigest -ExpectedError 'FFmpeg executable digest'

    $badDigest = New-TestRuntime 'malformed digest'
    Set-Content -LiteralPath (Join-Path $badDigest 'BUILD-CONFIG.txt') -Value @("RID: $rid", 'Executable SHA-512: invalid')
    Assert-TestVerification $badDigest -ExpectedError 'FFmpeg executable digest'

    $duplicateDigest = New-TestRuntime 'duplicate digest'
    $record = Join-Path $duplicateDigest 'BUILD-CONFIG.txt'
    $digestLine = Get-Content -LiteralPath $record | Where-Object { $_ -clike 'Executable SHA-512:*' }
    Add-Content -LiteralPath $record -Value $digestLine
    Assert-TestVerification $duplicateDigest -ExpectedError 'FFmpeg executable digest'

    $tampered = New-TestRuntime 'tampered binary'
    Add-Content -LiteralPath (Join-Path $tampered $executable) -Value 'changed' -Encoding ascii
    Assert-TestVerification $tampered -ExpectedError 'SHA512 mismatch'

    $wrongArchitecture = New-TestRuntime 'wrong architecture' $otherRid
    Assert-TestVerification $wrongArchitecture $otherRid -ExpectedError 'architecture'

    $badHeader = New-TestRuntime 'invalid binary with matching digest'
    Set-Content -LiteralPath (Join-Path $badHeader $executable) -Value 'not an executable' -Encoding ascii
    Write-TestRecord $badHeader $rid
    $headerError = if ($IsWindows) {
        'Invalid FFmpeg PE header'
    } elseif ($IsLinux) {
        'Unable to read FFmpeg ELF header'
    } else {
        'Unable to read FFmpeg Mach-O architectures'
    }
    Assert-TestVerification $badHeader -ExpectedError $headerError -ExpectNativeDiagnostic:(-not $IsWindows)

    $differentNotice = New-TestRuntime 'different published notice'
    Add-Content -LiteralPath (Join-Path $differentNotice 'licenses/FFMPEG-LICENSE.txt') -Value 'changed'
    Assert-TestVerification $differentNotice -ExpectedError 'SHA512 mismatch' -Reference $reference

    if ($IsLinux) {
        Test-LinuxForeignArchitecture
    }

    Write-Host 'FFmpeg runtime verification tests passed.'
} finally {
    Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue
}
