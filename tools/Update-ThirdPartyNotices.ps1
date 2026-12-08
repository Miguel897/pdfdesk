<#
.SYNOPSIS
    Regenerates the PDFium section of THIRD-PARTY-NOTICES.txt from the pdfium-binaries release that
    matches the bblanchon.PDFium.Win32 version in Directory.Packages.props.

.DESCRIPTION
    The PDFium section starts at the "PDFium binaries (chromium/NNNN)" header and runs to the end of the
    file. It holds the pdfium-binaries LICENSE and every file in the release's licenses/ folder, so a
    PDFium update that adds or changes a bundled component also changes the notices.

    With -Check the file is not written: the script exits 1 if it is out of date (used by CI).
    Needs network access to github.com and tar (both present on Windows 10+ and GitHub runners).

.EXAMPLE
    pwsh tools/Update-ThirdPartyNotices.ps1          # update the file
    pwsh tools/Update-ThirdPartyNotices.ps1 -Check   # fail if it is out of date
#>
[CmdletBinding()]
param([switch]$Check)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$noticesPath = Join-Path $root 'THIRD-PARTY-NOTICES.txt'
$sep = '=' * 80

# 160.0.8179 -> chromium/8179
[xml]$props = Get-Content (Join-Path $root 'Directory.Packages.props') -Raw
$version = ($props.Project.ItemGroup.PackageVersion |
    Where-Object Include -eq 'bblanchon.PDFium.Win32').Version
if (-not $version) { throw 'bblanchon.PDFium.Win32 not found in Directory.Packages.props.' }
$build = $version.Split('.')[2]

$work = Join-Path ([IO.Path]::GetTempPath()) "pdfium-notices-$build-$PID"
New-Item -ItemType Directory -Force $work | Out-Null
try {
    $tgz = Join-Path $work 'pdfium-win-x64.tgz'
    $url = "https://github.com/bblanchon/pdfium-binaries/releases/download/chromium/$build/pdfium-win-x64.tgz"
    Invoke-WebRequest $url -OutFile $tgz
    tar -xzf $tgz -C $work LICENSE licenses
    if ($LASTEXITCODE -ne 0) { throw "tar failed with exit code $LASTEXITCODE." }

    # Some upstream license files are not UTF-8 (FreeType's FTL.TXT is Latin-1): decode UTF-8 strictly
    # and fall back to Windows-1252, so characters such as © survive.
    function Read-Text([string]$path) {
        $bytes = [IO.File]::ReadAllBytes($path)
        try { $text = [Text.UTF8Encoding]::new($false, $true).GetString($bytes) }
        catch [Text.DecoderFallbackException] {
            $text = [Text.Encoding]::GetEncoding(1252).GetString($bytes)
        }
        $text = $text.TrimStart([char]0xFEFF) -replace "`r`n", "`n"
        if (-not $text.EndsWith("`n")) { $text += "`n" }
        $text
    }

    $sb = [Text.StringBuilder]::new()
    [void]$sb.Append("$sep`nPDFium binaries (chromium/$build)`nhttps://github.com/bblanchon/pdfium-binaries`n$sep`n`n")
    [void]$sb.Append((Read-Text (Join-Path $work 'LICENSE')))
    $files = Get-ChildItem (Join-Path $work 'licenses') -File | Sort-Object Name -Culture ([cultureinfo]::InvariantCulture)
    foreach ($f in $files) {
        [void]$sb.Append("`n$sep`nPDFium component: $($f.Name)`n$sep`n`n")
        [void]$sb.Append((Read-Text $f.FullName))
    }
    $section = $sb.ToString()
}
finally {
    Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue
}

$current = [IO.File]::ReadAllText($noticesPath) -replace "`r`n", "`n"
$marker = "$sep`nPDFium binaries ("
$start = $current.IndexOf($marker)
if ($start -lt 0) { throw "PDFium section header not found in $noticesPath." }
$updated = $current.Substring(0, $start) + $section

if ($updated -ceq $current) {
    Write-Host "THIRD-PARTY-NOTICES.txt is up to date (PDFium chromium/$build, $($files.Count) components)."
    exit 0
}
if ($Check) {
    Write-Host "::error file=THIRD-PARTY-NOTICES.txt::The PDFium notices do not match chromium/$build. Run: pwsh tools/Update-ThirdPartyNotices.ps1"
    exit 1
}
[IO.File]::WriteAllText($noticesPath, $updated, [Text.UTF8Encoding]::new($false))
Write-Host "Updated THIRD-PARTY-NOTICES.txt to PDFium chromium/$build ($($files.Count) components)."
