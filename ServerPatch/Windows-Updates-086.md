# IRLMMO Windows releases and client versions • 086

For graphical publishing, keep the extracted **IRLMMO-ReleaseManager-1.1.1.zip** folder on the server PC and double-click IRLMMO.ReleaseManager.exe. [START-HERE.txt](Manager/START-HERE.txt) covers setup, validation, publication, history and version changes. The same 086 installer is included. Skip the installation step if already deployed. For a new signing key, compare the displayed SHA-256 against Public-key-fingerprint.txt on the signing PC.

## Current release and distribution

Use **Desktop 0.0.90** for updates and first installs. 0.0.89 was staged before the two HUD fixes. Android Alpha 0.1.152 (685) is the current reference. Game Editor 0.47.7 stays unchanged.

- **Windows** — extract IRLMMO-ServerFeed-0.0.90.zip on the server PC. In Release Manager 1.1.1 select Feed, validate and publish when ready. The signed minimum stays at 0.0.86. For a new local installation extract IRLMMO-Desktop-0.0.90.zip into an empty directory after publishing. No key change is required.
- **Server** — if Dungeon Privacy 088 is already installed, extract IRLMMO-DungeonMovement-089.zip separately, run Install-and-test.cmd, then deploy the API normally after tests pass. The movement update and the two HUD corrections can be tested independently. Existing authoring ZIPs stay private on the server.
- **Android** — run your normal signed Play release build. Check the internal test track for login, world map, pets, chat, voice and dungeon combat before raising the minimum. Keep the exact R8 mapping for each release privately. The local verification bundle was built only for testing.
- **Development** — Debug and routine unsigned builds retain readable code. Android release enables R8. Windows signed releases and Build-Desktop.ps1 -Test rename private methods using the .NET SDK. New-WindowsUpdate.ps1 checks the published DLL and keeps the version's crash lookup under artifacts/private-maps, outside both ZIPs. Keep these files with private release records. Only distribute the appropriate ZIP.
- **Play check** — the minimap shows unread mail, or ! if only unclaimed items or Gold remain. Clicking the badge describes how to collect it at Home. Watch the enemy target ring when it switches between a class pet and a player and when a cast chooses a different target.

Keep full dungeon exports on the private server. The 088 filter applies to every dungeon sent by the current Finder. Future routes must apply the same filter. Adding new player-visible fields requires coordinated server and client support.

## Historical Windows 0.0.86 handoff (superseded by 0.0.90)

The first signed release is staged locally under artifacts/Windows-0.0.86. Server installation and publication remain manual. Release Manager 1.1.1 uses the same 086 installer.

Use **Test download** after publishing and before raising the minimum. It checks the active signed manifest and reads the ZIP header through the local API and public URL. If both the ZIP and version routes return 404 locally, confirm the running API includes 086. Installing source alone leaves the old container running. Deploy the updated API once if needed. Routine feed publications require no restart.

1. On the server PC open Release Manager. Check setup and complete the one-time 086 API deployment if it is still pending. The manager only checks and installs source and runs tests.
2. Transfer windows-public.pem separately from the build PC. Under Server setup choose the public key. Compare the entire displayed SHA-256 with Public-key-fingerprint.txt on the original build PC. Confirm only if they match. Never transfer the signing folder.
3. Extract IRLMMO-ServerFeed-0.0.86.zip to its own incoming folder outside IRLMMO.DesktopReleases. In Publish & versions browse to the extracted Feed folder. Keep Windows minimum and recommended at 0.0.86. Leave Android unchanged. Validate, review and publish. The new minimum will block earlier Windows builds on covered requests.
4. Check the effective values at /content/versions.json and make sure the API proxy serves /desktop/manifest.json and /desktop/releases/<digest>.zip. The existing HTTPS endpoint is in client-settings.json. No further restart is required for ordinary policy changes.
5. Only after the feed is available, extract IRLMMO-Desktop-0.0.86.zip into a new empty directory on the Windows test PC. Run IRLMMO.Desktop.exe there and keep using this shortcut. This first installation is required even for a development build labelled 0.0.86. It needs the x64 .NET 9 Windows Desktop Runtime and existing Java prerequisites.
6. Use a later signed version for the optional and mandatory upgrade tests. Recommend latest first, test Play now from 0.0.86, then Require latest and check that skipping is no longer available. Verify launch and relaunch. Keep this initial test private pending distribution review.

The archive signature protects the update through the launcher. No new Windows Authenticode certificate was installed. Keep the first install and key transfer on trusted channels. A game client isn't a backup of the private key.

## Command-line alternative

The server PC needs Windows PowerShell 5.1 or later and the .NET 9 SDK. Build and sign on the development PC. Only a pinned public key and the release feed go to the server. This kit contains no private key, release binary or purchased media.

## One-time server setup

Extract this kit outside the GameServer checkout. From the extracted folder on the server PC run

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-ClientVersions.ps1 -CheckOnly
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-ClientVersions.ps1 -Test
```

The default target is D:\IRLMMO\IRLMMO.GameServer. The installer checks the startup hook, existing module and read-only Docker mount. The second command installs source, runs server tests and builds the API. Resolve any failure before deploying. Neither command restarts a service. Deploy the API once using the normal server process. Verify GET /content/versions.json and forwarding of /desktop/manifest.json and /desktop/releases/<digest>.zip through your HTTPS proxy. Allow a full download of around 418 MB.

The feed lives in D:\IRLMMO\IRLMMO.DesktopReleases. On the first release, transfer windows-public.pem separately from the trusted signing PC to that folder and compare its SHA-256 on both PCs. Pin this key once. A new release must never replace the key automatically. Keep signing material, the build tools and the full authoring directory off the server.

## Build PC

The signing key has already been created. Use the original Windows account on the signing PC. The builder checks the profile signing directory first, then the .irlmmo-windows-signing sibling of IRLMMO.Desktop when the profile directory is absent. Use -SigningDirectory for an explicit location. Verify the existing key pair against ReleaseTool/WindowsRelease.sha256. The Aurora keys are independent. Losing the signing key requires a new trusted baseline for all installs. Keep a protected, tested recovery plan for the account and key.

For later releases increment the Desktop project version, run Build-Desktop.ps1 -Test and then run

```powershell
.\New-WindowsUpdate.ps1
```

The builder uses the existing project and ReleaseTool restore caches. On a fresh checkout restore Client, ReleaseTool and ServerPatch/ManagerChecks first. It generates artifacts\Windows-<version> containing the two transfer ZIPs, Client, Feed, windows-public.pem and Public-key-fingerprint.txt. The first installation needs the complete keyed Client directory, the .NET 9 Windows Desktop Runtime x64 and the project's existing Java runtime prerequisites. Test that installation on a private staging server before rollout. Ordinary development builds do not trust release downloads. The first version capable of these updates is 0.0.86. Use -SignedMinimum to permanently constrain how low the server operator can set the Windows minimum for a given release. It defaults to 0.0.86.

## Publish on the server PC

Copy the generated Feed folder to D:\IRLMMO\Incoming\Feed. Run from the kit folder. The first command verifies the signature, payload and expected sizes without changing the live feed. The second publishes. The third shows the active release.

```powershell
.\Publish-Update.ps1 -Source D:\IRLMMO\Incoming\Feed -CheckOnly
.\Publish-Update.ps1 -Source D:\IRLMMO\Incoming\Feed
.\Publish-Update.ps1 -Status
```

For a restricted shell use powershell -NoProfile -ExecutionPolicy Bypass -File .\Publish-Update.ps1 followed by the same arguments. The publisher verifies the package against the trusted key, places content by hash, saves the old manifest in history, then replaces manifest.json atomically. It rejects a downgrade or different package for the same version. Keep the existing archives until rollout and recovery are complete. No automatic deletion or client distribution is performed by this kit.

## Change levels without rebuilding

These are examples. Choose versions already available to your players. You may pass these same parameters when publishing a release. With no -Source the command changes the active release policy only. You can set Windows and Android separately.

```powershell
.\Publish-Update.ps1 -Minimum 0.0.86 -Recommended 0.0.86 -CheckOnly
.\Publish-Update.ps1 -Minimum 0.0.86 -Recommended 0.0.86
.\Publish-Update.ps1 -AndroidMinimum 681 -AndroidRecommended 683
```

- A Windows client below minimum must update. Between minimum and recommended it can choose Update now or Play now. At or above recommended it goes to login. A player who updates receives the latest published version. For example after publishing 0.0.87 use -Minimum 0.0.86 -Recommended 0.0.87 for an optional update. Raise both to 0.0.87 to require it.
- The first publish defaults to the signed minimum. Later publishes preserve the prior minimum unless the signed minimum rises. Recommended defaults to the new release. The signed minimum, server minimum, recommendation and published release must be in ascending order, allowing ties.
- The server uses Android versionCode integers. It enforces the floor for reported clients and advertises recommendations via /content/versions.json and X-IRLMMO-Recommended. This release does not add a new Android prompt. Google Play still provides app updates. Verify Play availability before requiring a newer Android build.
- Publishing levels requires a signed Windows feed to be present. Existing environment minimums remain hard lower bounds. After deployment verify the effective settings at /content/versions.json. If existing ClientVersions__Windows or ClientVersions__Android is higher than the intended level, reconcile the environment configuration and recreate the API container. ClientVersions__Strict still controls unversioned gameplay connections and requires both configured environment floors. Strict mode protects against missing headers. Version claims alone cannot prove client integrity.
- The API checks for changes about once per second. New HTTP requests and hub connections use the new policy. Already open hubs are not disconnected by a policy edit. Routine changes need no service restart.
- To undo a mistaken floor, use the same command with the previous levels from history. Do not lower a floor below the signed or data compatibility requirement. For a broken release, stage a corrected higher version. A failed client startup preserves the previous installation and a required update still blocks login.
