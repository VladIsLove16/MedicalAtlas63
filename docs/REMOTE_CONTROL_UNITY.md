# Medical Atlas Control — Unity LAN integration (contract v1.1)

**Date:** 2026-12-15. **Status:** implemented in Git; Unity Editor/Android integration **NOT YET EXECUTED**.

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
| `Tests/EditMode/RemoteRoomSessionTests.cs` | **26 test cases in source**; including v1.1 public catalog, protected endpoints, state transitions and idempotency |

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

**Not executed:** compilation in Unity 6000.3, the 26 new EditMode cases, actual Windows HTTP/mDNS, Android detection, WorkManager after Android process termination, shutdown/restart. These require local access to Unity and the phone. Do not call these checks passed until logs exist.

Run optional tests with Unity Editor **closed**:

```powershell
cd "D:\Projects\Unity\MedicalAtlas63"
powershell -ExecutionPolicy Bypass -File ".\scripts\Verify-RemoteControl.ps1" -ProjectPath "D:\Projects\Unity\MedicalAtlas63" -UnityExe "D:\UnityHub\6000.3.28f1\Editor\Unity.exe"
```

The verification script requires at least **26 passing** new cases and zero skipped/failed cases; logs and NUnit XML are saved in `work\verification`.

For optional independent HTTP smoke test **while Play Mode is running**:

```powershell
powershell -ExecutionPolicy Bypass -File ".\scripts\Test-RemoteHttp.ps1" -ServerIPv4 192.168.1.25 -Port 8080
```

Use the actual IP shown in Unity. It checks catalog without PIN, 401 on protected endpoints, bad PIN, Start/ACK, duplicate requestId and Stop. **Normal operation requires neither PowerShell script**; use Unity and Android UI.

## Known limitations

- Debug LAN HTTP is unencrypted; six-digit PIN is not production authentication. Isolated trusted teaching network only, no patient data. Production requires secure transport and strong identity/access control.
- IPv4 mDNS is a minimal, single-adapter responder without full Bonjour name conflict handling, IPv6 or sleep/wake recovery. On Windows UDP 5353 may be blocked by firewall or another responder. Errors must not be hidden behind manual IP mode.
- This branch introduces an isolated remote module only, not the later anatomy-content pipeline from the old experimental repository. Keep these integration paths separate until independently reviewed.
