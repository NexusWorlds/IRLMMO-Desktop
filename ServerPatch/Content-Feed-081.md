# IRLMMO content feed 081

For Geoff's separate server PC with the 077 client version policy already installed. This is a staging patch. Skip it for ordinary playtesting. It does not turn on downloads in an existing client.

Extract this archive outside the GameServer checkout. Open PowerShell in the extracted directory. Start with this read-only fit check.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-ClientVersions.ps1 -CheckOnly
```

When ready to stage, review your server working tree, then apply the source patch and run the full tests and API build.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-ClientVersions.ps1 -Test
```

Stop if a check fails. The installer accepts the original 077 module, 080, or a matching current copy. Changes to existing custom modules require review. It does not change the database, version floors or running services. The new routes only become available after your normal API deployment. Preserve the earlier 077 R2 server test fixes.

## What to check on staging

- Existing login and game requests still pass with the same minimum versions.
- With no staged files, GET /content/android/manifest.json and requests for missing digests return 404. The existing desktop URLs remain available.
- The read-only IRLMMO.DesktopReleases folder is a sibling of the server checkout. Android uses android.json. The existing Windows feed uses manifest.json. Both read packs/<uppercase SHA-256>.irlpak. Keep keys, APKs, source files and loose art out of this directory.
- Only stage approved, licensed assets. These routes are anonymous. The pack is signed through the manifest and is unencrypted. For a private rehearsal, restrict access at the staging environment boundary and use test artwork.
- Copy the pack first, then atomically replace android.json. Check HTTPS without redirects. The matching Android build must have the corresponding public key embedded. No live signing key or production feed ships with this patch.
- Confirm size disclosure, Later, download, reconnect without another transfer and a signed return to the bundled pack. Install Android application updates through Google Play.

No client or content files are included.
