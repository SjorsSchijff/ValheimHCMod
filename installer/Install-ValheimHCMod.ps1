<#
.SYNOPSIS
    Transparent, step-by-step installer for ValheimHCMod (Windows).
.DESCRIPTION
    Explains what ValheimHCMod does, detects Valheim / BepInEx / r2modman / Thunderstore
    locations, shows the exact files and SHA-256 checksum before making any changes,
    and verifies the installed file afterwards.
.PARAMETER TargetPath
    Optional Valheim or mod-manager profile directory to install into.
.PARAMETER Uninstall
    Remove ValheimHCMod instead of installing it.
#>
[CmdletBinding()]
param(
    [string]$TargetPath = "",
    [switch]$Uninstall
)

$ErrorActionPreference = "Stop"

$ModName = "ValheimHCMod"
$ModVersion = "1.0.1"
$DllFileName = "ValheimHCMod.dll"
$ConfigFileName = "com.valheimhcmod.worldorigin.cfg"

function Write-Header($title) {
    Write-Host ""
    Write-Host ("=" * 72) -ForegroundColor Cyan
    Write-Host "  $title" -ForegroundColor Cyan
    Write-Host ("=" * 72) -ForegroundColor Cyan
}

function Write-Section($step, $title) {
    Write-Host ""
    Write-Host "[$step] $title" -ForegroundColor Yellow
    Write-Host ("-" * 72) -ForegroundColor DarkGray
}

function Find-SourceDll {
    $candidates = @(
        (Join-Path $PSScriptRoot $DllFileName),
        (Join-Path $PSScriptRoot "..\src\ValheimHCMod\bin\Release\$DllFileName"),
        (Join-Path $PSScriptRoot "..\src\ValheimHCMod\bin\Debug\$DllFileName")
    )
    foreach ($path in $candidates) {
        if (Test-Path -LiteralPath $path) {
            return (Resolve-Path -LiteralPath $path).Path
        }
    }
    return $null
}

function Get-SteamLibraryFolders {
    $roots = [System.Collections.Generic.List[string]]::new()
    $defaultSteamPaths = @(
        "${env:ProgramFiles(x86)}\Steam",
        "${env:ProgramFiles}\Steam",
        "C:\Steam",
        "D:\Steam",
        "D:\SteamLibrary"
    )

    try {
        $regSteam = (Get-ItemProperty -Path "HKCU:\Software\Valve\Steam" -Name "SteamPath" -ErrorAction SilentlyContinue).SteamPath
        if ($regSteam) {
            $defaultSteamPaths = @($regSteam.Replace("/", "\")) + $defaultSteamPaths
        }
    } catch { }

    $seen = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::OrdinalIgnoreCase)
    foreach ($steamDir in $defaultSteamPaths) {
        if (-not $steamDir -or -not (Test-Path -LiteralPath $steamDir)) { continue }
        if ($seen.Add($steamDir)) { $roots.Add($steamDir) }

        $vdf = Join-Path $steamDir "steamapps\libraryfolders.vdf"
        if (Test-Path -LiteralPath $vdf) {
            $lines = Get-Content -LiteralPath $vdf -ErrorAction SilentlyContinue
            foreach ($line in $lines) {
                if ($line -match '"path"\s+"([^"]+)"') {
                    $libPath = $Matches[1].Replace("\\", "\")
                    if ((Test-Path -LiteralPath $libPath) -and $seen.Add($libPath)) {
                        $roots.Add($libPath)
                    }
                }
            }
        }
    }
    return $roots
}

function Detect-Targets {
    $targets = [System.Collections.Generic.List[PSCustomObject]]::new()
    $seen = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::OrdinalIgnoreCase)

    function Add-Candidate([string]$label, [string]$dir) {
        if (-not $dir -or -not (Test-Path -LiteralPath $dir)) { return }
        $full = (Resolve-Path -LiteralPath $dir).Path
        if (-not $seen.Add($full)) { return }

        $hasBepInEx = (Test-Path -LiteralPath (Join-Path $full "BepInEx\core\BepInEx.dll")) -or
                      (Test-Path -LiteralPath (Join-Path $full "BepInEx\plugins"))
        $isInstalled = Test-Path -LiteralPath (Join-Path $full "BepInEx\plugins\$ModName\$DllFileName")

        $targets.Add([PSCustomObject]@{
            Label       = $label
            Path        = $full
            HasBepInEx  = $hasBepInEx
            IsInstalled = $isInstalled
        })
    }

    foreach ($lib in Get-SteamLibraryFolders) {
        Add-Candidate "Steam - Valheim" (Join-Path $lib "steamapps\common\Valheim")
        Add-Candidate "Steam - Valheim Dedicated Server" (Join-Path $lib "steamapps\common\Valheim dedicated server")
    }

    if ($env:APPDATA) {
        $r2Profiles = Join-Path $env:APPDATA "r2modmanPlus-local\Valheim\profiles"
        if (Test-Path -LiteralPath $r2Profiles) {
            Get-ChildItem -LiteralPath $r2Profiles -Directory -ErrorAction SilentlyContinue | ForEach-Object {
                Add-Candidate "r2modman Profile ($($_.Name))" $_.FullName
            }
        }

        $tsProfiles = Join-Path $env:APPDATA "Thunderstore Mod Manager\DataFolder\Valheim\profiles"
        if (Test-Path -LiteralPath $tsProfiles) {
            Get-ChildItem -LiteralPath $tsProfiles -Directory -ErrorAction SilentlyContinue | ForEach-Object {
                Add-Candidate "Thunderstore Profile ($($_.Name))" $_.FullName
            }
        }
    }

    return $targets
}

# ==============================================================================
# STEP 1: Explain what the mod does (full transparency before doing anything)
# ==============================================================================
Write-Header "$ModName v$ModVersion - Transparent Installer"

Write-Section "1/4" "What This Mod Does"
Write-Host "  $ModName is a Hardcore world-integrity mod for Valheim (BepInEx 5)."
Write-Host ""
Write-Host "  When you play on a server running ${ModName}:" -ForegroundColor White
Write-Host "   * Items crafted on the HC server are stamped with a server-signed world tag."
Write-Host "   * On join, your inventory is checked and access is denied if any item came"
Write-Host "     from another world (without saving over or modifying your character file)."
Write-Host "   * Records your skill levels on the server during play and on logout, and"
Write-Host "     denies access if skills were trained up offline (e.g. training dummy)."
Write-Host "   * If your character has previously entered another world, the server yells"
Write-Host "     out a public alert to everyone in the world — even if all items in your"
Write-Host "     bag are from the HC server."
Write-Host "   * Shows a subtle 'World Origin' line on item tooltips."
Write-Host ""
Write-Host "  What this mod does NOT do:" -ForegroundColor Green
Write-Host "   * Does NOT contact any external server or send telemetry."
Write-Host "   * Does NOT modify your character save when access is denied."
Write-Host "   * Stays completely inactive when you join servers without $ModName."
Write-Host "   * Only writes ONE file ($DllFileName) into your BepInEx plugins folder."

# ==============================================================================
# STEP 2: Locate source DLL and display checksum
# ==============================================================================
$sourceDll = $null
$sourceHash = ""
$sourceSizeKb = 0

if (-not $Uninstall) {
    Write-Section "2/4" "Verifying Mod File"
    $sourceDll = Find-SourceDll
    if (-not $sourceDll) {
        Write-Host "  ERROR: Could not find $DllFileName next to this installer." -ForegroundColor Red
        Write-Host "  Place $DllFileName in the same folder as this script (or build the project first)." -ForegroundColor Red
        exit 1
    }

    $fileInfo = Get-Item -LiteralPath $sourceDll
    $sourceSizeKb = [Math]::Round($fileInfo.Length / 1KB, 1)
    $sourceHash = (Get-FileHash -LiteralPath $sourceDll -Algorithm SHA256).Hash

    Write-Host "  Source File : $sourceDll"
    Write-Host "  File Size   : $sourceSizeKb KB"
    Write-Host "  SHA-256     : $sourceHash" -ForegroundColor DarkCyan
}

# ==============================================================================
# STEP 3: Choose target installation folder
# ==============================================================================
Write-Section "3/4" "Select Valheim / Mod Manager Location"

$selectedPath = $TargetPath
$hasBepInEx = $false

if ([string]::IsNullOrWhiteSpace($selectedPath)) {
    # @() is required: Windows PowerShell 5.1 has no .Count on a single unwrapped result.
    $detected = @(Detect-Targets)
    if ($detected.Count -gt 0) {
        Write-Host "  Detected Valheim installations / profiles:"
        Write-Host ""
        for ($i = 0; $i -lt $detected.Count; $i++) {
            $item = $detected[$i]
            $bepStatus = if ($item.HasBepInEx) { "[BepInEx OK]" } else { "[No BepInEx]" }
            $modStatus = if ($item.IsInstalled) { " [Mod Already Installed]" } else { "" }
            $color = if ($item.HasBepInEx) { "Green" } else { "DarkYellow" }
            Write-Host ("   {0}) {1} " -f ($i + 1), $item.Label) -NoNewline
            Write-Host "$bepStatus$modStatus" -ForegroundColor $color
            Write-Host ("      {0}" -f $item.Path) -ForegroundColor DarkGray
        }
        Write-Host ""
        Write-Host "   M) Enter a custom folder path manually"
        Write-Host "   Q) Quit without making any changes"
        Write-Host ""

        while ($true) {
            $choice = (Read-Host "  Choose an option [1-$($detected.Count), M, Q]").Trim()
            if ($choice -match '^[Qq]$') {
                Write-Host "  Cancelled. No files were changed." -ForegroundColor Yellow
                exit 0
            }
            if ($choice -match '^[Mm]$') {
                $selectedPath = (Read-Host "  Enter full path to Valheim folder (or r2modman profile folder)").Trim('" ')
                break
            }
            $num = 0
            if ([int]::TryParse($choice, [ref]$num) -and $num -ge 1 -and $num -le $detected.Count) {
                $selectedPath = $detected[$num - 1].Path
                break
            }
            Write-Host "  Invalid selection. Please try again." -ForegroundColor Red
        }
    } else {
        Write-Host "  No Valheim folder was auto-detected." -ForegroundColor DarkYellow
        $selectedPath = (Read-Host "  Enter full path to Valheim folder (or press Enter to cancel)").Trim('" ')
        if ([string]::IsNullOrWhiteSpace($selectedPath)) {
            Write-Host "  Cancelled. No files were changed." -ForegroundColor Yellow
            exit 0
        }
    }
}

if (-not (Test-Path -LiteralPath $selectedPath)) {
    Write-Host "  ERROR: Folder does not exist: $selectedPath" -ForegroundColor Red
    exit 1
}

$selectedPath = (Resolve-Path -LiteralPath $selectedPath).Path
$hasBepInEx = (Test-Path -LiteralPath (Join-Path $selectedPath "BepInEx\core\BepInEx.dll")) -or
              (Test-Path -LiteralPath (Join-Path $selectedPath "BepInEx\plugins"))

$destDir = Join-Path $selectedPath "BepInEx\plugins\$ModName"
$destDll = Join-Path $destDir $DllFileName
$configPath = Join-Path $selectedPath "BepInEx\config\$ConfigFileName"
$alreadyInstalled = Test-Path -LiteralPath $destDll

if (-not $Uninstall -and $alreadyInstalled) {
    Write-Host ""
    Write-Host "  $ModName is already installed at:" -ForegroundColor Cyan
    Write-Host "    $destDll"
    $actionChoice = (Read-Host "  Type [U] to Update/Reinstall, [R] to Remove/Uninstall, or [Q] to Quit [U/R/Q]").Trim()
    if ($actionChoice -match '^[Qq]$') {
        Write-Host "  Cancelled. No files were changed." -ForegroundColor Yellow
        exit 0
    }
    if ($actionChoice -match '^[Rr]$') {
        $Uninstall = $true
    }
}

# ==============================================================================
# STEP 4: Review exact plan and ask explicit confirmation
# ==============================================================================
Write-Section "4/4" "Review Exact Changes Before Proceeding"

if ($Uninstall) {
    if (-not $alreadyInstalled) {
        Write-Host "  $ModName is not installed at $destDll." -ForegroundColor Yellow
        exit 0
    }
    Write-Host "  Action      : UNINSTALL" -ForegroundColor Red
    Write-Host "  Will delete : $destDll"
    Write-Host "  Kept intact : $configPath (your config file is NOT deleted)"
    Write-Host ""
    $confirm = (Read-Host "  Proceed with uninstall? [y/N]").Trim()
    if ($confirm -notmatch '^[Yy]$') {
        Write-Host "  Cancelled. No files were changed." -ForegroundColor Yellow
        exit 0
    }

    Remove-Item -LiteralPath $destDll -Force
    if ((Test-Path -LiteralPath $destDir) -and ((Get-ChildItem -LiteralPath $destDir).Count -eq 0)) {
        Remove-Item -LiteralPath $destDir -Force
    }

    Write-Host ""
    Write-Host "  SUCCESS: $ModName has been uninstalled cleanly." -ForegroundColor Green
    exit 0
}

if (-not $hasBepInEx) {
    Write-Host "  WARNING: BepInEx was not detected inside:" -ForegroundColor DarkYellow
    Write-Host "    $selectedPath" -ForegroundColor DarkYellow
    Write-Host "  Valheim requires BepInExPack_Valheim to load plugins:" -ForegroundColor DarkYellow
    Write-Host "    https://thunderstore.io/c/valheim/p/denikson/BepInExPack_Valheim/" -ForegroundColor Cyan
    Write-Host "  (You can still install now and install BepInEx afterwards.)" -ForegroundColor DarkYellow
    Write-Host ""
}

$actionLabel = if ($alreadyInstalled) { "UPDATE EXISTING INSTALL" } else { "FRESH INSTALL" }
Write-Host "  Action            : $actionLabel" -ForegroundColor Green
Write-Host "  Source File       : $sourceDll ($sourceSizeKb KB)"
Write-Host "  Install Folder    : $destDir"
Write-Host "  Installed File    : $destDll"
Write-Host "  Config (on launch): $configPath"
Write-Host "  Server Key (hosts): $selectedPath\BepInEx\config\$ModName\world_<UID>.key"
Write-Host "  Other Files Edited: NONE"
Write-Host ""

$confirm = (Read-Host "  Proceed with installation? [Y/n]").Trim()
if ($confirm -ne "" -and $confirm -notmatch '^[Yy]$') {
    Write-Host "  Cancelled. No files were changed." -ForegroundColor Yellow
    exit 0
}

New-Item -ItemType Directory -Path $destDir -Force | Out-Null
Copy-Item -LiteralPath $sourceDll -Destination $destDll -Force

$installedHash = (Get-FileHash -LiteralPath $destDll -Algorithm SHA256).Hash
if ($installedHash -ne $sourceHash) {
    Write-Host "  ERROR: SHA-256 verification failed after copy!" -ForegroundColor Red
    Write-Host "    Expected: $sourceHash" -ForegroundColor Red
    Write-Host "    Actual  : $installedHash" -ForegroundColor Red
    exit 1
}

Write-Host ""
Write-Host ("=" * 72) -ForegroundColor Green
Write-Host "  INSTALLATION COMPLETE & VERIFIED!" -ForegroundColor Green
Write-Host ("=" * 72) -ForegroundColor Green
Write-Host "  Installed : $destDll"
Write-Host "  SHA-256   : $installedHash (MATCH)" -ForegroundColor Green
Write-Host ""
Write-Host "  Next steps:" -ForegroundColor White
Write-Host "   1. Launch Valheim (through Steam or your mod manager)."
Write-Host "   2. Join the Hardcore server with a fresh or HC-verified character."
Write-Host "   3. To uninstall later, re-run this installer and choose [R]."
