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
$core = @($xml.SelectNodes("//test-case[contains(@fullname,'Atlas.RemoteControl.Tests.RemoteRoomSessionTests')]"))
$transport = @($xml.SelectNodes("//test-case[contains(@fullname,'Atlas.RemoteControl.Tests.RemoteHttpTransportTests')]"))
$cases = @($core) + @($transport)
$passed = @($cases | Where-Object { $_.result -eq 'Passed' })
$failed = @($cases | Where-Object { $_.result -ne 'Passed' })
Write-Host "Remote Control EditMode: Core=$($core.Count) TCP=$($transport.Count) passed=$($passed.Count)/$($cases.Count)"
if ($core.Count -lt 26 -or $transport.Count -lt 5 -or $failed.Count -ne 0) {
  throw "Expected >=26 Core and >=5 TCP passing EditMode cases, no failures/skips. Inspect $($report.FullName)"
}
Write-Host "Remote Control EditMode PASSED (including real loopback TCP). NUnit XML: $($report.FullName)"
