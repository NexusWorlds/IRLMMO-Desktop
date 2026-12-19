# Android content delivery

Android Alpha 0.1.153 (686) is the first build for these signed multi-pack updates. Existing Android 685 installations need the new app once through Google Play. Use your usual signed test track, or install your own development build on a test device. Application code and new resource IDs stay in the normal app pipeline. There is no change to Android minimum or recommended levels. No server install is needed on the running 086 API.

## One-time setup

1. Keep the Android content signing folder on the original Windows build PC. It is outside both repositories at `D:\_Projects\IRLMMO\.irlmmo-android-signing`. Its private key is protected with Windows DPAPI for the current user. Keep a recoverable private backup of the signing environment. Copying the protected bytes alone to another account does not restore signing access. Do not send the private key to the server. Changing the app's trusted public key requires an app update.
2. Use the matching Android public key in `IRLMMO.Android/config/android-content-public.pem`. The build includes the public verification key by default. The older staging key and Windows signing key are separate. Do not set a staging key override on normal builds.
3. On the GameServer PC, extract IRLMMO-ReleaseManager-1.1.0-Android686.zip into a new permanent folder. Open IRLMMO.ReleaseManager.exe. Skip the server installer. Choose **Android content** and select android-content-public.pem once. The SHA-256 of the public PEM in this kit is `28E8B5FDD48BB21976616C1E233B98DF983B0C9F4C19A193BB1ED6A07648FEAB`. Compare against your trusted PC before accepting.

## Test the full path

The test changes all combat effect sheets to original pink and cyan diagnostic art for every matching build. Use a test audience. Leave the two numbered ZIPs intact.

1. Select and validate 01-Aurora-686.zip. The only change is combat-vfx.irlpak, 6,624,312 bytes. Publish and choose **Test download**. It compares the active manifest with the local API and the public endpoint and reads the beginning of every listed piece. The app verifies complete files.
2. Sign in with build 686. Try Later, sign in again and accept the download. After verification, fully stop and reopen the app. A single app process keeps a consistent snapshot across audio, bitmaps, editor layouts and actors. If Android keeps the background listener open, use **Settings → Apps → IRLMMO → Force stop** for this test. No need to clear data.
3. Check combat and verify that the next login does not download the pack again. Publish 02-Restore-686.zip next. It restores the bundled packs at a higher revision. Sign in and fully restart again. An older ZIP cannot be reused after the restore.

## Normal publishing

- Double-click Prepare-Android-Update.cmd in IRLMMO.Desktop on the build PC with PowerShell 7.4+, JDK 21 and your Android build environment. It reviews source pack checksums. If the reviewed artwork or media changed, inspect the changes before typing APPROVE. That updates the indicated Android config checksums. The baseline for the original Play build stays fixed. The helper runs the pack tasks and signs the content catalog. It does not produce or upload an APK.
- Transfer only the generated Android ZIP in the newly opened folder. Select and validate it on the Android content tab. Confirm the build and changes, publish, then test the download. This replaces the active Android catalog. It leaves Windows and version settings alone. The service does not need to restart.
- Each ZIP contains all replacements relative to the original app build. A phone reuses matching installed packs. Full changed packs are split into independently hashed pieces up to 8 MiB. An interrupted transfer resumes at the last complete piece on the next accepted attempt. Restore by signing a new revision of the desired source assets. Publishing an empty change set restores bundled data.
- Use compatible replacements for the same actor, media, document and UI keys. New resource IDs, changed schemas, executable behavior and additional character catalogs require a new Play build. Test replacement content in game before wider release. Only publish assets licensed for this distribution method. Packs are signed, not encrypted. The HTTPS download paths are anonymous. Keep server-only data and editable source exports out of the feed.
- When making a new Play build, increment the Android versionCode. On the build PC run `pwsh -File .\New-AndroidContent.ps1 -RecordNewBuild` from IRLMMO.Desktop with that build's final source assets. This creates a new immutable baseline file in Android config. Keep it with the release. Do not regenerate the 686 baseline for a content-only change.

## API deployment

A future API code deployment must preserve the private Discord environment. From the GameServer deploy folder use the existing deployment process with both files.

```powershell
docker compose --env-file .env --env-file ..\..\discord-private.env up -d --no-deps --build irlmmo-api
```

Only run this for API deployments during a maintenance window. Recreating the API disconnects sessions. The publishing tool never edits environment files or restarts the API.
