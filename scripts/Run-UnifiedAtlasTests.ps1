<#
.SYNOPSIS
  One deferred Unity 6.3 Medical Atlas acceptance pass (Windows).
.DESCRIPTION
  Run only after all stacked PRs have been integrated into a disposable
  acceptance branch and the developer is ready to test. No Android requests,
  no generated anatomy, no remote server calls, no upload.
  Produces local NUnit XML, Unity logs and a JSON summary with commit SHA.
  Does NOT mark tests passed without an actual Unity result XML.
.EXAMPLE
  .\scripts\Run-UnifiedAtlasTests.ps1 -UnityExe "C:\Program Files\Unity\Hub\Editor\6000.3.28f1\Editor\Unity.exe" -ProjectPath "D:\Projects\Unity\MedicalAtlas63" -IncludePlayMode
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string] $UnityExe,
    [Parameter(Mandatory = $true)]
    [string] $ProjectPath,
    [string] $OutputDirectory = "",
    [switch] $IncludePlayMode,
    [switch] $AllowDirtyWorkingTree
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Assert-Exists([string] $Path, [string] $Label) {
    if (-not (Test-Path -LiteralPath $Path)) {
        throw "$Label not found: $Path"
    }
}

function Get-GitValue([string[]] $GitArgs) {
    $text = & git -C $ProjectPath @GitArgs 2>&1
    if ($LASTEXITCODE -ne 0) {
        throw "git command failed: $($GitArgs -join ' ')"
    }
    return (($text | Out-String).Trim())
}

function Invoke-UnitySuite([string] $Platform, [string] $Directory) {
    $xml = Join-Path $Directory ("Unity-" + $Platform + ".xml")
    $log = Join-Path $Directory ("Unity-" + $Platform + ".log")
    $start = Get-Date
    $unityArgs = @(
        '-batchmode',
        '-accept-apiupdate',
        '-runTests',
        '-projectPath', $ProjectPath,
        '-testPlatform', $Platform,
        '-testResults', $xml,
        '-logFile', $log
    )
    Write-Host "Running Unity $Platform tests. No other Unity Editor may have this project open."
    & $UnityExe @unityArgs
    $code = $LASTEXITCODE
    $seconds = ((Get-Date) - $start).TotalSeconds

    $result = [ordered]@{
        platform = $Platform
        started = $start.ToString('o')
        duration_seconds = [math]::Round($seconds, 2)
        exit_code = $code
        xml_file = $xml
        log_file = $log
        total = $null
        passed = $null
        failed = $null
        skipped = $null
        outcome = 'NO_REPORT'
    }

    if (Test-Path -LiteralPath $xml) {
        try {
            [xml] $parsed = Get-Content -LiteralPath $xml -Raw -Encoding UTF8
            $root = $parsed.DocumentElement
            if ($root -eq $null -or $root.LocalName -ne 'test-run') {
                throw 'XML root is not NUnit test-run.'
            }
            $result.total = [int] $root.GetAttribute('total')
            $result.passed = [int] $root.GetAttribute('passed')
            $result.failed = [int] $root.GetAttribute('failed')
            $result.skipped = [int] $root.GetAttribute('skipped')
            $result.outcome = $root.GetAttribute('result')
            if ($result.total -eq 0) {
                $result.outcome = 'NO_TESTS'
            }
        }
        catch {
            $result.outcome = 'INVALID_XML'
        }
    }

    if ($code -ne 0 -or $result.failed -gt 0 -or $result.skipped -gt 0 -or
        $result.outcome -notin @('Passed', 'PassedWithWarnings')) {
        $result.outcome = 'FAILED_OR_INCOMPLETE'
    }
    return [pscustomobject]$result
}

Assert-Exists $UnityExe 'Unity Editor executable'
Assert-Exists $ProjectPath 'Unity project directory'
$ProjectPath = (Resolve-Path -LiteralPath $ProjectPath).Path
Assert-Exists (Join-Path $ProjectPath 'Assets') 'Assets directory'
Assert-Exists (Join-Path $ProjectPath 'ProjectSettings\ProjectVersion.txt') 'ProjectVersion'
Assert-Exists (Join-Path $ProjectPath 'Assets\Atlas\Tests\EditMode\Atlas.EditModeTests.asmdef') 'Atlas EditMode suite'
Assert-Exists (Join-Path $ProjectPath 'Assets\Atlas\Tests\EditMode\AtlasResearchTaskSessionTests.cs') 'Last planned Atlas research test suite'

$versionLine = Get-Content -LiteralPath (
    Join-Path $ProjectPath 'ProjectSettings\ProjectVersion.txt') -First 1
if ($versionLine -notmatch '6000\.3\.28f1') {
    throw "ProjectVersion is not the expected Unity 6000.3.28f1: $versionLine"
}
$commit = Get-GitValue -GitArgs @('rev-parse', 'HEAD')
$branch = Get-GitValue -GitArgs @('branch', '--show-current')
$dirty = Get-GitValue -GitArgs @('status', '--porcelain')
if ($dirty -and -not $AllowDirtyWorkingTree) {
    throw "Working tree is dirty. Commit/stash before evidence collection, or explicitly use -AllowDirtyWorkingTree."
}
if ($branch -eq 'main') {
    throw "This acceptance must run on a reviewed integration branch, not main."
}

if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path ([IO.Path]::GetTempPath()) (
        'MedicalAtlasAcceptance-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
}
if (Test-Path -LiteralPath $OutputDirectory) {
    throw "Output directory already exists; results are never overwritten: $OutputDirectory"
}
[void](New-Item -ItemType Directory -Path $OutputDirectory -Force)
$OutputDirectory = (Resolve-Path -LiteralPath $OutputDirectory).Path

$summary = [ordered]@{
    schema_version = 1
    status = 'STARTED'
    project_version = $versionLine.Trim()
    git_branch = $branch
    git_commit_sha = $commit
    dirty_worktree = [bool]$dirty
    generated_at_utc = (Get-Date).ToUniversalTime().ToString('o')
    suites = @()
    note = 'These are editor-driven NUnit results, not PlayMode scene acceptance, Android acceptance or medical validation.'
}
try {
    $suites = @()
    $suites += Invoke-UnitySuite 'EditMode' $OutputDirectory
    if ($IncludePlayMode -and $suites[-1].outcome -eq 'Passed') {
        $suites += Invoke-UnitySuite 'PlayMode' $OutputDirectory
    }
    $summary.suites = @($suites)
    $allPassed = $true
    foreach ($item in $suites) {
        if ($item.outcome -ne 'Passed') { $allPassed = $false }
    }
    $summary.status = if ($allPassed) { 'NUNIT_PASSED_ONLY' } else { 'FAILED_OR_INCOMPLETE' }
}
catch {
    $summary.status = 'RUNNER_EXCEPTION'
    $summary.error_category = $_.Exception.GetType().Name
}
finally {
    $summary.finished_at_utc = (Get-Date).ToUniversalTime().ToString('o')
    $summaryPath = Join-Path $OutputDirectory 'acceptance-manifest.json'
    $summary | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $summaryPath -Encoding UTF8
    Write-Host "Local evidence: $OutputDirectory"
    Write-Host "Manifest status: $($summary.status)"
}
if ($summary.status -ne 'NUNIT_PASSED_ONLY') { exit 1 }
exit 0
