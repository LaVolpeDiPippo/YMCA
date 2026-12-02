#requires -Version 5.1
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

# Windows PowerShell 5.1 can default to older TLS versions on some systems.
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

function Invoke-CheckedNative {
    param(
        [Parameter(Mandatory = $true)][string]$FilePath,
        [Parameter(Mandatory = $true)][string[]]$Arguments
    )

    & $FilePath @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "$([IO.Path]::GetFileName($FilePath)) exited with code $LASTEXITCODE."
    }
}

function Start-ElevatedInstaller {
    param(
        [Parameter(Mandatory = $true)][string]$FilePath,
        [Parameter(Mandatory = $true)][string[]]$Arguments
    )

    $quotedArguments = foreach ($argument in $Arguments) {
        if ($argument -match '\s') { '"' + $argument + '"' } else { $argument }
    }
    $argumentLine = $quotedArguments -join ' '
    Write-Host "[SETUP] Requesting administrator permission for $([IO.Path]::GetFileName($FilePath))..."
    $process = Start-Process -FilePath $FilePath -ArgumentList $argumentLine -Verb RunAs -Wait -PassThru
    if ($process.ExitCode -notin @(0, 3010)) {
        throw "$([IO.Path]::GetFileName($FilePath)) failed with exit code $($process.ExitCode)."
    }
}

function Test-WindowsSdkInstalled {
    $roots = New-Object 'System.Collections.Generic.List[string]'

    if ($env:WindowsSdkDir) {
        $roots.Add($env:WindowsSdkDir)
    }

    $programFilesX86 = [Environment]::GetFolderPath('ProgramFilesX86')
    if ($programFilesX86) {
        $roots.Add((Join-Path $programFilesX86 'Windows Kits\10'))
    }

    try {
        $installedRoots = Get-ItemProperty -Path 'HKLM:\SOFTWARE\Microsoft\Windows Kits\Installed Roots' -ErrorAction Stop
        if ($installedRoots.KitsRoot10) {
            $roots.Add([string]$installedRoots.KitsRoot10)
        }
    } catch {
        # The standard installation path above is still checked.
    }

    foreach ($root in ($roots | Select-Object -Unique)) {
        $libraryRoot = Join-Path $root 'Lib'
        if (-not (Test-Path $libraryRoot)) { continue }

        $sdkLibraries = Get-ChildItem -Path $libraryRoot -Directory -ErrorAction SilentlyContinue
        foreach ($sdkVersion in $sdkLibraries) {
            $umLibraries = Join-Path $sdkVersion.FullName 'um\x64\kernel32.lib'
            $ucrtLibraries = Join-Path $sdkVersion.FullName 'ucrt\x64\ucrt.lib'
            if ((Test-Path $umLibraries) -and (Test-Path $ucrtLibraries)) {
                return $true
            }
        }
    }

    return $false
}

function Get-VisualStudioInstallPath {
    param([string]$VsWherePath, [string]$VcComponent)

    if (-not (Test-Path $VsWherePath)) { return $null }

    $withVc = @(& $VsWherePath -latest -products '*' -requires $VcComponent -property installationPath 2>$null)
    if ($LASTEXITCODE -eq 0 -and $withVc.Count -gt 0 -and $withVc[0]) {
        return ([string]$withVc[0]).Trim()
    }

    $anyInstance = @(& $VsWherePath -latest -products '*' -property installationPath 2>$null)
    if ($LASTEXITCODE -eq 0 -and $anyInstance.Count -gt 0 -and $anyInstance[0]) {
        return ([string]$anyInstance[0]).Trim()
    }

    return $null
}

function Test-MsvcLinker {
    param([string]$InstallationPath)

    if ($env:VCToolsInstallDir) {
        $toolBin = Join-Path $env:VCToolsInstallDir 'bin\Hostx64\x64'
        if ((Test-Path (Join-Path $toolBin 'cl.exe')) -and
            (Test-Path (Join-Path $toolBin 'link.exe')) -and
            (Test-Path (Join-Path $toolBin 'lib.exe'))) {
            return $true
        }
    }

    if ($InstallationPath) {
        $msvcRoot = Join-Path $InstallationPath 'VC\Tools\MSVC'
        if (Test-Path $msvcRoot) {
            $versions = Get-ChildItem -Path $msvcRoot -Directory -ErrorAction SilentlyContinue
            foreach ($version in $versions) {
                $toolBin = Join-Path $version.FullName 'bin\Hostx64\x64'
                if ((Test-Path (Join-Path $toolBin 'cl.exe')) -and
                    (Test-Path (Join-Path $toolBin 'link.exe')) -and
                    (Test-Path (Join-Path $toolBin 'lib.exe'))) {
                    return $true
                }
            }
        }
    }

    return $false
}

try {
    Write-Host ''
    Write-Host '=== RAZDA4A XEN: automatic prerequisite check ===' -ForegroundColor Cyan
    Write-Host 'Only missing components required to build and launch this repository will be installed.'
    Write-Host ''

    $wingetLinks = Join-Path $env:LOCALAPPDATA 'Microsoft\WinGet\Links'
    if (Test-Path $wingetLinks) {
        $env:PATH = "$wingetLinks;$env:PATH"
    }

    # cURL is included with supported Windows 10/11 builds. Install it only on
    # systems where curl.exe is genuinely absent.
    if (-not (Get-Command curl.exe -ErrorAction SilentlyContinue)) {
        $winget = Get-Command winget.exe -ErrorAction SilentlyContinue
        if (-not $winget) {
            throw 'curl.exe is missing and WinGet is unavailable. Windows 10/11 normally includes curl.exe; restore it or install WinGet, then rerun this script.'
        }

        Write-Host '[SETUP] curl.exe is missing. Installing only the cURL command-line package...'
        Invoke-CheckedNative -FilePath $winget.Source -Arguments @(
            'install', '--id', 'cURL.cURL', '--exact', '--source', 'winget',
            '--silent', '--accept-package-agreements', '--accept-source-agreements'
        )

        $wingetLinks = Join-Path $env:LOCALAPPDATA 'Microsoft\WinGet\Links'
        if (Test-Path $wingetLinks) {
            $env:PATH = "$wingetLinks;$env:PATH"
        }

        if (-not (Get-Command curl.exe -ErrorAction SilentlyContinue)) {
            $packageRoot = Join-Path $env:LOCALAPPDATA 'Microsoft\WinGet\Packages'
            $curlPackage = Get-ChildItem -Path (Join-Path $packageRoot 'cURL.cURL*') -Filter 'curl.exe' -File -Recurse -ErrorAction SilentlyContinue | Select-Object -First 1
            if ($curlPackage) {
                $env:PATH = "$($curlPackage.DirectoryName);$env:PATH"
            }
        }

        if (-not (Get-Command curl.exe -ErrorAction SilentlyContinue)) {
            throw 'cURL installation completed, but curl.exe is still not available in PATH.'
        }
    } else {
        Write-Host '[OK] cURL is already available.'
    }

    # Rustup is a per-user install. Install only rustup and the repository-pinned
    # toolchain; do not install an additional default stable toolchain.
    $cargoHome = if ($env:CARGO_HOME) { $env:CARGO_HOME } else { Join-Path $HOME '.cargo' }
    $cargoBin = Join-Path $cargoHome 'bin'
    $rustupExe = Join-Path $cargoBin 'rustup.exe'

    if (-not (Test-Path $rustupExe)) {
        $rustupCommand = Get-Command rustup.exe -ErrorAction SilentlyContinue
        if ($rustupCommand) {
            $rustupExe = $rustupCommand.Source
            $cargoBin = Split-Path -Parent $rustupExe
        } else {
            Write-Host '[SETUP] rustup is missing. Installing the official minimal Rust bootstrap...'
            $rustupInstaller = Join-Path $env:TEMP 'rustup-init-x86_64-pc-windows-msvc.exe'
            Invoke-WebRequest -UseBasicParsing -Uri 'https://static.rust-lang.org/rustup/dist/x86_64-pc-windows-msvc/rustup-init.exe' -OutFile $rustupInstaller
            $rustupProcess = Start-Process -FilePath $rustupInstaller -ArgumentList @(
                '-y', '--default-host', 'x86_64-pc-windows-msvc',
                '--default-toolchain', 'none', '--profile', 'minimal'
            ) -Wait -PassThru
            if ($rustupProcess.ExitCode -ne 0) {
                throw "rustup-init failed with exit code $($rustupProcess.ExitCode)."
            }
        }
    } else {
        Write-Host '[OK] rustup is already installed.'
    }

    if (Test-Path $cargoBin) {
        $env:PATH = "$cargoBin;$env:PATH"
    }
    if (-not (Test-Path $rustupExe)) {
        $rustupCommand = Get-Command rustup.exe -ErrorAction SilentlyContinue
        if (-not $rustupCommand) {
            throw 'rustup installation finished, but rustup.exe could not be located.'
        }
        $rustupExe = $rustupCommand.Source
    }

    $toolchainFile = Join-Path $PSScriptRoot '..\rust-toolchain.toml'
    if (-not (Test-Path $toolchainFile)) {
        throw 'rust-toolchain.toml was not found next to the repository tools folder.'
    }
    $toolchainText = Get-Content -LiteralPath $toolchainFile -Raw
    $toolchainMatch = [regex]::Match($toolchainText, '(?m)^\s*channel\s*=\s*"([^"]+)"')
    if (-not $toolchainMatch.Success) {
        throw 'Could not read the pinned Rust channel from rust-toolchain.toml.'
    }
    $rustToolchain = $toolchainMatch.Groups[1].Value

    Write-Host "[SETUP] Ensuring pinned Rust toolchain $rustToolchain (minimal profile)..."
    Invoke-CheckedNative -FilePath $rustupExe -Arguments @(
        'toolchain', 'install', $rustToolchain, '--profile', 'minimal'
    )
    Invoke-CheckedNative -FilePath $rustupExe -Arguments @(
        'target', 'add', 'x86_64-pc-windows-msvc', '--toolchain', $rustToolchain
    )
    if (-not (Test-Path (Join-Path $cargoBin 'cargo.exe'))) {
        throw 'The Rust toolchain was installed, but cargo.exe is missing.'
    }

    # The WPF launcher targets net8.0-windows. On Windows, the .NET 8 SDK
    # already contains the .NET, Desktop, and ASP.NET Core runtimes.
    # This repository currently targets net8.0-windows. .NET 8 reached end of support
    # on 2026-11-10; install it only for source compatibility, and warn the user.
    Write-Host '[NOTICE] The launcher targets .NET 8, which reached end of support on 2026-11-10.' -ForegroundColor Yellow
    Write-Host '[NOTICE] A separate launcher retargeting to a supported .NET LTS release is recommended.'

    $systemDotnetRoot = Join-Path $env:ProgramFiles 'dotnet'
    if (Test-Path $systemDotnetRoot) {
        $env:PATH = "$systemDotnetRoot;$env:PATH"
    }

    $systemDotnetExe = Join-Path $systemDotnetRoot 'dotnet.exe'
    $hasNet8Sdk = $false
    if (Test-Path $systemDotnetExe) {
        $sdkList = @(& $systemDotnetExe --list-sdks 2>$null)
        $hasNet8Sdk = [bool]($sdkList | Where-Object { $_ -match '^\s*8\.' })
    }

    $dotnetInstallScript = Join-Path $env:TEMP 'dotnet-install-8.ps1'
    if (-not $hasNet8Sdk) {
        Write-Host '[SETUP] .NET 8 SDK is missing. Installing only the .NET 8 SDK...'
        Invoke-WebRequest -UseBasicParsing -Uri 'https://dot.net/v1/dotnet-install.ps1' -OutFile $dotnetInstallScript
        $dotnetRoot = Join-Path $env:ProgramFiles 'dotnet'
        Start-ElevatedInstaller -FilePath (Join-Path $PSHOME 'powershell.exe') -Arguments @(
            '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $dotnetInstallScript,
            '-Channel', '8.0', '-Architecture', 'x64', '-InstallDir', $dotnetRoot
        )
    } else {
        Write-Host '[OK] .NET 8 SDK is already installed.'
    }

    if (-not (Test-Path $systemDotnetExe)) {
        throw '.NET installation finished, but the system-wide dotnet.exe could not be located.'
    }
    $env:PATH = "$systemDotnetRoot;$env:PATH"
    $finalSdkList = @(& $systemDotnetExe --list-sdks 2>$null)
    if (-not [bool]($finalSdkList | Where-Object { $_ -match '^\s*8\.' })) {
        throw 'The .NET 8 SDK is still missing after the installation attempt.'
    }

    $desktopRuntimeDirectory = Join-Path $systemDotnetRoot 'shared\Microsoft.WindowsDesktop.App'
    $hasSystemDesktopRuntime8 = $false
    if (Test-Path $desktopRuntimeDirectory) {
        $hasSystemDesktopRuntime8 = [bool](Get-ChildItem -Path $desktopRuntimeDirectory -Directory -ErrorAction SilentlyContinue | Where-Object { $_.Name -match '^8\.' })
    }
    if (-not $hasSystemDesktopRuntime8) {
        Write-Host '[SETUP] .NET 8 Desktop Runtime is missing. Installing only the WPF runtime...'
        if (-not (Test-Path $dotnetInstallScript)) {
            Invoke-WebRequest -UseBasicParsing -Uri 'https://dot.net/v1/dotnet-install.ps1' -OutFile $dotnetInstallScript
        }
        $dotnetRoot = Join-Path $env:ProgramFiles 'dotnet'
        Start-ElevatedInstaller -FilePath (Join-Path $PSHOME 'powershell.exe') -Arguments @(
            '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $dotnetInstallScript,
            '-Runtime', 'windowsdesktop', '-Channel', '8.0',
            '-Architecture', 'x64', '-InstallDir', $dotnetRoot
        )
    } else {
        Write-Host '[OK] .NET 8 Desktop Runtime is already installed system-wide.'
    }
    $finalRuntimeList = @(& $systemDotnetExe --list-runtimes 2>$null)
    if (-not [bool]($finalRuntimeList | Where-Object { $_ -match '^Microsoft\.WindowsDesktop\.App 8\.' })) {
        throw 'The .NET 8 Desktop Runtime is still missing after the installation attempt.'
    }

    # Rust's MSVC target needs only the linker/compiler tools and a Windows SDK.
    # Do not install the full C++ workload, IDE, CMake, testing tools, or extras.
    $vcComponent = 'Microsoft.VisualStudio.Component.VC.Tools.x86.x64'
    $sdkComponent = 'Microsoft.VisualStudio.Component.Windows11SDK.26100'
    $programFilesX86 = [Environment]::GetFolderPath('ProgramFilesX86')
    $vsInstallerDirectory = Join-Path $programFilesX86 'Microsoft Visual Studio\Installer'
    $vswherePath = Join-Path $vsInstallerDirectory 'vswhere.exe'
    $vsSetupPath = Join-Path $vsInstallerDirectory 'setup.exe'

    $vsInstallPath = Get-VisualStudioInstallPath -VsWherePath $vswherePath -VcComponent $vcComponent
    $hasMsvc = Test-MsvcLinker -InstallationPath $vsInstallPath

    $hasWindowsSdk = Test-WindowsSdkInstalled
    $componentsToAdd = @()
    if (-not $hasMsvc) { $componentsToAdd += $vcComponent }
    if (-not $hasWindowsSdk) { $componentsToAdd += $sdkComponent }

    if ($componentsToAdd.Count -gt 0) {
        Write-Host '[SETUP] Installing only the missing MSVC/Windows SDK components...'
        if ($vsInstallPath -and (Test-Path $vsSetupPath)) {
            $vsArguments = @('modify', '--installPath', $vsInstallPath)
            foreach ($component in $componentsToAdd) {
                $vsArguments += @('--add', $component)
            }
            $vsArguments += @('--passive', '--wait', '--norestart')
            Start-ElevatedInstaller -FilePath $vsSetupPath -Arguments $vsArguments
        } else {
            $vsBootstrapper = Join-Path $env:TEMP 'vs_BuildTools_minimal.exe'
            Invoke-WebRequest -UseBasicParsing -Uri 'https://aka.ms/vs/17/release/vs_BuildTools.exe' -OutFile $vsBootstrapper

            $buildToolsPath = Join-Path $programFilesX86 'Microsoft Visual Studio\2022\BuildTools'
            $vsArguments = @('--installPath', $buildToolsPath)
            foreach ($component in $componentsToAdd) {
                $vsArguments += @('--add', $component)
            }
            $vsArguments += @('--passive', '--wait', '--norestart', '--nocache')
            Start-ElevatedInstaller -FilePath $vsBootstrapper -Arguments $vsArguments
        }
    } else {
        Write-Host '[OK] MSVC x64 tools and Windows SDK are already installed.'
    }

    $vsInstallPath = Get-VisualStudioInstallPath -VsWherePath $vswherePath -VcComponent $vcComponent
    if (-not (Test-MsvcLinker -InstallationPath $vsInstallPath)) {
        throw 'MSVC link.exe was not found after the Build Tools setup.'
    }
    if (-not (Test-WindowsSdkInstalled)) {
        throw 'Windows SDK libraries were not found after the Build Tools setup.'
    }

    Write-Host ''
    Write-Host '[OK] All required build/runtime prerequisites are ready.' -ForegroundColor Green
    Write-Host 'No optional Visual Studio workloads, IDE, CMake, or extra Rust toolchains were installed.'
    Write-Host 'AMD FidelityFX DLLs are installed in the separate packaging step from AMD GPUOpen, with signature verification.'
    exit 0
}
catch {
    Write-Host ''
    Write-Host "[SETUP ERROR] $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}
