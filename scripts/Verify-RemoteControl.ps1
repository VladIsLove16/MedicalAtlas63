# Run ALL Unity EditMode tests and require the isolated remote contract suite.
[CmdletBinding()]
param(
  [Parameter(Mandatory = $true)][string]$UnityExe,
  [Parameter(Mandatory = $true)][string]$ProjectPath
)
$ErrorActionPreference = 'Stop'
$started = Get-Date
& (Join-Path $PSScriptRoot 'Verify-EditMode.ps1') -UnityExe $UnityExe -ProjectPath $ProjectPath
$folder = Join-Path $ProjectPath 'work\verification'
$report = Get-ChildItem -LiteralPath $folder -Filter 'EditMode-*.xml' -File |
  Where-Object { $_.LastWriteTime -ge $started.AddSeconds(-2) } |
  Sort-Object LastWriteTime -Descending | Select-Object -First 1
if ($null -eq $report) { throw 'No new NUnit XML created.' }
[xml]$xml = Get-Content -LiteralPath $report.FullName -Raw
$cases = @($xml.SelectNodes("//test-case[contains(@fullname,'Atlas.RemoteControl.Tests.RemoteRoomSessionTests')]"))
$passed = @($cases | Where-Object { $_.result -eq 'Passed' })
$failed = @($cases | Where-Object { $_.result -ne 'Passed' })
Write-Host "Remote Control EditMode cases: passed=$($passed.Count) total=$($cases.Count)"
if ($cases.Count -lt 26 -or $failed.Count -ne 0) {
  throw "Expected >=26 passing remote test cases, no failures. Inspect $($report.FullName)"
}
Write-Host "Remote Control EditMode PASSED. NUnit XML: $($report.FullName)"
