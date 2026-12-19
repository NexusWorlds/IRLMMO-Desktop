# IRLMMO asset audit

**Current status** as of Android 682 and Desktop 0.0.85 is recorded in [PORT-PARITY.md](PORT-PARITY.md). The latest release scans cover bundled world, interior, crafting and interface graphics, all 12 tracks and 54 sound effects, plus the earlier animation and inventory packs. Supplier licence review remains open.

**Historical baseline.** The following findings describe Android 676 and Windows 0.0.77. See [PORT-PARITY.md](PORT-PARITY.md) for the 677 layout fix and the 678 / 0.0.78 pack pilot.

18 December 2026 · Android Alpha 0.1.143 (676) · Windows Alpha 0.0.77 · Game Editor 0.47.6 reference

## Release impact

**The Android Guild Bank is blocked in the release configuration reviewed here.** The Treasury sends a valid guild access object to the storage modal. The modal requires the Guild editor layout. In release mode the loader returns null before reading the file. The only fallback for that bank request is the message “Guild Bank layout unavailable.” followed by closing the modal. It never reaches the bank view or its transfer controls. This identifies an access issue. Nothing in this path deletes stored items. Ordinary home storage has its own fallback.

I built the current Android release bundle offline in an isolated copy. Its manifest identifies build 676. It has **20 UI documents** and omits both Combat documents plus Crafting, Guild, Inventory, Quests and Social. The saved 669 bundle omits the same seven. This does not establish which version players have installed or whether older code handled missing layouts differently.

| Bundle inspected | Entries under base/assets and base/res | UI documents | Comparison against current main assets |
|---|---:|---:|---|
| Fresh 676 | 2,852 | 20 | All main asset paths and bytes match |
| Saved 669 | 2,852 | 20 | Three files differ |
| Saved 532 | 1,979 | 0 | 649 missing and two different |

The count includes library resources. Compiled resource XML differs as expected. Source paths and loading behavior are separate checks. The following findings come from the Android 676 source in com.nexusworlds.irlmmo.

| Flow | Release behavior and evidence |
|---|---|
| Treasury bank | HomeServiceInteractionController.kt 166–181 → HomeStorageModal.kt 62–71 → GuildWindow.kt 23–30. GuildBankPages cannot open from that path. |
| Guild center and permission editing | GuildCenterModal.kt 376 and GuildHallAccess.kt 103 fall back to native controls. Bank access and changing permissions follow different branches. |
| Combat | CombatLayoutStore.kt 12–16 requires DEBUG. CombatEncounterActivity.kt 102 and 273 provide the classic root. SystemSettingsModal.kt 341 hides the playtest switch. |
| Inventory and character | InventoryUi.kt 24 returns null. InventoryModal.kt 137 and CharacterSheetModal.kt 67 use their existing classic controls. |
| Quest journal | ObjectiveJournalModal.kt 38 and ObjectiveJournalActivity.kt 26 bypass the editor view and use classic flows. |
| Crafting | HomeCraftingModal.kt 176 skips the editor recipe browser. The classic station view loads the catalogue. |
| Friends and party | SocialWindow.kt 47 blocks the editor template. SocialCenterModal.kt 76 and PartyCenterModal.kt 61 retain native views. HudActionSubmenuPopup.kt 78 uses default row styles. HomeSocialPresentationController.kt 143 gates one indoor refresh callback. Check party refresh on device. |
| Talents and abilities | Talents.editor.json ships, but TalentAbilityModal.kt 52 and 92 select classic in release. |
| NPC dialogue and shops | Npcs.editor.json ships. NpcWindow.kt 61 returns null outside debug except in AuctionHouseActivity. The ordinary conversation path uses classic views. |

These are source and build observations. We did not inspect a player's installed APK or a Play production track. A build number by itself does not identify its build variant. No live accounts, transfers or game servers were used.

## Fix order before pack conversion

1. Make Guild.editor.json available to the Android release source set and enable the validated runtime reader for release. Preserve the permission checks and keep developer-only inspection services disabled. Start with a red test for the Treasury path in a release configuration. A missing or damaged layout needs a safe recovery path.
2. Verify Treasury opening, read-only membership, deposits, withdrawals, transfers with full bags, logging and officer permissions with test accounts. Check ordinary storage and leaving the Treasury. Confirm no unintended requests on error. Do not change the server's version minimum as a workaround.
3. Move the other six intended runtime documents to the shared source set, update the six tests that hard-code debug paths, and review the gates in each runtime reader. Leave local inspection, developer shortcuts, debug GPS and logging disabled in release. Check that a release run opens the editor screens and verify behavior against debug and Windows. Only shipping the files will leave the guards in place.
4. Freeze the accepted release inventory before selecting pack entries. Continue to use raw original files in development until both readers pass validation. No assets have been repackaged or changed in this audit.

## Inventory by SHA-256

| Scope | Files | Input size |
|---|---:|---:|
| Android main assets, res and res-catalogue | 2,423 | 225.59 MiB |
| Android debug-only UI documents | 7 | 11.34 MiB |
| Conditional Discord asset notice | 1 | 18,373 bytes |
| Windows Client/Content | 2,560 | 340.46 MiB |
| Windows Release Content | 2,560 | 340.46 MiB |

Windows source and output match by relative path and hash. These are input and uncompressed content sizes, not installer or network download sizes. Android main includes resource XML. It excludes executable code, third-party library contents and the optional Discord notice. Windows Content includes six Java runtime files. Media nested in JSON already counts toward its parent file's size.

**2,342 distinct file hashes, totaling 213.21 MiB, match across Android main and Windows.** This is an upper bound for byte sharing. Some matches belong to notices or platform resources. Use a common format and versioned manifest, with platform-specific entries wherever the decoders differ.

| Group | Findings | Packaging implications |
|---|---|---|
| Artwork | Android has 946 drawable images, 8 drawable XML files and 122 aliases. Windows art has 953 entries and 1,118 mappings. | Preserve resource IDs, aliases, dynamic names, dimensions and transparent pixels. Account for direct R.drawable calls, ProjectDrawableKeys, InventoryIconResolver, TalentAbilityIconCatalog and UiCatalog. Keep Android framework resources available during startup. |
| Editor UI | 20 main documents and 7 debug documents match Windows byte-for-byte. Another 8 Windows documents come from the Editor. Windows has 542 embedded images across 21 JSON files, including 174 occurrences whose bytes also exist as separate files. | Treat the entire document as protected wherever it contains art. Preserve IDs, bindings, aliases, case and scene selection. Avoid plaintext editor JSON in distribution even when loose images are absent. |
| Characters and pets | The catalog contains 227 visual definitions, including 15 Spine rigs. Windows has 63 converted WebP-to-PNG pages and 60 animation sheets plus their index. | Android uses SharedWorldAvatarAssets, SpineView loaders and bitmap streams. The Windows Java renderer reads atlas and skeleton paths and neighboring image files. Replace those reads or supply a reader to the renderer. Preserve animation timing, skins and foot anchors. |
| Audio | 54 effect cues and 12 music tracks per client. Windows audio is 116.53 MiB, Android raw audio 37.43 MiB. | Android SoundPool uses resource IDs and GameMusicController uses a file descriptor with offset and length. Windows CueMixer reads WAV samples. WPF GameAudio opens a URI. Verify seek, looping, volume, pitch, latency and cancellation without extracting plain media to disk. |
| Combat effects | All 34 sheets have exact matches. | Reuse the sheets and preserve timing, frame counts and blend modes. Keep the generated combat presentation table compatible. |
| Dungeon maps | Five Android tile files versus four Windows entries, with duplicate Android image content. Both clients also ship seven authored dungeon files. | Preserve tile paths and published layout hashes. TestDungeonIndoorController also accepts downloaded content. AuthoredDungeonMap and DungeonMap decode embedded images at runtime. Review this delivery route separately from installation. |
| Runtime, notices and metadata | Windows currently copies the entire Content tree to both build and publish outputs. It contains Java classes, JAR files and a copied Kotlin presence source file. Four creature import reports and an avatar manifest are in both trees. | Classify executable dependencies, required notices and generated game data separately. Replace the presence source copy with a generated data table. Review metadata for runtime dependencies before exclusion. Keep developer reports out of player builds when safe. |

## Rights and distribution review

- Android's avatar and creature ASSET_NOTICE files identify purchased LayerLab characters, enemy packs 1–3, pet packs 1–4 and bosses. The original equipment extensions and orb sprites have distinct provenance. Preserve those records in both clients.
- Android docs/third-party-magusvfx-combat-assets.md describes eleven original sheets. The current combat_vfx tree has 34 files. Trace all additions against the purchase records. Check music, effects, icons, backgrounds, tiles, UI images and the login and updater artwork individually.
- Keep SPINE_RUNTIMES_LICENSE.txt and Discord notices visible as required. Check runtime redistribution terms separately from the artwork. No complete licence review or permission determination was made.
- The desktop startup screen already consumes Account.editor.json and its embedded valley and compass art. The bootstrap must be able to read approved art before login and when repairing a failed update.
- Extend the signed updater manifest to bind code and pack versions together. Validate compatibility before switching versions. Check the installed release, Android split artifacts, update payloads, temporary files, cache and logs for loose protected media. Source-only checks cannot establish this.

## Verification and limitations

The inventory checks file hashes, case collisions, media embedded in JSON by signature, named atlas pages, creature references, converted pages, aliases, art index targets, audio pairs and Desktop output drift. The source reference list is a line-level search for possible migration sites. It can include unrelated matches and miss dynamic paths. It is not a list of unused files or proof of runtime coverage. No assets were removed. We have not measured pack compression, streaming performance or extraction resistance.


### Build and test results

- Android Gradle bundleRelease succeeded offline with 57 tasks using an isolated copy after the original environment failed a write check. Existing bundles and version numbers were preserved. Native stripping, deprecated APIs and local metrics produced warnings. No APK was installed. The scan inspected all 2,852 resource and asset entries, including 66 raw audio entries and 2,287 raster image files.
- Desktop Build-Desktop.ps1 -SkipSync -Test -NoRestore passed 1,276 checks on Release. The UI report recorded 496 captures, 488 unique, 2,794 of 5,209 nodes observed across 26 documents, 36 lookup-only and 2,379 unobserved. No gate failures. NuGet could not fetch vulnerability metadata (NU1900). No screens, contracts, versions, server settings or runtime code changed.
- No automated inventory discrepancies were flagged in review.tsv. Those checks do not assess Android release eligibility. Inspect ui.tsv for omissions and review runtime conditions separately. The source search excludes SecureSessionStore.kt, tests on Windows and generated build outputs. The scope covers project content and selected build inputs. External SDK binaries, a Play-delivered install and a staged installer need separate checks.
- Reproduce from the Desktop repository with `.\Tools\AssetAudit\Audit.ps1` using Node 22.2 or later, JDK 17+ and an Android Gradle cache. Build Desktop Release first. The command reads existing Android bundles without building or replacing them. The accompanying snapshot also includes current.tsv from the temporary 676 bundle. The other two bundle inventories are in bundles.tsv. Compare version codes before using a later run.

## Release preparation and code obfuscation

Neither project currently configures an obfuscator. Keep the editor and daily development workflow readable. Establish a release-mode test baseline with developer features off. Test one small shared pack on both clients before changing the executable. Then compare that baseline against a protected release candidate before external testing.

- Android — trial R8 on a release candidate. Verify resource names used by ProjectDrawableKeys, JSON fields, SDK callbacks and native entry points. Introduce resource shrinking separately after validating dynamic resource lookups. Save mapping.txt against each exact build before another build overwrites it.
- Windows — trial conservative renaming on the application assembly. Preserve WPF bindings, serialized property names, SignalR contracts, native entry points, assembly identity, version and DesktopRelease.pem. Keep the Java renderer and third-party libraries outside that pass. Obfuscate before ReleaseTool computes the DLL hash and signs the manifest. Exercise update, login, failure recovery and a controlled crash against the final staged bytes. Archive the corresponding symbols and name map privately.
- Require readable recovered stack traces from both protected builds. Release-only failures must be reproducible on the same binary. An obfuscated app still has to read its assets. Keep asset licensing, update authenticity and server-side gameplay checks separate.

References for the proposed trial include [Android R8](https://developer.android.com/topic/performance/app-optimization/enable-app-optimization), [Android troubleshooting and mapping files](https://developer.android.com/topic/performance/app-optimization/troubleshoot-the-optimization) and [.NET JSON metadata](https://learn.microsoft.com/en-us/dotnet/standard/serialization/system-text-json/reflection-vs-source-generation).

## What remains

- **Unfinished** — Android Guild Bank access and release layout selection, asset provenance review, pack format and both readers, safe updates covering content and code, and release obfuscation. The current loose folder is unsuitable for player distribution. Existing port defects remain tracked in PORT-PARITY.md.
- **Awaiting verification** — installed Android release behavior, side-by-side screen comparisons, real signed updater rehearsal and server minimum-version integration. The server checks passed on Geoff's machine without a restart. No deployment is inferred.

## What's next

Reproduce the Guild Bank failure in a release-mode fixture, fix release loading and verify the permissions and recovery paths above. Then pilot the 34 matching combat sheets in one versioned pack and compare every decoded hash and representative animation on both clients. Test obfuscation in isolation before external distribution. Retain the Dungeon Ready landscape and combat totals work after the packaging milestone. No server patch is required for the audit.
