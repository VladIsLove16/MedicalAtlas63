# Medical Atlas Control — Watson Webserver transport, v1.1

**Date:** 2026-12-16. **Status:** source changes committed, **Unity compilation and Android integration NOT YET TESTED**. This branch is a replacement experiment, not yet approved for merging.

- Unity repository: `VladIsLove16/MedicalAtlas63`
- New branch: `feature/remote-control-library-server` (forked from `f2780b1`)
- Old independent TCP/HTTP server preserved as-is in `feature/remote-control-v1.1` (do NOT delete this branch).
- Server dependency: **Watson** NuGet **8.0.4**, netstandard2.1, with NuGet transitive dependencies. Pinned to the December 12, 2026 stable patch, rather than automatically taking an untested newer major/minor.
- Contract: `MedicalAtlasControl/develop/docs/UNITY_INTEGRATION.md` **v1.1**; JSON `protocolVersion = 1` remains.

## What changed (scope)

`Assets/Atlas/RemoteControl/Runtime/AtlasLocalHttpServer.cs` was replaced with a small **Watson Webserver adapter**. It delegates HTTP header parsing, framing, Expect/100-continue, socket lifetime and HTTP responses to Watson; it no longer instantiates `TcpListener`, reads socket bytes, or calculates HTTP Content-Length itself.

**Unchanged:** Unity-free `RemoteRoomSession`, state machine, 256-entry ACK deduplication, event names, PIN generator and PIN failure limiter, main-thread command queue, Canvas debug UI, existing custom mDNS `_medicalatlas._tcp.local.`. Anatomy assets, scenes and packages are untouched.

Watson integration is **optional until imported**: without the DLLs, the project C# source should still compile, but entering Play Mode gives a message telling you to install Watson. `ATLAS_WATSON_ENABLED` is set automatically only after successful NuGet restore.

### Wire contract preserved

| HTTP API | PIN | Behavior |
|---|---|---|
| `GET /api/v1/scenarios` | Not required; even an incorrect header is ignored | Only synthetic catalog and `roomId` |
| `GET /api/v1/status` | Required | Status, `roomId`, active scenario |
| `POST /api/v1/commands` | Required | Original `ScenarioEvent`, requestId; ACK after Unity Update accepts |

Missing/bad PIN returns JSON 401, sixth failed attempt/minute/IP is rate-limited with 429 according to existing Core. Valid requests receive JSON 200, state errors 400/404/409/503. Body is limited to 16 KiB, UTF-8. **Note:** Watson may return a framework-level HTTP 413 for a request rejected by its pre-read 16 KiB limit; this is a difference from the application's 400 `invalid_body` for JSON that reaches the route. Validate this edge case in Unity before calling protocol conformance complete.

Android needs **no source changes**: it sends standard HTTP/1.1, JSON, PIN header and reads Content-Length. Its 4s connect / 5s read timeout is respected by the Unity ACK budget (3.4s + at most 0.25s on the server after body reception). No automatic POST retry.

### One-time installation in Unity Editor (Windows)

1. Save current local changes in `MedicalAtlas63`, close Unity, use GitHub Desktop to **Fetch origin**, and check out **`feature/remote-control-library-server`**. Do not select or merge the old RemoteControl branch.
2. Open the project with **Unity 6000.3.28f1**. The project compiles with a placeholder HTTP adapter before Watson is installed.
3. Choose Unity menu **Tools → Medical Atlas → Remote Control → Install Watson Webserver 8.0.4**. The Editor downloads the official NuGet CLI from `dist.nuget.org`, restores `Watson 8.0.4` and transitive dependencies from `api.nuget.org` into `Library/AtlasWatsonNuGet`, and copies only compatible managed DLLs into `Assets/Plugins/MedicalAtlasWatson`. It enables `ATLAS_WATSON_ENABLED` for the Standalone target and recompiles.
4. **Inspect Console.** If the installer reports assembly conflicts or Unity compiler errors, do not assume compatibility. Do not use any third-party DLLs outside the official NuGet source. Review each NuGet package's license before distributing a build. The generated `Assets/Plugins/MedicalAtlasWatson/WATSON_PACKAGES.md` is a local dependency inventory.
5. The `Assets/Plugins/MedicalAtlasWatson` managed DLLs are generated **locally by the menu** and are **not included in this Git commit**. For a reproducible build later, commit the confirmed compatible DLLs **with `.meta` files and license notices**, or replace the installer with an approved embedded UPM package after validation.
6. Make a **copy** of `Assets/Atlas/Scenes/DemoStand.unity`, open it, then use **Tools → Medical Atlas → Remote Control → Create Debug Panel in Open Scene** and save the copy. Existing scenes are never edited.
7. Enter Play Mode; the Canvas should show an IPv4 and PIN. If the scene fails to start the HTTP listener, check `[AtlasRemote]` logs, Unity Console and package imports before testing Android.

**No PowerShell installer or special Git shell command is needed.** The NuGet download is a one-time Editor menu action; Internet access is needed for it.

### Tests and acceptance

**Independent .NET smoke (does NOT require Unity):** `tests/WatsonTransportSmoke` compiles the **same transport and protocol source files** against the pinned Watson 8.0.4 NuGet package, then exercises GET/POST/401/409/ACK/Expect/response JSON over loopback. GitHub Actions workflow `.github/workflows/remote-watson.yml` is configured to run it on pushes to this branch. A workflow file existing in Git is **not proof** that it ran successfully; inspect Actions status.

**Unity EditMode:** run `RemoteRoomSessionTests` (26 cases) and, **after installing Watson**, `RemoteHttpTransportTests` (6 tests). The latter exercise real loopback sockets: early 401 with a POST body, unauthorized Expect POST, authorized Expect 100-continue, public catalog vs PIN routes, repeated complete GET/POST responses, and sanitized diagnostics. These tests are written but **not run by this chat**.

The optional script `scripts/Verify-RemoteControl.ps1` requires 26 Core + 6 TCP cases after Watson installation. The existing `scripts/Test-RemoteHttp.ps1` remains available for an independent smoke test while Unity is in Play Mode. Neither is needed for normal use.

**Android acceptance:** on the **existing APK**, in the same trusted private LAN:
1. Discover the Unity room automatically through mDNS, select it; anonymous catalog GET 200.
2. Verify status/commands without code produce 401; correct PIN allows status GET.
3. Send Start → Arrhythmia → Pause → Resume → Stop. Expect **five newly accepted commands**, matching ACK requestId, no Android transport error.
4. Duplicate requestId has no side effect; incorrect state returns 409. Verify Unity Editor focus loss and Play Mode shutdown/restart.
5. Check WorkManager catalog update with Android app process ended. Confirm roomId changes after Unity restart.

**Do not merge until Unity compilation, socket tests and Android integration pass.** An HTTP 200 in Unity logs is not proof of complete response delivery; Android must successfully read/parse its JSON body.

## Limitations and security

- Isolated classroom LAN only: HTTP cleartext and six-digit PIN are not secure authentication on an untrusted network. No patient data, no port forwarding.
- The existing mDNS advertiser still uses custom UDP/DNS-SD logic. This migration changes **only HTTP** to avoid mixing two unrelated, risky changes.
- Unlike the old handcrafted server, Watson/its transitive dependencies introduce new DLLs and a licensing/update obligation. Judge the migration by actual Unity+Android tests, not by source code alone.
- Windows Editor and Windows Standalone are the initial target. Other Unity build targets need their own dependency/build validation.
