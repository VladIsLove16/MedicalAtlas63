# Optional v1.1 HTTP smoke; Unity must be in Play Mode on a trusted LAN.
# Intentionally exercises an eager unauthorized POST with a complete body:
# a clean 401 JSON response is required (never a connection reset).
[CmdletBinding()]
param([Parameter(Mandatory = $true)][string]$ServerIPv4, [int]$Port = 8080)
$ErrorActionPreference = 'Stop'
$base = "http://$($ServerIPv4):$Port/api/v1"

function Assert-True([bool]$ok, [string]$message) {
    if (-not $ok) { throw $message }
}
function Expect-Error([string]$path, [string]$method, [int]$expected,
                      [hashtable]$requestHeaders, [object]$body) {
    $request = @{ Uri = ($base + $path); Method = $method; Headers = $requestHeaders; UseBasicParsing = $true }
    if ($method -eq 'POST') {
        $request.ContentType = 'application/json; charset=utf-8'
        $request.Body = [Text.Encoding]::UTF8.GetBytes((ConvertTo-Json -InputObject $body -Compress))
    }
    try {
        $null = Invoke-WebRequest @request
        throw "Expected HTTP $expected from $method $path, got success."
    } catch {
        # PowerShell 5 emits WebException; PowerShell 7 uses a different HTTP
        # exception. A TCP reset must NOT be mistaken for an expected HTTP 401.
        $response = $_.Exception.Response
        if ($null -eq $response) {
            throw "No HTTP response for $method $path (possible TCP reset): $($_.Exception.GetType().Name)"
        }
        $actual = [int]$response.StatusCode
        if ($actual -ne $expected) {
            throw "Expected HTTP $expected from $method $path, got HTTP $actual."
        }
    }
}
function Get-Json([string]$path, [hashtable]$requestHeaders) {
    $reply = Invoke-WebRequest -Uri ($base + $path) -Headers $requestHeaders -UseBasicParsing
    Assert-True ($reply.StatusCode -eq 200) "GET $path failed"
    return ($reply.Content | ConvertFrom-Json)
}
function Post-Json([object]$body, [hashtable]$requestHeaders) {
    $data = ConvertTo-Json -InputObject $body -Compress
    $reply = Invoke-WebRequest -Uri ($base + '/commands') -Method Post -Headers $requestHeaders -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($data)) -UseBasicParsing
    Assert-True ($reply.StatusCode -eq 200) 'POST failed'
    return ($reply.Content | ConvertFrom-Json)
}

# Public GET must succeed without pairing even from a new Android process.
$catalog = Get-Json '/scenarios' @{}
Assert-True ($catalog.protocolVersion -eq 1) 'Expected protocolVersion=1'
Assert-True ($catalog.scenarios.Count -ge 3) 'Three synthetic scenarios expected'
Assert-True (-not [string]::IsNullOrWhiteSpace($catalog.roomId)) 'Missing roomId'
Expect-Error '/status' 'GET' 401 @{} $null
$start = @{ requestId=[guid]::NewGuid().ToString('D'); roomId=$catalog.roomId; scenarioId='cardiac'; event='Start' }
Expect-Error '/commands' 'POST' 401 @{} $start
Write-Host 'Public catalog GET succeeded; protected endpoints without PIN returned 401.'

$secure = Read-Host 'Unity pairing code (hidden input)' -AsSecureString
$ptr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
try { $code = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($ptr) }
finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($ptr) }
$headers = @{ 'X-Atlas-Code' = $code }
$wrong = if ($code -eq '000000') { '000001' } else { '000000' }
$bad = @{ 'X-Atlas-Code' = $wrong }
Assert-True ((Get-Json '/scenarios' $bad).roomId -eq $catalog.roomId) 'Public GET checked invalid PIN'
Expect-Error '/status' 'GET' 401 $bad $null

$status = Get-Json '/status' $headers
Assert-True ($status.roomId -eq $catalog.roomId) 'Room restarted during test'
Assert-True ($status.state -eq 'Ready') 'Restart Unity Play Mode to reset state'
$ack = Post-Json $start $headers
Assert-True ($ack.accepted -and $ack.requestId -eq $start.requestId -and $ack.state -eq 'Running') 'Start ACK invalid'
$repeat = Post-Json $start $headers
Assert-True ($repeat.requestId -eq $ack.requestId -and $repeat.state -eq $ack.state) 'Repeat ACK invalid'
Expect-Error '/commands' 'POST' 409 $headers @{requestId=$start.requestId;roomId=$start.roomId;scenarioId='cardiac';event='Stop'}

foreach ($name in @('Arrhythmia','Pause','Resume','Stop')) {
    $cmd = @{requestId=[guid]::NewGuid().ToString('D');roomId=$status.roomId;scenarioId='cardiac';event=$name}
    $reply = Post-Json $cmd $headers
    Assert-True ($reply.accepted -and $reply.requestId -eq $cmd.requestId) "Missing ACK: $name"
}
Assert-True ((Get-Json '/status' $headers).state -eq 'Finished') 'Expected Finished after Stop'
Write-Host 'HTTP v1.1 smoke PASSED. Unity Canvas should show exactly 5 accepted unique commands.'
Write-Host 'Android mDNS discovery, WorkManager resume, and port release require device-side verification.'
$code = $null
