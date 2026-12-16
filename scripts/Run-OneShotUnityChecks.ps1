<#
Medical Atlas: EXPLICIT manual one-shot Unity EditMode acceptance runner.
This script is never executed by adding it to the repository.
Companion Android/LAN, Canvas/Play Mode, Watson installation, material and
expert-review checks remain MANUAL steps in docs/INTEGRATION_ACCEPTANCE.md.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$UnityExe,
    [string]$ProjectPath = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$exe = [System.IO.Path]::GetFullPath($UnityExe)
$project = [System.IO.Path]::GetFullPath($ProjectPath)
if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) {
    throw "Unity Editor executable not found: $exe"
}
if (-not (Test-Path -LiteralPath (Join-Path $project "ProjectSettings\ProjectVersion.txt"))) {
    throw "Not a Unity project root: $project"
}

$versionText = Get-Content -LiteralPath (Join-Path $project "ProjectSettings\ProjectVersion.txt") -Raw
if ($versionText -notmatch '6000\.3\.28f1') {
    throw "This acceptance plan targets Unity 6000.3.28f1. Project declares: $versionText"
}

$label = Get-Date -Format 'yyyyMMdd-HHmmss'
$results = Join-Path $project ("LocalTestResults\OneShot-" + $label +
    "-" + [guid]::NewGuid().ToString("N").Substring(0, 6))
New-Item -Path $results -ItemType Directory -Force | Out-Null
$xmlFile = Join-Path $results "Unity-EditMode.xml"
$logFile = Join-Path $results "Unity-Editor.log"
$summaryFile = Join-Path $results "SUMMARY.md"

$commit = "unknown"
try {
    $sha = & git -C $project rev-parse HEAD 2>$null
    if ($LASTEXITCODE -eq 0) { $commit = "$sha".Trim() }
} catch { }

Write-Host "Medical Atlas one-shot acceptance / Unity EditMode" -ForegroundColor Cyan
Write-Host "  Project: $project"
Write-Host "  Git:     $commit"
Write-Host "  Output:  $results"
Write-Host "Close other Unity Editor processes using this project before continuing."
Write-Host "Watson/Android testing is NOT run by this script."

$exitCode = 1
try {
    & $exe -batchmode -nographics -quit -projectPath $project -runTests -testPlatform editmode -testResults $xmlFile -logFile $logFile
    $exitCode = $LASTEXITCODE
} catch {
    Write-Warning ("Unity failed to start: " + $_.Exception.Message)
}

$total = "unknown"
$passed = "unknown"
$failed = "unknown"
$skipped = "unknown"
try {
    if (Test-Path -LiteralPath $xmlFile -PathType Leaf) {
        [xml]$report = Get-Content -LiteralPath $xmlFile -Raw
        $node = $report.DocumentElement
        $total = $node.GetAttribute("total")
        $passed = $node.GetAttribute("passed")
        $failed = $node.GetAttribute("failed")
        $skipped = $node.GetAttribute("skipped")
    }
} catch {
    Write-Warning "Could not read Unity NUnit XML: $($_.Exception.Message)"
}

$pass = ($exitCode -eq 0) -and
    (Test-Path -LiteralPath $xmlFile -PathType Leaf) -and
    ($failed -eq "0") -and ($total -ne "0")
$status = if ($pass) { "EDITMODE PASS" } else { "EDITMODE FAILED OR UNVERIFIED" }

$lines = @(
    "# Medical Atlas — Unity EditMode batch",
    "",
    "- Status: **$status**",
    "- Branch/commit: $commit",
    "- Unity version: 6000.3.28f1 (project declaration)",
    "- Unity process exit code: $exitCode",
    "- Total: $total",
    "- Passed: $passed",
    "- Failed: $failed",
    "- Skipped: $skipped",
    "- NUnit XML: Unity-EditMode.xml",
    "- Editor log: Unity-Editor.log",
    "",
    "**This does not cover Play Mode UI, shader visual verification, ",
    "Watson installation/LAN, Android, medical content review or FPS experiments.**",
    "",
    "Continue with docs/INTEGRATION_ACCEPTANCE.md; record each backlog ID separately."
)
[System.IO.File]::WriteAllLines($summaryFile,
    [string[]]$lines, (New-Object System.Text.UTF8Encoding($false)))
Write-Host $status
Write-Host "Saved: $summaryFile"
if (-not $pass) {
    throw "Unity EditMode did not pass. Inspect saved NUnit XML and Unity-Editor.log."
}
