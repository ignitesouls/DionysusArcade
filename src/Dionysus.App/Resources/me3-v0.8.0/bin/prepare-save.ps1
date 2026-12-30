# SPDX-License-Identifier: GPL-3.0-only
# Gives every seed its own save file. The launcher runs this right before Mod Engine starts the game.
#
# The name comes from the "savefile" line in dionysus.me3. The first time a seed is launched, this copies the player's
# normal save (ER0000.sl2) to that name without its characters. Settings, key bindings and character presets are in the
# save file, so they come along; graphics settings have a file of their own that every save shares. The normal save is
# only read, never changed. Later launches of the same seed find the file and leave it alone.
#
# When there are several save files from earlier seeds that weren't played lately, it asks whether to delete them.
#
# What it says is in prepare-save.csv. On a French Windows it takes the texts of prepare-save.fr.csv, if that is there.

param([string]$ProfilePath = 'dionysus.me3')
$ErrorActionPreference = 'Stop'

$NormalSave = 'ER0000.sl2'
$OldSavesBeforeAsking = 3      # ask about old saves once there are this many
$KeepDays = 7                  # a save counts as old this many days after it was last played
$Characters = 10
$ChecksumSize = 16             # every part of the save starts with the MD5 of the rest of it
$SummarySize = 0x24C           # what the load screen shows of each character

# The summary the game writes for an empty character slot
$EmptySummary = [Convert]::FromBase64String(
    'AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAP////8AAAAA/////0ZBQ0UEAAAAIAEAAAAAAAAA' +
    'AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAgICAgICAgICAgICAgICAgICAgICAgICAgICAgICAgICAgICAgICAgICAgICAgICA' +
    'gICAgICAgICAgICAgICAgICAgICAgICAgICAgICAgICAgICAgICAgICAgICAgICAgICAgICAgICAgICAgICAgICAgICAgICAgICA' +
    'gICAgICAgICAgICAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA' +
    'AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAP////8AAAAAAQAAAAAAAAAAAAAAAAAAAAAAAAAA' +
    'AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA' +
    'AAAAAAAAAAAAAAAAAAAAAAAAAAD/////////////////////////////////////////////////////////////////////////' +
    '//////////////////////////////////////////////////////8AAAAAAAAAAAAAAAABAAAAAAAAAAAA')

# The texts by key: English, then the Windows language's over them. A missing or empty text stays English.
$Texts = @{}
foreach ($file in 'prepare-save.csv', "prepare-save.$((Get-UICulture).TwoLetterISOLanguageName).csv") {
    $path = Join-Path $PSScriptRoot $file
    try { Import-Csv -LiteralPath $path -Encoding UTF8 | Where-Object { $_.Value } | ForEach-Object { $Texts[$_.Key] = $_.Value } }
    catch { }       # no texts for this language
}

# A text with its values filled in: {0}, {1} and so on. \n in it starts a new line.
function Get-Text([string]$Key, [object[]]$Values) {
    if (-not $Texts.ContainsKey($Key)) { return "$Key $Values" }
    return ($Texts[$Key] -replace '\\n', "`n") -f $Values
}

function Show-Box([string]$Text, [string]$Buttons, [string]$Icon) {
    Add-Type -AssemblyName System.Windows.Forms
    $owner = New-Object System.Windows.Forms.Form
    $owner.TopMost = $true
    try { return [string][System.Windows.Forms.MessageBox]::Show($owner, $Text, (Get-Text 'title'), $Buttons, $Icon) }
    finally { $owner.Dispose() }
}

# The folder with the save files of the Steam account that is logged in, or of the last one that played
function Find-SaveFolder {
    $root = Join-Path $env:APPDATA 'EldenRing'
    $steam = Get-ItemProperty -Path 'HKCU:\Software\Valve\Steam\ActiveProcess' -ErrorAction SilentlyContinue
    if ($steam -and $steam.ActiveUser) {
        $steamId = 76561197960265728 + ([long]$steam.ActiveUser -band 4294967295)
        return Join-Path $root ([string]$steamId)
    }
    $last = Get-ChildItem -Path (Join-Path $root "*\$NormalSave") -ErrorAction SilentlyContinue |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if ($last) { return $last.DirectoryName }
    return $null
}

# Copies a save file without its characters
function Copy-WithoutCharacters([string]$From, [string]$To) {
    [byte[]]$save = [IO.File]::ReadAllBytes($From)
    if ($save.Length -lt 0x300 -or [Text.Encoding]::ASCII.GetString($save, 0, 4) -ne 'BND4' -or
        [BitConverter]::ToInt32($save, 0x0C) -ne $Characters + 2) {
        throw (Get-Text 'unknown_format' $NormalSave)
    }

    # The parts: one per character, then the settings, then the game's params
    $parts = @(for ($i = 0; $i -le $Characters; $i++) {
        $entry = 0x40 + 0x20 * $i
        @{ Start = [BitConverter]::ToInt32($save, $entry + 16); Size = [int][BitConverter]::ToInt64($save, $entry + 8) }
    })

    # In the settings: version, Steam ID, options, the menu's own data (character presets are in it), then which
    # character slots are in use, then the ten summaries
    $menu = $parts[$Characters].Start + $ChecksumSize + 4 + 8 + 0x140
    $inUse = $menu + 8 + [BitConverter]::ToInt32($save, $menu + 4)
    $summaries = $inUse + $Characters
    $end = $parts[$Characters].Start + $parts[$Characters].Size
    if ($inUse -le $menu -or $summaries + $Characters * $SummarySize -gt $end) {
        throw (Get-Text 'unknown_format' $NormalSave)
    }
    for ($i = 0; $i -lt $Characters; $i++) {
        if ($save[$inUse + $i] -gt 1 -or
            [Text.Encoding]::ASCII.GetString($save, $summaries + $i * $SummarySize + 0x3A, 4) -ne 'FACE') {
            throw (Get-Text 'unknown_format' $NormalSave)
        }
    }

    [Array]::Clear($save, $inUse, $Characters)
    for ($i = 0; $i -lt $Characters; $i++) {
        [Array]::Copy($EmptySummary, 0, $save, $summaries + $i * $SummarySize, $SummarySize)
        [Array]::Clear($save, $parts[$i].Start + $ChecksumSize, $parts[$i].Size - $ChecksumSize)
    }

    $md5 = [Security.Cryptography.MD5]::Create()
    foreach ($part in $parts) {
        [byte[]]$hash = $md5.ComputeHash($save, $part.Start + $ChecksumSize, $part.Size - $ChecksumSize)
        [Array]::Copy($hash, 0, $save, $part.Start, $ChecksumSize)
    }

    # Under another name first, so a copy that was cut short is never taken for a save
    [IO.File]::WriteAllBytes("$To.tmp", $save)
    Move-Item -LiteralPath "$To.tmp" -Destination $To
}

# Asks about the save files of earlier seeds. Only ever touches files that Dionysus named.
function Remove-OldSaves([string]$Folder, [string]$Current) {
    $newest = (Get-Date).AddDays(-$KeepDays)
    $old = @(Get-ChildItem -LiteralPath $Folder -Filter 'dionysus-*.sl2' |
        Where-Object { $_.Extension -eq '.sl2' -and $_.Name -ne $Current -and $_.LastWriteTime -lt $newest } |
        Sort-Object LastWriteTime -Descending)
    if ($old.Count -lt $OldSavesBeforeAsking) { return }

    $files = @(Get-ChildItem -LiteralPath $Folder -Filter 'dionysus-*' |
        Where-Object { ($old.Name -contains $_.Name) -or ($old.Name -contains ($_.Name -replace '\.bak$', '')) })
    $megabytes = [Math]::Round(($files | Measure-Object -Property Length -Sum).Sum / 1MB)
    $list = ($old | Select-Object -First 10 | ForEach-Object { Get-Text 'last_played' $_.BaseName, $_.LastWriteTime }) -join "`n"
    $text = Get-Text 'old_saves' $old.Count, $KeepDays, $megabytes, $list
    if ((Show-Box $text 'YesNo' 'Question') -eq 'Yes') {
        Add-Type -AssemblyName Microsoft.VisualBasic
        foreach ($file in $files) {
            [Microsoft.VisualBasic.FileIO.FileSystem]::DeleteFile($file.FullName, 'OnlyErrorDialogs', 'SendToRecycleBin')
        }
    }
}

try {
    $line = Select-String -LiteralPath $ProfilePath -Pattern '^\s*savefile\s*=\s*"([^"]+)"' | Select-Object -First 1
    if (-not $line) { exit 0 }      # this build uses the normal save
    $name = $line.Matches[0].Groups[1].Value

    $folder = Find-SaveFolder
    if (-not $folder) { exit 0 }
    $normal = Join-Path $folder $NormalSave
    $target = Join-Path $folder $name
    if ((Test-Path -LiteralPath $target) -or -not (Test-Path -LiteralPath $normal)) { exit 0 }

    Copy-WithoutCharacters $normal $target
    Write-Host "New save file for this seed: $name"
    try { Remove-OldSaves $folder $name } catch { Write-Host "Old save files stay: $($_.Exception.Message)" }
}
catch {
    # Mod Engine copies the normal save itself if this seed has none yet, characters included
    [void](Show-Box (Get-Text 'failed' $_.Exception.Message) 'OK' 'Warning')
}
exit 0
