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

function Invoke-FfmpegTool([string] $File, [string[]] $Arguments) {
    & $File @Arguments | Out-Host

    if ($LASTEXITCODE -ne 0) {
        throw "Native command failed ($LASTEXITCODE): $File $($Arguments -join ' ')"
    }
}

function Get-FfmpegHostRid {
    $arch = if ($PSVersionTable.PSVersion.Major -ge 7) {
        [System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString()
    } elseif ($env:PROCESSOR_ARCHITEW6432) {
        $env:PROCESSOR_ARCHITEW6432
    } else {
        $env:PROCESSOR_ARCHITECTURE
    }

    $os = if ($env:OS -eq 'Windows_NT') {
        'win'
    } elseif ($IsLinux) {
        'linux'
    } elseif ($IsMacOS) {
        'osx'
    } else {
        throw 'Unsupported host OS.'
    }

    switch ($arch) {
        { $_ -in @('AMD64', 'X64') } { "$os-x64" }
        'ARM64' { "$os-arm64" }
        default { throw "Unsupported host architecture: $arch" }
    }
}

function Get-FfmpegCacheRoot([string] $Repository) {
    $root = $env:OPENWAVE_FFMPEG_CACHE
    if (-not $root) {
        $base = if ($env:OS -eq 'Windows_NT') {
            $env:LOCALAPPDATA
        } else {
            Join-Path $HOME '.cache'
        }
        $sha = [System.Security.Cryptography.SHA256]::Create()

        try {
            $key = ([BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($Repository)))).Replace('-', '').Substring(0, 12)
        }
        finally {
            $sha.Dispose()
        }

        $root = Join-Path $base "OpenWave/ffmpeg/$key"
    }

    if (-not [IO.Path]::IsPathRooted($root)) {
        throw 'OPENWAVE_FFMPEG_CACHE must be absolute.'
    }

    $root = [IO.Path]::GetFullPath($root)

    if ($root -match '\s') {
        throw 'FFmpeg upstream does not support spaces in build paths. Set OPENWAVE_FFMPEG_CACHE to a writable absolute directory without spaces.'
    }

    return $root
}

function Get-FfmpegVsWhere {
    foreach ($directory in @(${env:ProgramFiles(x86)}, $env:ProgramFiles, $env:ProgramW6432)) {
        if (-not $directory) {
            continue
        }

        $candidate = Join-Path $directory 'Microsoft Visual Studio/Installer/vswhere.exe'

        if (Test-Path -LiteralPath $candidate -PathType Leaf) {
            return $candidate
        }
    }

    $command = Get-Command vswhere.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1

    if ($command) {
        return $command.Source
    }

    throw 'Visual Studio Installer (vswhere.exe) was not found. Install the Desktop development with C++ workload.'
}

function Get-FfmpegVisualStudio([string] $TargetRid) {
    if ($env:VCPKG_VISUAL_STUDIO_PATH) {
        $path = $env:VCPKG_VISUAL_STUDIO_PATH

        if (-not (Test-Path -LiteralPath (Join-Path $path 'VC/Auxiliary/Build/vcvarsall.bat'))) {
            throw 'VCPKG_VISUAL_STUDIO_PATH does not contain MSVC.'
        }

        return $path
    }

    $component = if ($TargetRid -eq 'win-arm64') {
        'Microsoft.VisualStudio.Component.VC.Tools.ARM64'
    } else {
        'Microsoft.VisualStudio.Component.VC.Tools.x86.x64'
    }
    $vswhere = Get-FfmpegVsWhere
    $paths = @(& $vswhere -products '*' -prerelease -latest -requires $component -property installationPath)

    if ($LASTEXITCODE -ne 0 -or $paths.Count -eq 0) {
        throw "No Visual Studio instance with $component found. Install the matching MSVC tools and Windows SDK."
    }

    return $paths[0].Trim()
}

function Get-FfmpegDumpbin([string] $VisualStudio) {
    $tools = Join-Path $VisualStudio 'VC/Tools/MSVC'

    foreach ($version in (Get-ChildItem -LiteralPath $tools -Directory | Sort-Object { [version]$_.Name } -Descending)) {
        foreach ($target in @('Hostarm64/arm64', 'Hostx64/x64', 'Hostx64/arm64', 'Hostarm64/x64', 'Hostx86/x86')) {
            # ARM64-host binaries cannot execute on an x64 system.
            if ($hostRid -eq 'win-x64' -and $target.StartsWith('Hostarm64')) {
                continue
            }

            $candidate = Join-Path $version.FullName "bin/$target/dumpbin.exe"

            if (Test-Path -LiteralPath $candidate -PathType Leaf) {
                return $candidate
            }
        }
    }

    throw 'MSVC dumpbin.exe not found in the selected Visual Studio instance.'
}

function Get-FfmpegBash([string] $Downloads) {
    if ($env:OS -ne 'Windows_NT') {
        return (Get-Command bash -CommandType Application -ErrorAction Stop | Select-Object -First 1).Source
    }

    $msys = Join-Path $Downloads 'tools/msys2'

    if (Test-Path -LiteralPath $msys) {
        foreach ($directory in (Get-ChildItem -LiteralPath $msys -Directory | Sort-Object Name)) {
            $bin = Join-Path $directory.FullName 'usr/bin'
            if ((Test-Path -LiteralPath (Join-Path $bin 'bash.exe')) -and (Test-Path -LiteralPath (Join-Path $bin 'file.exe')) -and (Test-Path -LiteralPath (Join-Path $bin 'cmp.exe')) -and (Test-Path -LiteralPath (Join-Path $bin 'awk.exe'))) {
                return (Join-Path $bin 'bash.exe')
            }
        }
    }

    throw 'Cached vcpkg MSYS build utilities not found. Run Build first.'
}

function Test-FfmpegHash([string] $Path, [string] $Expected, [ValidateSet("SHA512", "SHA256")][string] $Algorithm = "SHA512") {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) {
        throw "Required source archive missing: $Path"
    }

    $actual = (Get-FileHash -LiteralPath $Path -Algorithm $Algorithm).Hash

    if ($actual -ne $Expected) {
        $bytes = (Get-Item -LiteralPath $Path).Length
        throw "$Algorithm mismatch: $Path ($bytes bytes). Expected $Expected; received $actual."
    }
}

function Receive-FfmpegSource([string] $Url, [string] $Temporary, [string] $Expected, [string] $Algorithm) {
    try {
        Write-Host "Downloading $Url"
        # Prefer the native curl executable, not Windows PowerShell's curl alias.
        $curlName = if ($env:OS -eq 'Windows_NT') {
            'curl.exe'
        } else {
            'curl'
        }
        $curl = Get-Command $curlName -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($curl) {
            # Ignore local curl configuration and allow only HTTPS, including redirects.
            Invoke-FfmpegTool $curl.Source @('--disable', '--fail', '--location', '--silent', '--show-error',
                '--proto', '=https', '--proto-redir', '=https', '--connect-timeout', '20', '--max-time', '300',
                '--output', $Temporary, '--', $Url)
        } else {
            Invoke-WebRequest -UseBasicParsing -Uri $Url -OutFile $Temporary -TimeoutSec 300 -ErrorAction Stop
        }
        Test-FfmpegHash $Temporary $Expected $Algorithm
        return $true
    } catch {
        Write-Warning "Source download rejected from ${Url}: $($_.Exception.Message)"
        Remove-Item -LiteralPath $Temporary -Force -ErrorAction SilentlyContinue
        return $false
    }
}

function Get-FfmpegSource($Source, [string] $Downloads) {
    $algorithm = if ($Source.sha512) {
        "SHA512"
    } else {
        "SHA256"
    }
    $expected = if ($Source.sha512) {
        $Source.sha512
    } else {
        $Source.sha256
    }
    if (-not $expected) {
        throw "Missing source digest: $($Source.file)"
    }

    $destination = Join-Path $Downloads $Source.file

    if (Test-Path -LiteralPath $destination) {
        # Never silently replace a manually supplied or corrupt cached archive.
        Test-FfmpegHash $destination $expected $algorithm
        return
    }

    $temporary = "$destination.partial"
    $urls = @($Source.url) + @($Source.mirrors | Where-Object { $_ })
    try {
        foreach ($url in $urls) {
            # Every attempt must start with an empty destination, including after a prior failure.
            if (Test-Path -LiteralPath $temporary) {
                Remove-Item -LiteralPath $temporary -Force
            }

            if (Receive-FfmpegSource $url $temporary $expected $algorithm) {
                Move-Item -LiteralPath $temporary -Destination $destination
                return
            }
        }
        throw "All source downloads failed verification or could not be downloaded: $($Source.file). Download the official archive manually, verify $algorithm $expected, and place it at $destination."
    } finally {
        Remove-Item -LiteralPath $temporary -Force -ErrorAction SilentlyContinue
    }
}
