# Medical Atlas Control — Unity LAN integration (contract v1.1)

**Date:** 2026-12-15. **Status:** HTTP transport hardening committed; new build **not yet verified in Unity**. User reported successful Android mDNS discovery, PIN pairing, and catalog access on previous build; Start/POST intermittently failed and a no-PIN curl POST returned 401 followed by TCP reset.

## Authority and change scope

- Contract: [MedicalAtlasControl/develop/docs/UNITY_INTEGRATION.md](https://github.com/VladIsLove16/MedicalAtlasControl/blob/develop/docs/UNITY_INTEGRATION.md), SHA `515a4790de4f96eac47898441c406942df5999e5`.
- Current Unity project: `VladIsLove16/MedicalAtlas63`, branch `feature/remote-control-v1.1` based on `main`, Unity **6000.3.28f1**.
- This module was migrated from the separate technical source `Medical-Atlas/feature/medical-atlas-control-unity`. There are **no changes** to atlas Core, anatomy content, old scenes/prefabs, package manifest, ProjectSettings or the Android application.

**v1.1 changes ONLY the endpoint access policy.** JSON `protocolVersion` stays **1**; payloads, enum, ACK and state machine are unchanged.

| Method | PIN | Behavior |
|---|---|---|
| `GET /api/v1/scenarios` | **No PIN** | Read-only synthetic catalog; ignores `X-Atlas-Code` even if incorrect |
| `GET /api/v1/status` | **PIN required** | Returns room state and active scenario after pairing |
| `POST /api/v1/commands` | **PIN required** | ACK only after Unity main-thread state change |

Missing/wrong PIN on protected endpoints -> 401; after five failed attempts / minute / IP -> 429. Anonymous catalog requests are not rate-limited as failed PIN attempts. Android WorkManager can refresh this public catalog after Android process termination without persisting the PIN.

## Module layout

| Location | Role |
|---|---|
| `Assets/Atlas/RemoteControl/Core/RemoteProtocol.cs` | Unity-free DTO, strict request JSON, v1.1 endpoint policy, three synthetic scenarios, room transitions, cache of 256 successful ACKs, PIN failure limiter |
| `Runtime/AtlasLocalHttpServer.cs` | HTTP/1.1 on selected private IPv4 LAN, port 8080 by default, UTF-8/JSON, 16 KiB POST limit, background I/O |
| `Runtime/AtlasMdnsAdvertiser.cs` | DNS-SD/mDNS `_medicalatlas._tcp.local.` over UDP 5353; no PIN in TXT; initial announcement and TTL=0 goodbye |
| `Runtime/AtlasRemoteControlHost.cs` | opt-in Unity MonoBehaviour; requests processed by Update() on the main thread; code, state, last event, count, 8-entry journal, teardown |
| `Editor/AtlasRemotePanelAuthoring.cs` | Unity Editor menu creates an editable **serialized Canvas/uGUI** overlay |
| `Tests/EditMode/RemoteRoomSessionTests.cs` | **26 Core protocol test cases**: v1.1 public catalog, PIN, state transitions, idempotency | 
| `Tests/EditMode/RemoteHttpTransportTests.cs` | **5 real loopback TCP test cases**: early 401 with POST body, `100 Continue`, framing, access policy, PIN-safe diagnostics |

Demo scenarios `cardiac`, `orientation`, `variation` have synthetic descriptions only. **No anatomy, surgical complications, patient data or models are changed.**

## Install directly into the actual Unity project

**No custom installer, no extra clone and no copies from Medical-Atlas required.**

1. Save or commit local changes in `D:\Projects\Unity\MedicalAtlas63` and close Unity Editor.
2. Open **GitHub Desktop**, choose local repository `MedicalAtlas63`, click **Fetch origin**, then select remote branch **`feature/remote-control-v1.1`**. Local `main` remains unchanged.
3. Equivalent optional Git CLI:

```powershell
cd "D:\Projects\Unity\MedicalAtlas63"
git fetch origin
git switch --track origin/feature/remote-control-v1.1
```

If the branch already exists locally, use `git switch feature/remote-control-v1.1`. Unity automatically imports the files from the checked-out branch. Do not run any old `Install-RemoteControl.ps1`.

4. Open project with **Unity 6000.3.28f1**. Confirm that there are no C# compiler errors.
5. In Project window duplicate **`Assets/Atlas/Scenes/DemoStand.unity`** (Ctrl+D), open the copy.
6. In Unity choose **Tools → Medical Atlas → Remote Control → Create Debug Panel in Open Scene**. This creates a separate **Medical Atlas Control (LAN Demo)** GameObject with a Canvas panel, pairing code, state, last event, command counter and a regenerate-code button. **Save the copied scene**.
7. In Inspector select `AtlasRemoteControlHost`; set `roomName` (unique on LAN), `httpPort` (8080 default), and optionally `localIPv4Override` if multiple adapters.
8. Press **Play**. The Unity panel will display the computer IPv4/port and new six-digit PIN. Phone and PC must share a **trusted private Wi-Fi/LAN**, with multicast allowed. Permit Unity only on **Private** Windows Firewall networks; TCP 8080 and mDNS UDP 5353. Never forward the port to the internet.
9. In Android **Medical Atlas Control**, locate room via mDNS, select, enter PIN, send **Start → Arrhythmia → Pause → Resume → Stop**. The Unity counter should show **5 newly accepted** commands. The public catalog must also refresh through Android WorkManager without PIN. Restarted Unity creates a **new roomId and PIN**.
10. Stop Play Mode. Verify that TCP port releases and Android discovery no longer shows the room.

If the mDNS name is not discovered, check firewall, multicast and Wi-Fi client isolation. A manual IPv4 connection can diagnose HTTP but is **not** proof that automatic discovery works.

## Verification: reported vs pending

**Source work:** reviewed current contract, Android `AtlasApi.kt` and `CatalogSyncWorker.kt`; implemented anonymous GET scenarios in HTTP auth dispatch, added 3 NUnit access-policy tests and an optional v1.1 HTTP smoke script. Included original remote Core/Runtime/Editor files and Unity `.meta` GUIDs in the MAIN project repo.

**Not executed after this fix:** compilation in Unity 6000.3, the 31 EditMode test cases (26 Core + 5 real TCP), actual Windows HTTP POST/mDNS, Android commands, WorkManager after Android process termination, shutdown/restart. These require local access to Unity and the phone. Do not call these checks passed until logs exist.

Run optional tests with Unity Editor **closed**:

```powershell
cd "D:\Projects\Unity\MedicalAtlas63"
powershell -ExecutionPolicy Bypass -File ".\scripts\Verify-RemoteControl.ps1" -ProjectPath "D:\Projects\Unity\MedicalAtlas63" -UnityExe "D:\UnityHub\6000.3.28f1\Editor\Unity.exe"
```

The verification script requires at least **26 Core + 5 TCP passing** cases and zero skipped/failed cases; logs and NUnit XML are saved in `work\verification`.

For optional independent HTTP smoke test **while Play Mode is running**:

```powershell
powershell -ExecutionPolicy Bypass -File ".\scripts\Test-RemoteHttp.ps1" -ServerIPv4 192.168.1.25 -Port 8080
```

Use the actual IP shown in Unity. It checks catalog without PIN, 401 on protected endpoints, bad PIN, Start/ACK, duplicate requestId and Stop. **Normal operation requires neither PowerShell script**; use Unity and Android UI.

## Known limitations

- Debug LAN HTTP is unencrypted; six-digit PIN is not production authentication. Isolated trusted teaching network only, no patient data. Production requires secure transport and strong identity/access control.
- IPv4 mDNS is a minimal, single-adapter responder without full Bonjour name conflict handling, IPv6 or sleep/wake recovery. On Windows UDP 5353 may be blocked by firewall or another responder. Errors must not be hidden behind manual IP mode.
- This branch introduces an isolated remote module only, not the later anatomy-content pipeline from the old experimental repository. Keep these integration paths separate until independently reviewed.

## HTTP transport repair for integration testing — 2026-12-15

**Observed in previous build (user report):** Android discovered room via mDNS, authorized and loaded catalog; some Start requests failed with accepted count 0. A body-bearing curl POST without code received `HTTP 401` followed by `curl: (56) Recv failure: Connection was reset`; the original PowerShell smoke script failed too. This strongly suggests unread request bytes were discarded on TCP close. It does **not** by itself prove a successful authorized POST.

**Changes made:**

1. **Early 401/400 with POST body:** the reply (headers, correct UTF-8 byte Content-Length and JSON) is written and flushed; the server half-closes **send** using `Socket.Shutdown(SocketShutdown.Send)` so the final bytes precede FIN, then drains already-in-flight inbound bytes to a bounded 24 KiB / 900 ms budget before full close. This avoids the common Windows RST from closing a socket with an unread small POST body. It does not promise a clean response to arbitrarily huge or slow hostile uploads.
2. **Expect: 100-continue:** valid, paired POST /commands with valid Content-Length and JSON media type receives `HTTP/1.1 100 Continue` *before* uploading the request body; unauthorized or malformed POST receives its final error with **no** interim 100. Unsupported expectations get JSON 400.
3. **Focus loss:** `AtlasRemoteControlHost` enables `Application.runInBackground` while active and restores the former value when disabled. This keeps `Update()` executing when Unity loses focus to Android Studio, a terminal, or screen mirroring. Explicit Editor Pause still suspends the main thread.
4. **Timeouts:** Android `AtlasApi.kt` currently uses 4s connect / 5s read. Unity queued-command waiting was **8s plus 2s**, causing Android to time out first. It is now **3.5s plus at most 0.3s** for a claimed command. If the command is still queued, it is canceled and returns 503; if already claimed but not completed, outcome is uncertain — Android must reread status and must not automatically repeat POST. Request body read and socket send timeouts are 4s each.
5. **Sanitized HTTP diagnostics:** the background TCP worker emits endpoint, status, processing stage, elapsed milliseconds, exception **type**, and `interim=100` through a bounded queue. `Update()` writes `[AtlasRemote]` entries to Unity Console. **No PIN, raw HTTP headers, body, requestId, patient data or stack trace** is included in these messages.

**Preserved unchanged:** public `GET scenarios`, protected `GET status` and `POST commands`, `protocolVersion:1`, mDNS type, pairing policy and limit, command state machine, ACK/cache semantics, anatomy and atlas architecture.

### Acceptance checklist after synchronizing this branch

- [ ] With Play Mode running and Unity unfocused, Android sends Start. Expect HTTP 200 / `accepted:true`, Canvas count **1**; inspect `[AtlasRemote] HTTP POST commands status=200` and duration.
- [ ] Android command series Start → Arrhythmia → Pause → Resume → Stop shows count **5** and no network error.
- [ ] `scripts/Test-RemoteHttp.ps1` completes without a TCP reset. It first exercises **unauthorized body-bearing POST** and requires a well-formed 401 response, then tests authenticated commands.
- [ ] With `curl.exe -v`, a POST of a small JSON body **without** `X-Atlas-Code` returns 401 JSON and closes normally (no `curl: (56)`). Use synthetic data only.
- [ ] In Unity Test Runner run the remote EditMode suite: **26 protocol cases + 5 loopback TCP cases** (including 100 Continue, early 401 body drain, UTF-8 Content-Length and safe diagnostics).
- [ ] Test mDNS discovery, public catalog, 401/429, disconnect, pairing-code rotation and stopping Play Mode. No change to v1.1 access policy should be needed.
- [ ] Verify on the actual Unity/Android build. These checks are **not claimed as already passed** by the code commit.

### How to get the repair

In the existing local `D:\Projects\Unity\MedicalAtlas63` checkout, **save any local scene/code changes first**, close Unity, then use GitHub Desktop → **Fetch origin** → **Pull origin** while on `feature/remote-control-v1.1`. Reopen the project in Unity 6000.3.28f1. No extra installer, old repository, or special shell is required. If editing a local scene, keep it under version control in your own commit.

## Follow-up transport repair (coursework stabilization)

Android 1.0.2 logs show intermittent `ProtocolException` during response body reading after HTTP 200 on both GET scenarios and POST commands. Unity logs report 200; this does not prove complete delivery. For the existing teaching demo only, send header and UTF-8 body as one byte buffer, log bodyBytes and writtenBytes (local stream write, not peer ACK), and allow up to 350 ms for the peer to close before sending FIN, within the existing 900 ms total drain budget. Added one repeated GET/POST loopback regression case (26 Core + 6 TCP cases in source). No wire format, PIN, command, or anatomy changes. Root cause not proven; compilation and tests pending. If device failures persist, prefer migration to a maintained server library instead of further custom transport work. Preserve this branch and tag the actual coursework-tested revision before starting the migration on a separate branch.
