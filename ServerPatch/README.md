# Android content updates

See [Android-Content-686.md](Android-Content-686.md) for signed packs, the optional test and restore, and Discord configuration during API deployment. The 086 API already supports the required routes.

# Authored dungeon movement 089

After 088, use [START-HERE.txt](DungeonMovement/START-HERE.txt) for the optional server update. The current client builds are Windows 0.0.90 and Android 685. The mailbox and combat portrait work independently of this server change.

# Dungeon response filter 088

See [START-HERE.txt](DungeonPrivacy/START-HERE.txt) for the separate one-time patch, deployment and tests. No editor change is required. Use Desktop 0.0.88 and Android 0.1.151 (684).

# Release Manager 1.3.0

Security checks require the GameServer SDK and access to NuGet.org. Release Manager audits the server packages after confirmation and before publishing any version or content change. An incomplete audit or an advisory of moderate severity or higher blocks the write. Existing standalone publishing scripts do not perform this check.

For graphical publishing, keep the extracted **IRLMMO-ReleaseManager-1.3.0.zip** folder on the server PC and double-click IRLMMO.ReleaseManager.exe. [START-HERE.txt](Manager/START-HERE.txt) covers setup, validation, publication, history and version changes. The same 086 installer is included. Skip the installation step if already deployed. For a new signing key, compare the displayed SHA-256 against Public-key-fingerprint.txt on the signing PC.

Use **Test download** after publishing and before raising the minimum. It checks the active signed manifest and reads the ZIP header through the local API and public URL. If both the ZIP and version routes return 404 locally, confirm the running API includes 086. Installing source alone leaves the old container running. Deploy the updated API once if needed. Routine feed publications require no restart.

To reproduce the ZIP from the repository use Build-ReleaseManager.ps1 in PowerShell 7 with the Windows .NET SDK. It runs ManagerChecks before packaging. The manager and command line share Publisher/Publishing.cs.

# Current server kit 086

Use [Windows-Updates-086.md](Windows-Updates-086.md) for signed Windows releases, the API installer and both clients’ minimum and recommended levels. The notes below describe earlier rollout stages.

# Client version policy for the separate GameServer

This patch adds API middleware, five read-only download routes and a read-only Docker mount. It does not change the database, publish a build, edit deploy/.env or restart containers. The default has no minimums. Android 676 sends no version. The 677 source includes Android-VersionHeaders.patch. Do not apply it twice. Keep strict mode off until a version-reporting Android build and an approved desktop baseline are available.

## On the server PC

1. Check your working tree and keep any existing changes backed up. Extract the archive outside the server repo. From that folder in PowerShell run the following against the standard server path. The test switch needs the server's .NET 10 SDK and runs the full server suite, including source budgets, and the API build. Stop on failure.

```powershell
.\Install-ClientVersions.ps1 -CheckOnly
.\Install-ClientVersions.ps1 -Test
```

2. Review changes to Program.cs, Startup/ClientVersions.cs and deploy/docker-compose.yml. The mount uses a sibling directory named IRLMMO.DesktopReleases. Keep it empty for the first test. It is outside the repository. Deploy during a maintenance window using your normal server procedure. The API restart disconnects existing hub sessions. Test health, staff portal, password recovery and login with no minimum set.
3. When approved builds are available, put the settings below in deploy/.env. These are examples for testing and should only be enabled when players can obtain those builds. Remove either minimum line to disable that platform during migration. Recreate the API container after each change, including rollback. A plain restart does not reread the env file.

```ini
ClientVersions__Windows=0.0.77
ClientVersions__Android=677
ClientVersions__Strict=false
```

4. On a staging instance, verify an outdated Windows build and Android build receive HTTP 403 with client_update_required during login, refresh, game and world requests, negotiation and new hub connections. Check the exact minimum and a newer version on each platform. Clients report X-IRLMMO-Platform (windows or android) and X-IRLMMO-Version (three numbers or Android versionCode). Legacy Windows HTTP requests also have a product User-Agent. In migration mode unversioned callers, including old hubs, can still get through.
5. Enable ClientVersions__Strict=true with both minimums only after rollout. Confirm missing headers now fail on /api/game, /api/world and /realtime. Shared auth still allows unidentified callers so the portal and browser recovery links remain accessible. A token alone cannot access gameplay. Requests that report a version are checked on /api/auth as well. The check prevents accidental incompatibility. Client-supplied version strings cannot prove the identity of a binary.
6. A release ships first. Raise the minimum only after the matching release can be downloaded and launched. The API uses the configured minimum independently from the signed Windows manifest. Keep them aligned. Recover from a bad floor by restoring the previous settings and recreating the API. For a broken published binary, sign a corrected build with a higher version. Never lower a floor below a data compatibility requirement.

## Desktop releases

The installer accepts the reviewed 077 or 080 module, an identical current copy or a fresh installation. Other existing module edits stop installation for review. No server action is needed for the local Windows rehearsal.

The read-only directory holds manifest.json, android.json, releases/<uppercase SHA-256>.dll and packs/<uppercase SHA-256>.irlpak. The Android endpoint /content/android/manifest.json reads android.json. The two pack endpoints /content/packs/ and /desktop/packs/ serve the same digest-named files. Android reads only an Android content manifest and IRLP data. Application updates remain with Google Play. Keep keys and loose purchased assets out of this folder. Verify that each pack is cleared for anonymous distribution before staging it. The pack route limits files to 16 MiB. Copy any referenced pack before replacing the manifest. Stage the digest-named DLL before atomically replacing the manifest, retain previous DLLs during the rollout and test the public HTTPS proxy for all staged routes. Ensure the proxy forwards both client headers on HTTP, negotiation and WebSocket upgrades. Version checking is independent of the game database. No live feed or production key was created in this pass.
