# Aurora pack rehearsal 082

Run these commands in Windows PowerShell from the extracted server folder. This kit is for the server PC with the 081 content patch already applied. No client binaries, signing keys or purchased graphics are in the kit. The test feed serves original cyan and pink diagnostic effects. The route is anonymous. Limit network access to testers if confidentiality is needed.

## Stage

Review your GameServer working tree first. The installer recognises the exact 081 version module. It adds separate test manifest addresses to keep normal launchers on their existing feed, checks source compatibility, runs server tests, builds the API, then copies the test pack and signed manifests. It leaves the API running and minimum versions alone.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-Aurora.ps1
```

Stop on failure. An already-installed source patch can be checked again. If the tests passed, wait for an appropriate maintenance window. Rebuilding the API disconnects game sessions. Use these commands only on the server with the usual Docker Compose setup. The location stack returns you to this folder.

```powershell
Push-Location D:\IRLMMO\IRLMMO.GameServer\deploy
docker compose --env-file .env --env-file ..\..\discord-private.env up -d --build --no-deps irlmmo-api
Pop-Location
```

Once the API is healthy, check the exact bytes served by the API locally. This assumes the configured local port is 5080. A local check cannot confirm forwarding by the public HTTPS proxy.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Set-PilotFeed.ps1 -Verify
```

## Playtest

Use the dedicated Windows test launcher and the side-by-side IRLMMO Pack Test Android app on the development PC and test device. They use the usual game API. Use a test account. Windows shares local settings and may reconnect an existing session, so sign out of your regular Windows client first. The Android build uses a separate application ID and has Discord disabled. It is a debug build and does not test the Play Store upgrade flow. Android offers Download or Later after login. Try Later first. On a new login choose Download (6.63 MB). Windows loads the test pack before login. Try a training dummy and look for cyan and pink rings with white stars or bright crescent slashes. Restart to check cache reuse. Ordinary installations should continue using their current content.

## Rollback

Run from the extracted folder. Both test manifests will select built-in effects on the next check. Fully close and reopen the test apps. No API restart is needed for a manifest change.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Set-PilotFeed.ps1 -Rollback
powershell -NoProfile -ExecutionPolicy Bypass -File .\Set-PilotFeed.ps1 -Rollback -Verify
```

To repeat the pilot, run Set-PilotFeed.ps1 without switches and verify again. Do not copy test manifests to the production manifest names. Keep the kit for rollback.
