# IRLMMO Desktop

## Desktop 0.0.218 | Android Alpha 0.1.273 (806)

Android and Windows use the same folded envelope on the world radar. The compact gold badge displays the unread count up to 99+ or ! for unclaimed value. Clicking still gives directions to the Home mailbox. The in-home mailbox keeps its original artwork. This is a client-only update. See PORT-PARITY.md for the Release checks.

## Desktop 0.0.217 | Android Alpha 0.1.272 (805) | Game Editor 0.110.0 | GameServer 808

The radar sun fills from below with a night sky, crescent and stars. The mask recedes at sunrise. The indicator follows the shared light curve, including 30-second staff transitions. There is no timer. A small lamp identifies active personal light. Use Settings > General > Use lantern from bag and optionally Lantern only at night. Both clients require the lantern to be present in the latest inventory. The optional setting starts off.

Village lamps cover more streets and entrances. Window highlights use positions for 17 building sprites. Outdoor scenes can show fireflies, morning mist and seasonal snow. The overworld water layer has a moonlit ripple pattern. Game Sounds and Master Volume control the short bird and cricket cues. Snow suppresses wildlife and reduces mist. Existing furniture keeps its original intensity unless a night value is set. Furniture & Decorations offers independent sliders and a night preview.

GameServer 808 adds map schedules and forwards custom light settings to both clients. In the Map Editor select an NPC, enemy or harvest node and choose Active hours. Always is the default. Place one NPC twice with separate Day and Night routes if needed. Members of an encounter share a schedule. Scheduled placements must leave movement clear. Outdoor ambience is optional on authored maps. Schedules use the world clock, switching at the midpoint of dawn and dusk, even on fixed-light maps. Combat in progress is allowed to finish. Inactive targets remain separate from defeat credit and harvest timers. Existing maps have no new restrictions.

The Windows Release and editor were updated locally. Deploy the 808 package over 807 on the separate GameServer PC before publishing scheduled maps. See PORT-PARITY.md for checks and remaining live verification.

## Desktop 0.0.216 | Android Alpha 0.1.271 (804) | Game Editor 0.109.3 | GameServer 807

Verified staff can select their character, choose Admin and use one clock button. It reads Start Night in daylight or Start Day at night. GameServer 807 broadcasts a 30-second transition, then continues from minute 85 or 10 of the normal two-hour cycle. During natural twilight, the command targets the opposite side of the midpoint and starts from the current brightness. While a staff transition is active, reopening Admin shows a disabled Changing sky action. A stale or simultaneous request gets the current clock without another change.

Install GameServer 807 over 806 on the separate GameServer PC and use updated clients. Updated clients read the saved clock when connecting or reconnecting, listen for WorldSkyChanged and refresh on the social schedule. Older clients continue following UTC. Fixed lighting, indoor influence, Brighter nights and gameplay timers are unchanged.

See PORT-PARITY.md for verification and remaining live checks.

## Desktop 0.0.215 | Android Alpha 0.1.270 (803) | Game Editor 0.109.2

In Map Editor, select a prop or tile and open its light settings under Selection. Choose Candlelight only to add a flickering glow to existing artwork. For an existing light, change Light flicker directly to retain colour, radius, intensity and position. Steady, Pulse, Candle, Torch and Hearth control the brightness pattern. Flame animation independently adds None, Flame or Hearth. None leaves the original sprite and any atlas animation intact.

The optional flicker field overrides glow timing. Motion still carries the overlay and a compatible fallback for older clients. Maps saved before this release keep the original pulse for Flame, Hearth and Pulse. No server update or draft migration is required.

Game Editor tested all 15 combinations and reopened the scratch map. The Android debug build passed 18 targeted tests. See PORT-PARITY.md for Windows verification and outstanding live checks.

## Desktop 0.0.214 | Android Alpha 0.1.269 (802) | Game Editor 0.109.1

Dawn and dusk fade directly between daylight and blue moonlight. Default outdoor night brightness drops from 66% to 45%. The editor allows night values down to 25%. Explicit map settings still take priority. Interiors keep 35% of the outdoor change. Brighter nights, local fire and lamp colours, and the 120-minute cycle remain available as before. This patch requires no server changes.

Build-Desktop.ps1 -Test -SkipSync passed all 1,866 tests on the regular protected Release output using the previously synced content. The UI audit checked 36 documents and 736 captures with zero gate failures. Android passed 16 targeted tests and the debug APK signature and metadata checks. Editor SceneCheck --lighting passed export, reload, duplicate light, animation and identical midpoint dawn and dusk captures. Reviewed the Frostlight Forest day, twilight and night comparison before adding test lights.

See PORT-PARITY.md for live checks and outstanding work.

## Desktop 0.0.213 | Android Alpha 0.1.268 (801) | Game Editor 0.109.0

The world now follows a two-hour cycle using the server HTTP date with a UTC fallback. Sunrise runs for ten minutes from each even UTC hour, daylight for 65, sunset for ten and night for 35. Settings → General includes brighter nights, reduced lamp intensity, steady light and a bag lantern switch. Street lamps use the existing south-facing lamp artwork. Housing yards follow the outdoor cycle. Interiors apply 35% of the change. Existing furniture keeps its original glow settings.

Map Editor → Map Info → Day and night controls outdoor, indoor or fixed lighting. Select a prop or tile in Selection to add a light. Preview dawn, day, dusk or night, scrub the slider, play an accelerated cycle or show light guides. Flame and Hearth animate the visible fire and Pulse varies the glow. Existing Frostlight lamps and the looping flame atlas have defaults. The lighter blue editor surfaces are separate from the in-game theme.

### Verification

Build-Desktop.ps1 -Test ran against the regular protected Release output after content sync. All 1,862 checks passed. UI-AUDIT.html reported zero gate failures across 736 captures, with 3,268 of 5,695 nodes observed, 33 lookup-only, 2,394 unobserved and 16 generated occurrences. Reviewed the General controls, village and procedural dungeon fixtures. The initial audit identified new drawing primitives and two settings captures with four additional switches. Their reviewed expectations now include all seven switches, and the settings fixture toggles the lighting controls. The local pack preview left the production baseline unchanged.

Android debug 801 passed 15 targeted tests. Checked the APK version, signature and procedural floor method. Editor Release, SceneCheck --lighting and --website-theme passed. Exported and reloaded a scratch Frostlight Forest, checked duplicate prop settings, inspected day and night rendering and verified that the animated frame changes. Opened a copy of the existing workspace for editor previews. Fixed hard-to-read inspector text identified in those previews.

### What remains

**Unfinished** — Furniture uses its original per-item brightness and has no separate day and night sliders. Map sources support both values. Lamps use gradual radial pools without wall shadows. The light from a carried lantern is local and follows confirmed inventory updates. Rendered buildings use a general warm glow without individual window masks. Previously deferred Discord messages, updater and achievements work remain separate.

**Awaiting verification** — Compare Android and Windows together through dusk, verify physical phone readability and performance, and confirm published lighting in multiplayer. The separate server has not been changed. The 806 package passed installer preflight on 805 files and an 806 rerun. Its migration compiled against the server definition. A SQLite fixture checked ingredient references, one output and unlock eligibility. PostgreSQL, full server builds, the live recipe, and previous Discord voice follow-ups remain unverified.

### What's next

On the GameServer PC, back up the database and use Install-Lantern806.ps1 for the 805 to 806 upgrade. Check the level 45 Blacksmithing home anvil recipe using one Graveiron Lantern Frame, one Brocade Lantern Wick and one Astral Herbal Extract. The extract is consumed at craft time. Test the lantern in the bag and storage, then compare an exported night scene on both devices. The lighting cycle works independently of this server upgrade. Resume the existing achievements and updater roadmap after the live checks.

## Desktop 0.0.212 | Android Alpha 0.1.267 (800) | Game Editor 0.108.0

The standard UI uses a navy gradient, gold trim and gold primary actions. The gradient follows the reference image with its highlight about a third of the way down. Cards, text fields and secondary actions use lighter or darker shades for separation. Existing art, map backgrounds, custom colors outside the stock palette, health bars, item quality, danger and selection states keep their own colors. This is a rendering change. Existing layouts and saved drafts do not need a migration or re-export.

Also included from Windows 0.0.211 and Android 799, Social changes Join Voice to Leave Voice directly below Party. The option requires a linked Discord account and membership in the selected character's party. A nearby call still offers Join with a switch confirmation. Leaving a party call keeps the party intact. Voice controls and individual levels remain in Party.

### Verification

Android passed 151 targeted tests with no skips. Checked the APK version and signing certificate. Windows ran Build-Desktop.ps1 -Test on the regular Release output after content sync. All 1,854 checks passed, plus the separate launcher and bundle check. The NuGet advisory feed was unavailable. In the first leave fixture, WPF had not laid out the reopened popup. The test now updates layout before walking the visual tree. The new finder-party-voice-leave expectation uses the same seven existing Social rows as Join. No previous checks or production baselines were removed.

Reviewed sign-in, character selection, inventory, Social, Join, Leave, voice levels, chat, General, Discord, radial menus, guild bank, Auction House, achievements and combat results. Review caught older chat controls and the separate auction and combat result palette. UI-AUDIT reports zero gate failures in 736 captures, 3,263 observed nodes of 5,690, 33 lookup-only and 2,394 unobserved. There are still 16 generated occurrences in NPC, equipment comparison, Discord and Merrick fixtures. Fixture coverage does not prove every visual state.

Editor Release and SceneCheck --website-theme passed. The editor opened 16 sheet collections and rendered the NPC workspace, native fields, Wanted Board, Progress, Achievements, Fine placement and Auction browse. Registered two missing scene names after the initial Progress preview failed. Verified a scratch copy of the current draft offline, then checked that the original draft hash was unchanged. No GameServer install or publication.

### What remains

**Unfinished** - Discord messages remain deferred. Existing updater, achievements and phone layout follow-ups carry forward. System-owned dialogs and original artwork are outside the theme.

**Awaiting verification** - Compare a real phone with Windows for compact layouts, selected controls, dim overlays and uncommon states. Confirm two-way voice, remote names, volume levels and nameplate alignment in real calls.

### What's next

Use Social on a linked phone and PC in the same party. Check Join, exchange speech both ways, verify roster and volume, then Leave and rejoin without dropping party membership. Check nearby switching and compare Auction browse and the combat result on both devices. Continue the achievements and updater checks next.

## Desktop 0.0.210 | Android Alpha 0.1.265 (798)

With Discord linked and the selected character in a party, Social now offers Join Voice below Party in the world and indoors. Joining still requires the normal voice confirmation. The shortcut disappears while in party voice. A nearby caller must confirm switching calls. Party > Voice retains mute, deafen, per-player levels and leave.

On Android the local speaker follows the visible right edge of the nameplate through turns, text width and guild lines. A hidden local name uses the earlier bubble-safe fallback. Desktop avatar drawing is unchanged. Both clients have new patch notes.

### Verification

Android passed 89 tests across 11 suites, including player and assistant membership, normal and mirrored labels, hidden-name fallback geometry, chat and menu order. Verified debug signer continuity with 797. No device or live Discord session was used.

After the normal content sync, Build-Desktop.ps1 -Test -SkipSync -NoRestore passed on the regular Release output. The launcher target passed the offline login and bundle check. All 1,851 checks passed. The 735 captures included the seven-row menu and confirmation with both buttons. Verified the gold speaker below Party, the unchanged last Festival row, absence without membership or link, guest and assistant exclusions, cancellation, stale party and duplicate join guards. The initial source audit flagged the previously unused seventh shortcut. Added the three verified bindings for shortcut6 and its image and title, plus the new scene checks and ui667 prompt requirements. Fixed a WPF button type ambiguity in the new fixture. No existing expectations changed.

UI-AUDIT.html reported zero gate failures, all seven native Image and TextBlock pairs and the two prompt bodies. The wider client retains 33 lookup-only and 2,394 unobserved nodes and 16 generated occurrences in NPC, gear comparison, Discord and Merrick. No missing or generated shortcut nodes. NuGet advisory information was unavailable (NU1900). The local pack preview left production unchanged.

### What remains

**Unfinished** - Discord messages remain deferred. Existing updater, achievement and phone layout follow-ups carry forward.

**Awaiting verification** - Compare both clients with real linked players. On Android turn with a short and long name, guild tag, speech bubble and hidden name. Verify in the overworld, homes, dungeons and shared rooms.

### What's next

Join through Social with one Android and one Windows player. Check that both see each other and can repeat a phrase in each direction using push-to-talk and voice activation. Retest switching from nearby voice and leaving the party. No server install, editor update or publication is needed. Then resume the outstanding achievement and updater checks.

## Desktop 0.0.209 | Android Alpha 0.1.264 (797)

Both clients start muted and deafened, then reconcile Discord's client-wide settings with per-call mute, deafen, push-to-talk and voice activation. PTT release closes the microphone while keeping incoming sound on. Joining a room still requires consent. Verification, blocks, leaving, microphone permission and foreground checks remain in effect. The Discord SDK is unchanged.

Party > Voice distinguishes "Only you in voice", "Waiting for Discord" and confirmed callers. The count excludes you. Names and volume controls require a server-approved identity in the actual Discord call. An unknown caller pauses both directions. A gold speaker shows participation, green waves show activity, red shows your mute and grey shows your deafen. A personal volume mute hides the other speaker and retains the control to restore volume. No voice samples, tokens or identities are logged. A solo meter indicates microphone input only.

### Verification

Android passed 57 tests across six suites. The new debug APK matches build 796's signer and includes the Discord bridge and SDK for all four ABIs. An offline mock exercised the native audio logic across 128 flag combinations and checked unknown arrivals, PTT release, re-verification, override recovery and blocks. The first Gradle attempt could not download a JDK. Using the installed JetBrains JDK 21 resolved it. Deprecation warnings and unstripped native libraries remain.

The regular Launch-Desktop.cmd now starts 0.0.209 from Client/bin/Release/net9.0-windows. After the running client closed, the normal Release build passed Build-Desktop.ps1 -Test -SkipSync -NoRestore using the previously synced Android content. Verified the launcher target, EXE and DLL versions, content packs and offline login startup. The earlier separate build is optional. NuGet advisory data was unavailable (NU1900).

All 1,849 Windows checks passed. UI-AUDIT.html recorded 733 captures and zero gate failures. Reviewed Party entry, waiting, two verified volume rows, one personal mute, deafen, verification, block, avatar speakers and Tavern entry. The Tavern fixture injects a sample speaking icon for illustration. The new voice-waiting contract requires the existing partyVoice collection, native voiceStateBody and talk controls and the shared actions while peer rows are absent. No existing requirement was removed. The audit still reports 33 lookup-only and 2,397 unobserved nodes across the client and 16 generated occurrences in NPC, gear comparison, Discord and Merrick. No missing voice bindings or new generated IDs were found.

### What remains

**Unfinished** - Discord direct messages remain deferred. Earlier updater, achievement and phone layout follow-ups are unchanged. No server patch, editor export or publication is part of this pass.

**Awaiting verification** - Two physical devices, distinct linked accounts, microphone denial and retry, actual audio in both directions, foreground changes, PTT release, mute, deafen, block, reconnect, reversed join order and device routing. Visual parity still needs side-by-side verification.

### What's next

Start with Party Voice on both devices. Wait for each name and volume control. Press PTT again after verification and exchange a different short phrase in each direction. Repeat with activation, then in the same Guild Hall and Tavern floor within 3 m, at 12 m and after a door change. If either roster stalls, compare the two status messages before changing the server. Keep installation on Geoff's server PC. Resume the existing achievement and updater checks after the voice test.

## Desktop 0.0.208 | Android Alpha 0.1.263 (796)

The Windows client now renders every CheckBox with the General switch template. Click the row or focus it and press Space. Chat channel colors and Only actions remain separate. Quest tracking uses the existing square target and screen reader label beside each title. Privacy keeps edits in the draft until Save. Compact spacing keeps the switches and Save visible in the standard preview, with scrolling available in smaller windows. Login retains Windows credential storage and world buffs still wait for the server. Both clients include new patch notes.

Android reserves system bar and camera cutout space outside popup layouts, subtracting any protection already provided by the parent. Character and bag layouts use the overlay dimensions, and quests, crafting and talents can use the host size while opening. Chat adds only the remaining keyboard height. NPC pages and the movable dungeon queue and release panels also respect the insets. The map stays edge to edge.

### Verification

Windows shared UI sync and Build-Desktop.ps1 -SkipSync -Test -NoRestore passed on the normal Release output with 1,843 tests and 732 captures. Chat-filter-only and privacy-draft retain their respective parent IDs and renderer kinds. The contract checks switch counts and the audit checks the track, thumb and checked position on every captured CheckBox. Reviewed login, buffs, chat, tracking and Settings captures. In the first preview the taller Privacy rows pushed Save out of sight. The final preview shows both switches and Save together. No earlier check was removed.

UI-AUDIT.html reported no failures or missing lookups. Verified the seven native creation sites, the three General roles, questTrack0–2, ui305, ui1152Body and ui1072Body. The wider client still has 33 lookup-only and 2,397 unobserved nodes, plus 16 generated occurrences in NPC, gear comparison, Discord and Merrick. The local pack preview left the production baseline unchanged.

Android assembled the debug APK from a temporary project copy because Gradle could not write in the original configuration. Input checks matched all 17 changed Android files. The existing debug certificate matched build 795. A first test run found the fixed-height story popup rising outside short landscape screens and a system toast in DiscordFriends. Oversized cards now fit the available viewport with their controls and that notice uses the in-game message. The final run passed all 76 selected tests in 12 suites, including the patch history, character sheet, overlay lifecycle, story buttons, Discord, quests and chat. The Android build reported deprecations and packaged native libraries without stripping symbols. No physical phone was connected.

### What remains

**Unfinished** — No known blocker for these changes. Unresolved achievement, Discord and updater work from 0.0.206–207 stays separate. This update does not publish content.

**Awaiting verification** — On a Pixel 9 compare the sheet, bag, chat keyboard, NPC windows and nested prompts in the world and in a home or dungeon. Test both gesture and three-button navigation. Physical input, accessibility and Windows scaling still need device checks. Previous two-player checks remain open.

### What's next

Start with the character sheet in a home, then repeat on the map. The name and close button should sit below the camera, with one inset and a reachable bottom row. On Windows, verify switching chat channels, saving Privacy and tracking a quest at the preferred display scale. Next verify the five staged achievement goals and linked rewards. No new server install, editor update or export is required. GameServer 803 remains the baseline for public nameplate checks.

## Desktop 0.0.207 | Settings and scrolling

Reference builds are Android Alpha 0.1.262 (795), Game Editor 0.107.1 and GameServer 803. This patch updates the regular Windows Release build and its in-game patch notes. Android, the editor and the server are unchanged. No new installation on the server, content export or live publish is required.

In Settings → General, click anywhere on a nameplate row or focus it and press Space. The three switches use the Android row colors, border, label and spacing, with a teal thumb at the right for on and a light thumb at the left for off. The two public switches dim during synchronization. The local switch stays available. No preferences are reset.

Scrollable game panels now hide their bars. Scroll with the wheel or trackpad. Native scrolling and focus behavior remain in place, including chat follow, multiline input, independent standings and nested trade lists. Standings use the released width. No settings or controls were added for scrolling.

### Verification

Synced shared UI and ran the normal Release build with -Test. All 1,828 tests passed. The visual tree check found no visible scrollbars in 730 captures across 722 fixture names. A wheel event over a switch moved General, and its last row was reachable. The existing two-list check confirmed independent scrolling in standings. Reviewed the rendered on, off and pending rows against the supplied screenshot, plus login, quests, chat, trade, Privacy, Sounds, guild bank, standings, loot and other representative captures.

UiContract adds nameplate-sync using the existing General subtree so the pending state must retain all three switches and explanation. No baseline was relaxed. UI-AUDIT.html reported zero failures. All five nameplate roles appeared, with the WPF CheckBox retained for keyboard input. Across the wider client 3,260 nodes were observed, 33 were lookup-only and 2,397 were unobserved. The 16 generated occurrences were in NPC, gear comparison, Discord and Merrick. These counts leave coverage gaps outside the tested states. An initial source check rejected a layout element in the switch template and passed after changing the layout. NuGet could not fetch vulnerability data (NU1900). Pack verification passed and the production baseline was unchanged.

### What remains

**Unfinished** — No known implementation issue for this change. The earlier achievement, Discord review and updater items in the 0.0.206 report remain open.

**Awaiting verification** — Physical trackpad and keyboard use at different Windows display scales, direct comparison with a running phone, and the two-client nameplate and character sheet checks from 0.0.206. No live session was used.

### What's next

First, scroll from the switches to the bottom of General and back at your usual display scale. Check independent scrolling inside trade and standings. With 803 running on the separate server, compare title and guild tag visibility on a second client after one refresh. Then verify the five staged achievement goals and linked rewards before moving to content.

## Nameplates and Character | Windows 0.0.206 • Android Alpha 0.1.262 (795) • Game Editor 0.107.1 • GameServer 803

Settings → General → My nameplate has three immediate switches, all initially on. **Show my name** controls your own overhead label on that device for this adventurer. Name visibility to others, the HUD and the sheet are unchanged. **Show my title** and **Show my guild tag** apply to the wearer everywhere on updated clients. These flags do not remove a selected title or guild membership. The name and optional gold [Tag] share line one, with the selected earned title below if present. Empty pieces take no space.

The world and home/instance renderers use authenticated batches of up to 128 character IDs, with a refresh after roughly 15 seconds for other players. The server derives public decorations from guild membership and earned title selection. The client sends no locations or display text. If a sync fails, the game keeps the name and any last confirmed values and offers retry in General. This controls overhead display only. Older clients may still render their existing guild tag field.

Avatar & Gear moves the name to the header and keeps the title picker, class, XP and Appearance studio. The five rows place rings between Head and Neck, Face opposite Legs, and both hands between Feet and Pet. Android retains swipe navigation. Windows retains arrows and the movable window. The stage grows with available height and scrolls on short screens. Editor 0.107.1 previews the sample name, square tiles and cropped scene. No achievement draft changes or content publish are required for this patch. Both in-game histories were updated.

### Installation and verification

On the GameServer PC, extract IRLMMO-Nameplates-Server-803.zip into a fresh patch folder and run the following from that folder with 802 installed.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-Nameplates.ps1 -Apply -RebuildApi
```

The installer previews without flags. It verifies sources, records backups, registers one new table, builds the API and portal, runs targeted .NET tests and checks readiness after the requested Compose rebuild. The disposable 802 preview and deliberate build-failure rollback passed. The local .NET 9 harness checked request validation, owner-only changes and public response shape with simulated data. No live deployment occurred.

The signed Android debug APK passed 62 targeted tests and matches the 794 signing certificate. The editor and SceneCheck built in Release. Settings and save/reopen preview checks covered 320 × 640, 412 × 892, 800 × 1280 and 640 × 320. The normal Windows Release passed 1,827 checks and the UI audit with 729 captures. NuGet could not retrieve online vulnerability metadata. The local pack preview left the production baseline unchanged.

### What remains

**Unfinished** — No outstanding implementation blocker for the requested displays. Prior achievement content reachability, pin storage and offline recipient limitations, Discord review and updater work remain separate. Five previously deferred goals were staged after the Pass 3 report. This patch does not publish them.

**Awaiting verification** — Check the 803 PostgreSQL migration and two real clients. Compare Android on-device font scaling, facing, overlapping followers, chat and voice with the Windows world, homes, Tavern, guild hall and zoomed dungeon. Confirm a reconnect and a character switch preserve the right preferences. Earlier live achievement, Discord and distribution checks still apply.

### What's next

Geoff installs 803 on the separate server. With a titled guild member and a second player, hide the local name, then toggle title and tag independently. The observer should always see the name and should see only the chosen decorations within one refresh. Verify a ring, Face and both hands open the right item on both clients. The next content check is reachability of the five staged achievement goals and their linked rewards before the planned content work.

## Achievements Pass 3 | Windows 0.0.205 • Android Alpha 0.1.261 (794) • Game Editor 0.107.0 • GameServer 802

The standard catalogue now has 60 definitions. Ten new goals are enabled and five are available in the editor for later activation. Players still use Achievements, the tracker and Character Sheet. Opening a category shows the most advanced unfinished goal first, matching the Next preview. Finished goals follow the unfinished ones. Goals with multiple parts show a percent. A count of 1,000 enemies remains a count.

| Group | New enabled goals |
|---|---|
| Dungeons & Raids | Into the Depths, Return to the Depths, Everyone Comes Home |
| Social & Guilds | Better Together, A Reliable Ally (Stalwart Ally title) |
| Exploration | Off the Beaten Path |
| Quests & Stories | Dear Diary, Local Legend (Local Legend title) |
| Homes & Villages | Making It Home, Good Neighbour |

The server records ten additional counters. Dungeon and area records start with Server 802. Eligible finder clears require a combat contribution in a victory. Two humans must contribute to a shared victory for cooperative credit. Damage, healing, protection and support qualify. Hired allies cannot provide the second human. A downed player or hired ally prevents flawless credit even following revival. The character must be present for every fight from the start. Finder seasonal stages qualify. Standalone editor previews are excluded. Chests count per map and placement, event phases per rewarded occurrence, and journal pages per permanent map and page. Retained historical records for these activities and personal home actions can count. Titles use the existing Character Sheet selector. No new mail or currency payouts.

### Server handoff

Geoff installs 802 over 801 on the separate GameServer PC. Extract the patch, then run `powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-Achievements.ps1 -Apply -RebuildApi`. The installer checks versions, backs up sources, registers WorldActivityMigration, runs the real server builds and focused tests and verifies API readiness. The migration checks the ten definitions and five database triggers. The defaults need no publish. Install 802 before publishing new editor rules. No live deployment or distribution was performed here.

### Verification

Both client patch histories have matching entries. The Android build succeeded after staging the existing debug key in a writable temporary directory. All 48 targeted tests passed and the APK signature matches 793. The normal Desktop Release passed 1,818 tests and 727 captures. NuGet vulnerability data was unavailable (NU1900). The Game Editor Release passed scratch draft save, reopen, export and validation. Game Editor and Android have matching Progress.editor.json. A .NET 9 harness with simulated storage tested the actual rules and activity helpers including repeat clears, late arrivals, solo and co-op participation, downing, titles and scope. The extracted installer passed a source preview and a forced build failure restored the fixture. PostgreSQL and a full .NET 10 server checkout were unavailable on this PC.

### What remains

**Unfinished** — A Change of Scenery and Dungeon Delver await three confirmed reachable dungeon maps. Look Closer needs ten chest placements, Right Place, Right Time needs recurring adventure events, and Trailblazer needs both. The saved map draft has three adventure chests and no configured event sites. Keep these five off until the content is reachable or thresholds are revised. The Pass 2 limitations around stored pins and offline recipient totals, and earlier Discord and updater work, remain open.

**Awaiting verification** — Check the live migration, retained records, concurrent clears, reconnects and title ownership on two clients. Confirm access to all three distinct adventure areas in the current seasonal rotation. The prior mobile large-font and keyboard checks, two-device chat and voice, portal review and distribution checks remain open.

### What's next

After 802 is installed, clear a finder dungeon with only AI and refresh twice. Check that one clear and zero cooperative clears are recorded. Repeat with a second contributing human and verify one cooperative clear on both clients. Check a downing and revival, a returning guest, a reset chest and a second character. The next achievement work is to confirm published map coverage, then enable the staged goals in dependency order and verify the linked titles on Android and Windows.

## Achievements Pass 2 | Windows 0.0.204 • Android Alpha 0.1.260 (793) • Game Editor 0.106.0 • GameServer 801

The standard catalogue grows from 26 to 45 definitions, including the annual template. Four goals depend on other achievements. Five more titles can be earned. Choose **Linked goals** or **With rewards** to narrow the list, or search for a prize. Open Seasoned Adventurer to see how many of its four goals you still need. Select an unfinished goal to inspect or track it. Back restores the parent and its place. The existing Character Sheet handles titles and Mail handles all gold and items.

Battle Tested awards three healing potions, Always Happy to Help awards 100 gold and From Field to Forge awards five Copper Ingots. Earlier progress counts toward achievement completion and new titles. By default these three prizes require an incomplete first evaluation, then completion. Editing the reward does not resend it. A stored decision per scope, owner and achievement records payment or historical exclusion. An account prize goes to the character who earns it.

In Game Editor → Achievements, use Requirements for all, any or a specific number of completed goals. Prerequisites gate eligibility. The Rewards tab offers a title, gold and a single item stack. Gold or an item shows optional subject and multiline message fields with a preview. Blank fields keep the default wording. The first-sync option includes qualifying historical progress on a goal's first evaluation. Review changes before using the existing world publishing workflow. The offline review lists affected definitions and cannot count live recipients.

### Server handoff

Geoff installs Server 801 over 800 on the separate GameServer PC. From the extracted folder run `powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-Achievements.ps1 -Apply -RebuildApi`. The installer checks sources, registers LinkedAwardsMigration, backs up changes, runs the server builds and focused tests, rebuilds the API and portal and verifies build 801. Install before publishing new rules or mail wording. The standard expansion needs no editor publish. Server 800 still supports the earlier achievement book and tracking.

### Verification

Both patch histories have matching new entries. Android passed 47 focused tests and the signed debug APK passed signature and version checks. The Windows Release run passed all 1,817 tests and produced 726 captures. NuGet vulnerability metadata was unavailable (NU1900). The local preview pack passed, with the production baseline unchanged. The editor Release build and scratch draft tests verified the linked quota, invalid relationships, mail validation, preview, save, reopen and JSON export. A local .NET 9 harness used the server rules, synchronization, attachment creation and response filter with simulated storage. It verified historical suppression, later payment, replay protection, title unlock, hidden data and a customized letter from the scratch export. The extracted installer passed preview and restored all files after a deliberately failed fixture build. No live server, client distribution or player data was changed.

### What remains

**Unfinished** — Additional activity counters and their content are for Pass 3. Completed pins remain hidden until the next tracking edit removes them from storage. Offline review lacks live recipient totals. Earlier Discord, game and updater gaps remain listed in the Discord Pass 6 report.

**Awaiting verification** — The full .NET server build, database migration and real mail claim require the GameServer PC. Check simultaneous requests, account and character isolation, title display in chat, tracking replacement, pin cleanup and reconnection, a second device, mobile keyboard and large fonts. Live distribution, two-device Discord calls and portal review remain open.

### What's next

After Geoff installs 801, open Achievements on a fresh character before qualifying for a prize. Track a missing requirement of From Field to Forge on Android. Reopen it on Windows, finish both goals and check for exactly one message containing five Copper Ingots across refreshes. Compare with an established qualifying character and test edited wording on a test release. Then start Pass 3 by auditing new activity counters against server events, adding once-only recording and porting the corresponding goals to Android first and Windows second.

## Achievements Pass 1 | Windows 0.0.203 • Android Alpha 0.1.259 (792) • GameServer 800

Open Achievements to browse categories and see the next goal, or search for a name, requirement or title. The scope switch is shared by Goals and Statistics. Choose Filter to see progress, the final 25%, earned or unearned goals and title rewards. Journal contains the Adventure Journal and a direct route to the Event Journal. Unrevealed achievements stay out of search and category totals.

Select a goal and choose Track. Three slots are available per character across both scopes. A fourth choice lets you replace an existing goal directly. The compact list and the star rows below quests open the exact achievement. Quest slots are unchanged. Completed goals disappear from tracking. Unlock notices also open the matching achievement. Acknowledgement stays independent of payment.

In Character Sheet → Avatar & Gear, choose the line below the name. Pick a title to wear it or select No title. The game shows the source achievement where available. Earned details can equip a title directly. New unlocks leave the current selection alone. Titles use existing chat ownership and selection records. This pass preserves all 26 definitions and reward rules. It does not introduce world nameplates, title backfills, additional prizes or new achievements.

### Server handoff

Geoff installs the supplied Server 800 archive over 799 on the separate GameServer PC. In the extracted directory run `powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-Achievements.ps1 -Apply -RebuildApi`. Omitting both switches previews the changes. The installer checks existing sources, adds the migration and snapshot filter without replacing journal handling, runs the real server builds and focused tests, then deploys the API and admin service when requested. No editor catalogue publication is necessary. Older servers still allow browsing but cannot save tracking or title choices through the new UI.

### Verification

Both histories gained a matching player-facing entry. Reviewed the protected Windows Release output and captures for the identity card, search, filters, pinned shortcut, tracker, category progress, goal details, both equipped and available title states, picker, pre-800 guidance, statistics and journal. Build-Desktop.ps1 -Test passed 1,814 checks after Sync-Content.ps1. In UI-AUDIT.html all 44 nodes under awardBook were observed, including the search control, as was sheetHonor. The audit recorded 723 captures and 3,250 observed nodes. Elsewhere 2,398 nodes remain unobserved, 33 are lookup only and 16 generated occurrences need broader coverage. The achievement captures added no generated IDs. NuGet vulnerability metadata was unavailable during build. The local Windows content preview left the production baseline unchanged.

Android debug APK signature and version were checked. All 46 focused tests passed after resolving a heading ID collision and preserving the first-page swipe layout. A broader run also included the old time-played suite. Four time checks passed and its auth source fingerprint assertion failed. The guarded authentication files are unchanged in Git and the old baseline was left intact. No physical Android run or live server calls.

Server policy and handler tests used .NET 9 with local stand-ins for the database and service, including cross-character rejection, stale revisions, cap and replacement, secret and completed exclusions, title ownership, clearing and journal preservation. Windows PowerShell 5.1 verified the archive against a staged 799 build, the journal-aware lifetime route and the migration runner. An intentional build failure in a disposable fixture verified source rollback. The real .NET 10 project, PostgreSQL and Docker verification remain on Geoff’s server.

### What remains

**Unfinished** — General linked goals, authoring and historical reward controls, new activity counters and expansion content are planned for Passes 2 and 3. Title previews use the catalogue’s existing description suffix. A completed pin is hidden immediately and cleaned from storage on the next tracking edit. The earlier Discord, game and updater limitations remain in the Pass 6 report below.

**Implemented and awaiting verification** — Check a real update from 799, large Android fonts and scroll behavior, mobile keyboard, both device sizes, two characters, cross-device tracking and chat display. Confirm the existing festival titles are available to their owners. Check live distribution separately. Prior two-device voice and Discord review checks remain open.

### What's next

Install 800. Track a partially complete achievement on Android and reopen the same character on Windows. Check the star opens the correct goal, replace one of three tracked goals, finish a goal and confirm the star clears. Wear an earned title, confirm the chat prefix appears once, then remove it on the other client and verify the original sheet on reopening. Check the second character is independent. Then start Pass 2 with shared rule validation, editor configuration, a historical-grant preview and duplicate-safe delivery before introducing any new rewards.

## Discord Pass 6 | Windows 0.0.202 • Android Alpha 0.1.258 (791) • Game Editor 0.105.2

**No new server patch.** Keep Server 799 for all Pass 5 features. These clients reuse the existing party and room voice routes. Voice still requires a linked account, age confirmation, voice authorization and device permissions. Nothing was published to the website or Discord portal.

Open **Party → Voice** or the active voice menu in the Guild Hall or Tavern. Tap a caller’s name to cycle between 50%, muted and full volume. This changes only what you hear in this call. Your device volume, game mutes and distance still apply. A new call starts with fresh levels, including a new room after a door transfer. Use **Mute** to silence your microphone and **Deafen** to pause both directions. When using push to talk, press again after roster verification. Retry on the Android approval screen after a failed attempt. Windows can start account setup from Voice.

A detected Discord block ends your entire local voice call. The other participants may continue talking. Blocking someone through Friends warns you before leaving the call. This conservative behavior avoids relying on one-way playback mute for privacy. It does not provide selective two-way muting while remaining in the call. External changes depend on the SDK reporting them. **Ignore in IRLMMO** continues to affect activity and invitations only. Discord messaging and linked channels remain deferred.

### Review readiness

Use the IRLMMO Discord review guide for the two-device test, feature inventory, recording plan and open portal fields. The minimum test is one linked Windows caller and a different Android caller. Check a third speaker when available. Verify actual sound on both devices, blocked callers before joining and during a call, microphone denial and retry, alternate audio devices, background, room changes, sign-out and forced loss of connectivity. Repeat with push to talk and voice activation. Check that leaving closes the microphone and no stale button can open a new call. Offline results do not establish production approval.

## Discord Pass 5 | Windows 0.0.201 • Android Alpha 0.1.257 (790) • Server 799

Open **Social → Friends**. Up to three active Discord friends or invitations appear beside your game friends. Counts show game friends and the number of Discord shortcuts shown. Tap a name to act on an invite. **Join party** uses your current character. Invites opened outside the game still ask for confirmation.

Open **Discord friends & invites → Find or add a friend**. Filter your list by name or username, or select **Add friend** and enter an exact Discord username. The game keeps this search separate from player lookup. Choose a pending request to cancel it. Removing a friend or blocking someone changes Discord relationships. Removing a Discord friend leaves the separate IRLMMO friends list intact. Guests keep their existing limits.

**Ignore in IRLMMO** hides that friend's activity and party invites here. Select their name in the full Discord list to undo it. Server 799 checks both directions before authorizing party access. The choice follows the link across devices and disappears on unlink. Discord-wide Ignore is unavailable in the bundled SDK. This does not mute game chat.

Linked sharing updates the scene while you travel. Party hosts see the human player count refreshed about every 20 seconds. A full party, a change of leader or a disbanded party can end hosting. Returning players can see a recent valid invite near the top after linking. If needed, select the host and **Recover party invite** before it expires. The public download page stays the same. No automatic admission or Discord messaging.

### Verification with Server 799

Install the separate 799 patch over 798 on the GameServer PC. Back up the database first. The installer adds one column for link-specific preference keys at API startup. Check /server-build for build 799 and discordParties 3. No new redirects, secrets or portal changes are needed for this patch. The previous guest prerequisites still apply.

Use two disposable linked accounts to check the full friend request, cancellation, removal and block flows. Send an invite, join once, change the roster and confirm the count on Discord. Test an expired invite, a denied join and return after installing. Check Ignore across devices after the next session refresh, then undo it and send a fresh invitation. Switch areas during linked sharing and confirm that character names, coordinates and private location details stay hidden. Check stopping, relinking and loss of connectivity.

## Discord Pass 4 | Windows 0.0.200 • Android Alpha 0.1.256 (789) • Server 798

From Social → Friends, select **Link Discord for invites** or **Resume Discord**. When guests are enabled, **Discord friends & invites** offers linking and guest access together. The first confirmation asks whether you are at least 13 and meet Discord’s minimum age in your country. Cancel to keep playing without enabling Discord. The game remembers the confirmation across characters and devices. It does not ask for a birth date or country. A valid saved grant resumes directly. A missing or expired grant may need fresh authorization. Review any additional permissions before accepting. No Discord messaging or linked-channel integration was added.

Settings → General → Discord still shows your account and lets you unlink. Device activity sharing, linked sharing and joining voice remain separate choices. Guests can view relationships, respond to requests and block or unblock. Party invites, linked sharing, account settings in the SDK and voice require a full link. **Stop guest access** pauses guest use. Linking later can transfer guest connections to your approved account. It is a separate action from unlinking.

### Installation and checks

Install the separate 798 patch over 797 on the GameServer PC before testing. The API adds discord_access at startup. Only the confirmation and account mode are stored there. Previously linked users confirm once and keep their link. Older clients cannot complete that first step. Existing OAuth configuration is enough for normal linking. For guest tests only, confirm Discord has enabled provisional accounts and set IRLMMO_DISCORD_BOT_TOKEN privately on irlmmo-api. Do not put it in a client or repository. Without the token there is no guest offer. The patch README explains setup, limitations and live checks.

The server binds access to the signed-in user and rechecks authorization before issuing credentials. A guest uses a derived external game-account identifier, a memory-only bearer and an SDK subject check. The server handles merge and unmerge. Guest opt-in is separate from OAuth cancellation. Test with disposable accounts before rollout, including a failed permission review after an upstream merge. The provider can change the provisional identity on unmerge. Stopping guest access does not erase Discord data. Neither a self-declaration nor offline tests establish Discord approval.

## Discord Pass 3 | Windows 0.0.199 • Android Alpha 0.1.255 (788) • Server 797

Connect Discord Social in Settings → General. In Social → Friends → Discord friends & invites choose a friend. When starting a new offer, Invite new player asks before hosting for 30 minutes. Normal hosting stays at five minutes. Stop linked sharing to end an existing offer before changing modes. The sender needs to stay connected and keep the party open. Confirm a new-player invite only if you want Discord to include download instructions. Discord can omit text with presence-only access. Copy download link copies only https://irlmmo.nexusworlds.com/ for manual sharing. Shared activities include a Download IRLMMO button for other viewers. This does not change Discord’s native Join button.

After installing or updating to this pass, sign in, choose a character and connect the invited Discord account. Select the host from your Discord friends. Recover party invite asks for confirmation, then checks the outstanding invitation on Server 797. Normal SDK Join still works with the original party secret. Both entry points consume the same approval. Nothing is embedded in the website URL. There is no automatic party admission or reserved place. Expiration, changing party, session replacement or API restart can invalidate an offer. Recovery uses the selected host’s current invitation. Unlinked users, blocked or full parties and expired offers cannot bypass the game’s party checks.

The website currently offers Windows 0.0.138. No MSI, Android distribution, portal setting or public policy was changed. Review the proposed terms and privacy pages in the Desktop project under Tools/DownloadPage/PolicyReview. Add approved links after publication. Test with two Discord identities, including one without the game installed. Check invite text with both permissions levels, profile button, manual copying, refusal, restart, a valid recovery, replay and revocation. Do not share raw authorization URLs or session tokens.

## Discord permission review | Server 796, Windows 0.0.198 and Android Alpha 0.1.254 (787)

The reported 795 communications error came from IRLMMO's permission check. The first extra permission was in a group of five. The exact live grant remains unknown. Start with Settings → General → Connect Discord Social and approve the linked Discord identity. Existing links can stay in place. If prompted, open Review permissions. Cancel leaves the stored game link and grant unchanged. Allow and retry starts a fresh Discord approval because the original code was single-use. A normal presence grant skips this extra step. Expect Connected on Windows and Discord Social Experience on both clients once the SDK is ready. Check again after restarting.

The game still asks for openid and sdk.social_layer_presence. Only named additional SDK permissions can be reviewed. The game server rejects other permissions and checks the original identity again. The prompt describes the rights included in the token, which can include reading and sending DMs. This patch implements no messaging UI or automatic voice connection. Verify privacy disclosures before release. Sharing remains optional. Earlier client versions cannot complete a permission review. Run Check-Discord.ps1 from the 796 package for the latest filtered permission event across all users within ten minutes. Do not post raw OAuth data.

## Windows 0.0.197 | Discord approval recovery

Use Launch-Desktop.cmd and Settings → General. Start Connect Discord Social and approve the Discord identity already linked to the game. A verified session shows Connected next to the account name and offers Discord Social Experience. An interrupted approval now leaves its message above the action across Settings refreshes. Retry in browser starts a separate five-minute consent request with the same registered desktop callback. Retry Discord connection instead asks for a fresh session after a connection failure. Keep Discord and the game open while completing consent.

Server 794 and both existing OAuth2 redirects remain the prerequisites. No new server package or mobile client is required. Android remains at Alpha 0.1.253 (786). The Windows patch history includes this recovery change. See PORT-PARITY.md for release verification and remaining live tests.

## Windows 0.0.196 | Discord desktop authorization

The Discord SDK now handles Windows authorization for linking, reconnecting and voice. The game waits for approval, confirms receipt, then verifies the linked identity through the server. The Cancel linking action stops the SDK attempt. A fresh attempt is required after expiry.

Use IRLMMO-Discord-Desktop-Auth-Server-794.zip over 792 or 793 on the GameServer PC. Check [the application's OAuth2 redirects](https://discord.com/developers/applications/1578606018185924701/oauth2/general). Register `http://127.0.0.1/callback` and keep `discord-1578606018185924701:/authorize/callback` for Android Alpha 0.1.253 (786). Desktop 0.0.196 supersedes older Windows instructions for new approvals. No changes to public client settings, existing links or Android installation are required.

Close the previous authorization tab and use Settings → General → Connect Discord Social. Verify that the same account reaches Discord Social Experience, then relaunch. Local tests use the installed SDK argument objects and simulated results. Live approval, denial and persistence are pending. See PORT-PARITY.md for the test record and remaining work.

## Discord friends and parties | Windows 0.0.195 and Android Alpha 0.1.253 (786)

On GameServer 794 with the current Windows client, connect your existing identity in Settings → General → Connect Discord Social. Open Social → Friends → Discord friends & invites. Choose a friend to see requests, invitations or block controls. Ignore invites this session is local to the game. Sharing through the linked account is optional and pauses activity through the local Discord login.

Install IRLMMO-Discord-Parties-Server-793.zip on the GameServer PC after 792 for hosting, direct invites and Ask to Join. Hosting can create a normal party and lasts five minutes. Invitees confirm the character before joining. The game rechecks the leader, party access and space. The displayed headcount reflects the start of hosting.

Both patch histories are current. The protected Release passed 1,757 tests, Android passed 54 selected tests and the editor checked four viewport sizes. The installer and handler were tested offline. Verify invitations using two live accounts after deploying 793. See PORT-PARITY.md for the remaining review work.

## Prior release | Windows 0.0.194 and Android Alpha 0.1.252 (785)

Game Home → Patch notes includes both Discord updates. On GameServer 792 open Settings → General and use Connect Discord Social with the already linked identity. No unlink is needed. Once verified, Discord Social Experience opens the connected games settings. Voice authorization and optional activity through the local Discord login remain separate. The game requests the irlmmo_compass image on both devices. Upload that existing PNG to the application's Rich Presence art assets under that key.

Use the 792 installer on Geoff's GameServer PC after 791. Older servers keep the original link controls. See PORT-PARITY.md for offline verification, the server dependency and outstanding live tests.

Release passed 1,748 Windows checks and 40 targeted Android tests. The settings tab width and linked-only action coverage were corrected during verification. Both Discord releases appear together in the Windows capture and were found in the Android APK. The installer passed fixture checks including rollback. The real .NET 10 build, migration, cross-device approval, activity artwork, voice and revocation still need live verification.

## Previous Discord update | Windows 0.0.193 and Android Alpha 0.1.251 (784)

Windows 0.0.193 introduced the following changes. In Settings → General, Discord checks the game account automatically. Link, cancel, retry or unlink there. The linked name appears when the server provides it. Voice uses that link and its own authorization. Rich Presence is an independent opt-in on each device and uses the account signed into the local Discord app. Switching Windows applications leaves opted-in activity running during play and ends voice. Android clears activity in the background.

To test, sign in to the Discord desktop app, enter the world and enable sharing. Wait for “Sent to Discord”, switch to Discord and check the activity and timer from an account with permission to see them. The message confirms SDK acceptance only. Restart Discord without moving the character and allow two minutes plus response time for renewal. Check that opting out clears the activity.

The regular Windows Release passed 1,745 checks. Android passed 39 selected tests and the editor preview passed at four sizes. The initial consent text clipped and was corrected in the shared layout. Live visibility, account callbacks, voice and production approval remain unverified. No GameServer patch or publication. See PORT-PARITY.md and the Android repository's docs/DiscordReview.md for remaining production requirements and the test plan.

## Patch notes | Windows 0.0.192 and Android Alpha 0.1.250 (783)

Windows 0.0.192 restored the patch history. Open Patch notes on Game Home to see the installed version and release history.

The Windows history now includes all 145 versions from 0.0.48 through 0.0.192. The Wanted Board entry belongs to 0.0.118. Version 0.0.191 covers the wallet and shop icons. Android has 249 entries for builds 532 through 783. There is no documented Android 541, and 757 and 760 were server or editor changes. Earlier summaries were reconstructed from port reports and build records. Internal update trials are identified in the list.

When incrementing a client version, prepend a short player-facing note in the same change. Keep previous entries and version numbers intact. Windows reads Client/DesktopPatchNotes.txt using one version|summary line per release. Android reads ClientPatchNotes.kt. Both build systems now reject a newest entry that does not match the build. See PORT-PARITY.md for release tests and outstanding verification.

## Frostlight Pass 3 | 24 December 2026

Android Alpha 0.1.249 (782) and Windows 0.0.191 remain current. Game Editor 0.105.1 is installed locally. GameServer 791 adds automatic travel on entry to an existing linked passage. A nearby click or tap still works. No client or map edits are needed for this behavior.

See PORT-PARITY.md for coverage, outstanding device checks and the server handoff.

## Currency icons and wallet | Windows 0.0.191 | 24 December 2026

Android Alpha 0.1.249 (782) is the reference client. The NPC shop and trade review show a coin for Gold and a snowflake for Frostlight Tokens. The Windows wallet expands to the left as balances change. It keeps the right edge, full-size text and coin. The 0.105.0 editor and GameServer 790 remain compatible. This change requires no content publication, economy edits or server patch.

Windows Release passed 1,737 tests with zero UI gate failures. Android passed 16 focused tests. The debug APK signature matches build 781. Testing used offline fixtures. The signed tree, login probe, temporary Release Manager publication, readback and transfer archive checks passed. The feed has not been published.

### What remains

Open development includes party cinematics and cameras, markers and nameplates, inventory clipping, dungeon pacing, connection reporting, sparse Snowball modes, room lifecycle, signed update recovery, older Android tests and remaining UI coverage. Long disconnects can miss temporary dialogue.

Pending verification includes Android font scaling and a side-by-side comparison with Windows at different DPI settings. Retain the live Server 790 checks for shop edits, concurrent purchases, overflow mail, pet exclusivity, quest payment, journal continuity, event rollover and shutdown. The previous art, notifications, interrupted stories, XP, repeat clears and post-Elite timings, raids, party changes, queues, approaches, patrols, respawns and Yeti checks remain open.

### What's next

Compare a six-digit Gold listing, a 110-token offer and both wallet modes on a phone and Windows at 100% and 150% scaling. Verify the icons and purchase balances stay visible at Max. Geoff handles feed publication and the live host audit. Editable mixed shops depend on Server 790. Continue Pass 3 multiplayer and event lifecycle testing, then patrols and Yeti.

## Editable NPC shops | Windows 0.0.190 | 24 December 2026

Reference Android Alpha 0.1.248 (781), Game Editor 0.105.0 and GameServer 790 over 789 R3. The Windows update is signed and staged. Server installation, live audit and distribution remain with Geoff.

Merry, Holly Stitch and Pipkin use the standard NPC Shop tab. All 26 original listings keep their token prices. The table sets currency, price per pack, quantity per pack, purchase limit and visibility. Save the NPC and sync Frostlight settings for these stalls. Publish world changes for ordinary inventory shops. Regular shops default to Gold. Hilda and Mabel use separate village contracts and stay Gold only. The public festival controls availability of regular token offers.

Windows passed 1,735 Release checks, the UI gates and offline feed validation. Android passed 15 focused tests. The editor passed shop and quest round trips, season sync and simulated publication. The local server harness passed 69 checks with simulated dependencies. The installer verified a clean preview, a repeat and rejection of altered sources and payloads.

### What remains

Open development includes party cinematics and cameras, markers and nameplates, dungeon pacing, inventory clipping, connection reporting, sparse Snowball modes, room lifecycle, remaining UI coverage, signed update recovery and older Android test issues. Long disconnects can still miss temporary dialogue.

Live verification requires .NET 10, PostgreSQL and both devices. Check edited inventory and seasonal offers across reconnects, simultaneous purchases, overflow mail and pet exclusivity with current loot. Carry forward quest payment, journal continuity, event rollover and shutdown, art and notifications, interrupted stories, XP, repeat clears and post-Elite timings, raids, party changes, queues, approaches, patrols, respawns and Yeti multiplayer.

### What's next

On the GameServer PC preview Install-Shops.ps1 against 789 R3, then apply with -Apply -RebuildApi. Confirm readiness and build 790 with shopCurrencies 1. Audit the host before releasing the signed feed. In a separate test environment publish an edited mixed shop. Compare Android and Windows at one pack and at Max. Change the currency while a quote is open and verify no stale charge, one correct debit on a fresh order, the pack count and editor readback. Restore token settings before release. Also check Bramble to Santa and Merry's quest menu. Continue Pass 3 multiplayer and lifecycle, then regular patrols and Yeti.

## Festival quests | Windows 0.0.189 | 23 December 2026

Reference Android Alpha 0.1.247 (780), local Editor 0.103.1 and GameServer 789. Install 789 on the separate PC over 787 or either 788 revision. Both clients need the new build for multiple quests on the same map. The signed feed is staged locally. Nothing was published or installed on the server.

Bramble offers A Call to Frostlight through the existing quest system during a public festival with a village entry. His reminder sends the player to Santa. Arrival makes the quest ready. Only Turn In Quest at Santa grants 50 tokens once per character and edition. Merry offers three daily and three weekly options in Available Quests. Accept one of each, earn progress after acceptance and return to Merry. Visit shop stays separate. The 788 token economy and prior credits carry over.

Release passed 1,734 Windows tests, the UI gates and the signed feed checks. Android passed 15 focused tests. Editor Release and isolated exports passed. The server harness passed 44 checks with simulated dependencies. The extracted installer preview accepted 787, both 788 revisions and a repeat 789, and rejected a conflicting edit. NuGet vulnerability metadata was unavailable.

### What remains

Open development includes party cinematics and cameras, markers and nameplates, dungeon pacing, older Android test issues, inventory clipping, connection reporting, sparse Snowball modes, room lifecycle, remaining UI coverage and signed update recovery. Long disconnects can still miss temporary dialogue.

Verification still needs both devices, PostgreSQL, concurrent claims, equipped art, pet exclusivity against live loot and offers, titles and notifications, annual rollover and shutdown. Carry forward interrupted stories, XP, mail, repeat clears, raids, journal continuity, approaches, party and queue changes, normal patrols, respawns and Yeti multiplayer. Post-Elite run times remain unmeasured.

### What's next

Geoff needs to run the 789 preview and installation on the GameServer PC and verify readiness, build 789 and frostlightEconomy 2. Check the .NET 10 suite, database and live feed audit before distribution. On a public-mode test server compare both clients from Bramble through Social > Festival to Santa. Verify no automatic payment, one 50-token turn-in across reconnects, the idol quest and Factory service. Accept a daily and a weekly from Merry, check the journal, turn in a daily for 5 and buy a 55-token decoration. Test Vancouver reset and edition changes. The quest fix needs no map publish. Compare any unpublished Market vendors and pending Factory Test revision a6a4eeb0 before a seasonal sync. Then continue Pass 3 multiplayer and lifecycle, followed by regular patrols and Yeti.

## Frostlight Festival | Windows 0.0.188 | 23 December 2026

Windows 0.0.188 and Android Alpha 0.1.246 (779) keep their existing binaries and shared UI. Editor 0.103.0 is installed locally. Server 788 economy revision 2 upgrades 787 or the original 788 on the separate PC. Prices range from 55 to 220 tokens, with 2,880 for all 26 items. Activity payouts are unchanged. No live publish or feed change. The backed-up local draft adds Holly Stitch and Pipkin to the Market, seasonal links, 11 awards including the annual badge, and six routes through Merry. Ten titles can be equipped for public chat. Bramble offers A Call to Frostlight during the public festival. Social > Festival leads to Santa for 50 tokens once per character per edition. The daily idol quest and Factory service stay separate. All three vendors use tokens. The costume replaces gear. The pet offers close on a conflicting merchant or boss source.

Release passed 1,730 Windows checks and the audit gates. Android passed three focused suites. Editor Release, Market reachability, settings export and 35 local server checks with simulated storage passed. NuGet vulnerability metadata was unavailable. The real .NET 10 build and database tests run through the server installer.

### What remains

Open development includes party cinematics and cameras, markers and nameplates, dungeon pacing, older Android test issues, inventory clipping, connection reporting, sparse Snowball modes, room lifecycle, remaining UI coverage and signed update recovery. Long disconnects can still miss temporary dialogue.

Verification still needs both devices, PostgreSQL, concurrent claims, equipped art, pet exclusivity against live loot and offers, titles and notifications, annual rollover and shutdown. Carry forward interrupted stories, XP, mail, repeat clears, raids, journal continuity, approaches, party and queue changes, normal patrols, respawns and Yeti multiplayer. Post-Elite run times remain unmeasured.

### What's next

Confirm 787 or the original 788 on the GameServer PC, preview Install-Frostlight.ps1, then apply with -Apply -RebuildApi and check readiness, build 788 and frostlightEconomy 2. Compare the live catalogue with the draft before testing just the Market revision. Check the pending Factory Test revision a6a4eeb0 and audience before any seasonal sync. Use a public-mode test environment for Bramble. Verify one Santa credit across reconnects, earn 5 more from a daily and spend 55 with Merry, and check balances and the same inventory on Android and Windows. Continue with Pass 3 multiplayer and lifecycle checks, then ordinary patrols and Yeti before signed distribution.

## Story timer and combat rewards | Windows 0.0.188

The reference build is Android Alpha 0.1.246 (779). Game Editor 0.102.2 is installed locally. GameServer 787 is a manual upgrade from 786 on the separate PC. No production feed, event, map or remote service was published during this pass.

### Changes

Each visible story panel, including route stops, gets a five-second countdown on its existing Continue or Onward button. Manual advance, Skip and Replay remain available. Combat, approach and loss of foreground pause reading time. Polling keeps the countdown. Each new panel or replay starts fresh. Reward receipts, legacy reward cards and Leave always require a player action. In Progress > Dungeon story select guideStory to edit Auto advance (seconds) in the UI Editor. Zero turns it off. The countdown caption can also be edited. No new artwork.

The prior private clear still tested public festival membership. Build 787 accepts authorized Test and Pre-Release clears without that check. Published seasonal payouts require the active event and a linked map. The existing admission, roster, objective, atomic receipt and first-clear checks remain. A failed run is not backfilled.

Map Editor > Encounters > Edit encounter > Victory rewards supports a nullable base XP override, tokens and one personal item chance. Blank inherits the base formula, zero disables XP. The highest authored tier scales XP once before player bonuses. The guild receives its usual additional 20% of adjusted base before personal bonuses. Actual level 50 retains guild credit without personal XP. A temporary boost uses the player's stored class for progression. World rank and participation rules remain. The new package also covers adventure difficulties, guild and world boss victories. The seasonal project award is separate.

The saved Factory has 15 Elite regular enemies in seven fights and three Boss placements. Gold and class XP use the game rules. Each normal win pays one token, each boss five with a personal 25% chance at a themed housing decoration. The final required objective gives 20 extra tokens and default 100 gold with Buttons' Present once per character. The maximum guaranteed total for all ten wins and the clear is 42 tokens. Only enemy tiers and victory terms changed in the working draft. Backups are in GameEditor/Backups.

### Verification

Build-Desktop.ps1 -Test -NoRestore synchronized content, verified the actual Release output and passed 1,730 checks including 672 inventory mappings. The new finder-story-countdown contract uses all nine existing guide nodes without relaxing any prior check. Reviewed the countdown, escort and clear captures. Continue (1s) and Onward (5s) fit, and Got it stays manual. Both story captures have eight shared nodes, one portrait factory, five native text labels and no generated IDs. UI-AUDIT.html has 654 captures, 3,163 observed nodes, 37 lookup-only, 2,417 unobserved and 16 generated occurrences overall. No missing runtime lookups, wrong button ink or gate failures. The projected objective marker remains lookup-only and ui87/ui108 empty fills remain unobserved. NU1900 indicated unavailable NuGet vulnerability data.

Android debug built and passed 51 focused tests in eight suites. The build mirror matched 630 main and 599 test Kotlin files. Progress.editor.json matches both clients and the installed editor. The editor Release build, story previews, prize serialization and isolated Factory export passed. The local server fixture exercised both lever orders, 12 pages, seven dialogue stops, encounter reward totals, seed compatibility, stage checks and personal roll boundaries. An isolated progression test ran the new settlement method with mock storage and buffs and real guild policy at levels 1, 49 and 50. All three gave the same guild XP. Only the first two gained personal XP. The extracted installer recognized 13 changes from the baseline fixture and zero on 787. Full server compilation and live transactions require the separate PC.

## What remains

Open development includes coordinated party cinematics, camera work, letter-marker and nameplate alignment, dungeon pacing, older Android test issues, inventory clipping, connection reporting, sparse Snowball modes, room lifecycle, remaining UI coverage and signed update recovery. Long disconnects can miss temporary dialogue. Timers are independent for each player.

Awaiting live verification are mixed-device timing, interrupted story playback, XP, wallet and mailbox transactions, repeat clears, raids, journal continuity, enemy approaches, party and queue changes, normal patrols, adventure respawns and Yeti multiplayer. Device parity still needs side-by-side play.

## What's next

Geoff needs to install the 787 archive from a matching 786 checkout. Run Install-ClearRewards.ps1 for preview, then with -Apply -RebuildApi. Confirm readiness and 787. Save & Export just Frozen Toy Factory to a new Test revision with Editor 0.102.2. Start a new party via Santa with a low-level and capped guild member, compare XP, contributions and balances after each win and repeat the clear. Check interrupted and replayed dialogue on both clients. Next verify ordinary patrols and the Yeti raid before signed distribution.

## Buttons escort | Windows 0.0.187

Android Alpha 0.1.245 (778) is the reference. Game Editor 0.102.0 is installed here. GameServer 786 requires 785 on the separate PC. No production feed, server install or map publication was performed. These instructions supersede the earlier statement that the Factory needs no export.

1. Finish active runs, back up, confirm /server-build is 785, and extract IRLMMO-Buttons-Escort-Server-786.zip outside the checkout on the server PC. Preview first. Expect seven changes on stock 785, zero on matching 786. Resolve any source mismatch before applying. The second command backs up files, builds, runs filtered tests including TestDungeonEscortTests and restarts API and Admin. Wait for readiness and build 786.

       .\Install-Escort.ps1
       .\Install-Escort.ps1 -Apply -RebuildApi

2. Open the existing Frozen Toy Factory in Map Editor, Map Info, Storytelling. Choose Add Buttons escort route once and review the green route on Waypoints. Use Edit escort route for later changes. The 21 authored points expand to 296 movements and 17 conditional or timed stops. An escort waits before walking through a gate, follows party progress with a six-step lead allowance and stops at the far end. Seven points contain editable guide lines. Existing exploration, switch, gate and completion triggers still govern the 12 journal pages. The escort never gates dungeon completion or payout.
3. Save & Export and verify the Factory under Maps and events. Complete the normal server import if using manual handoff. Use the intended stage. The Village, Santa service and art packs are unchanged. All 26 draft files were verified unchanged after editor installation. The preset must be added to the map before publication.
4. Relaunch via Launch-Desktop.cmd here and use the 778 debug APK on test devices. Other installations need the normal distribution process. A map without the published escort still uses companion following. Join a new instance through Santa.

## Verification

The desktop Release command Build-Desktop.ps1 -Test -NoRestore synchronized content and passed 1,729 checks. The audited output verified 672 Android inventory mappings, 535 source images and 548 packed images. UI-AUDIT.html shows 653 captures, 3,163 observed nodes, 37 lookup only, 2,417 unobserved, 16 generated occurrences and zero gate failures. The two empty statistics fills ui87 and ui108 are still unobserved. The native projected objective marker is lookup only. No missing runtime node references or incorrect button ink. NU1900 was a package vulnerability service warning.

Added three capture contracts using the same Progress nodes and renderer kinds as the prior public intro and task. Inspected smoke-finder-public-intro-786.png and smoke-finder-escort-stop.png (nine bindings, five native text labels) and smoke-finder-public-guide-786.png (four bindings, two labels). No generated IDs in these captures. One animated guide, separate active Pug, guide ahead of the player and the replay strip below. The fixture adds a short example path to a 783 public package. The actual full route was exercised separately in the server harness. The existing gold marker points at the centre of the letter area one tile beside the prop.

Android debug assembly and 49 tests in eight focused suites passed. The build mirror matched 630 main and 599 test Kotlin files. Progress.editor.json matches both clients and the installed editor. Editor Release and SceneCheck passed with no build warnings. Compilation issues with local variable names were fixed during development. An isolated editor export from the saved map survived a draft round trip and rejected each missing gate guard. The server harness walked both lever orders, checked every step against collision, completed 18 enemy placements, 12 pages, seven guide cues and terminal holds. An initial proximity-only speech test missed a cue in reverse order. Story speech now goes to the party and repeats briefly after movement resumes, with per-visit client deduplication. Ordinary conversation range is unchanged. Tested combat pause, release and public projection without wait conditions. Extracted installer previews passed with seven and zero changes on local fixtures. Full endpoint compilation, transactions and connected play require the GameServer PC.

## What remains

Open development includes coordinated party cinematics, camera choreography, letter-marker and remaining nameplate alignment, balance, prior Android suite issues, inventory clipping, connection reporting, sparse Snowball modes, room lifecycle, unobserved UI and signed update recovery. Dialogue advances independently for each player. Long disconnects can miss a temporary waypoint line.

Awaiting live verification are the published route, multiplayer synchronization, story timing and interrupted playback, approaches, automatic individual rewards, first and repeat clears, journal continuity, roaming queues and party changes, other dungeons, adventure respawns and the guild Yeti raid. No claim of side-by-side device parity.

## What's next

After Geoff installs 786 and publishes the Factory route, run one party with Windows and Android. Split at the first levers, do the furnace side early and compare Buttons after combat. Check the first and repeat reward cards, immediate Leave, and the north exit finale. Next verify ordinary dungeon patrols and Yeti multiplayer before signed distribution.

## Timed and conditional waypoints | Windows 0.0.186

Android Alpha 0.1.244 (777) is the reference. Game Editor 0.101.0 is installed locally. GameServer 785 is a separate patch for 784. Deployment and client distribution are unconfirmed. These steps supersede older launch instructions.

1. Finish active runs and back up before restarting the server. Confirm /server-build on the GameServer PC. Install the previous 784 package first if still on 782 or 783. Extract IRLMMO-Waypoints-Server-785.zip outside the checkout. In PowerShell in the extracted directory run the preview below. Expect eight changes for stock 784 and zero for matching 785. If the checks succeed run the second command. It backs up source, builds, runs server regressions and restarts API and Admin. Confirm readiness and build 785.

       .\Install-Waypoints.ps1
       .\Install-Waypoints.ps1 -Apply -RebuildApi

2. Close old games. Use Launch-Desktop.cmd here and the 777 debug APK on test devices. Confirm the versions on launch. No feed was pushed. Other installations need normal distribution. No database migration, existing Village or Factory export, new art, guild changes, progression reset or git push is required. All 26 files in App/drafts matched before and after the editor update.
3. To add a wait, use Map Editor, select a non-blocking NPC or hostile patrol, choose Waypoints and add a route. Expand Wait before leaving at any point including Start. Set Wait seconds (0 off, 1 to 3600), or add requirements for a nearby player, a player entering a picked tile, switch, gate, enemy or encounter. All chosen conditions must hold. Time begins at arrival. Departure is checked on authoritative updates. An early crossing counts. Another visit requires a fresh crossing by default. Unlock once for this run skips the entire wait after success for that point in this instance. Group leaders hold the route while normal aggro and pursuit continue. Use Save & Export for changed maps after server installation. Verify Maps and events confirmation and use a new instance.
4. In UI Editor select Dungeon Stories & Rewards. It opens Stats & Achievements in the same Progress.editor.json document. Story, Guide, Rewards, Objective and Journal are direct views. The controls include the reward panel, captions, acknowledgement, portrait, shade and projected marker. One tile corresponds to 100 design units. The sample trophy uses existing artwork. Guided play uses the animated portrait. The new defaults are bundled. Later UI changes need the normal client content feeds.

## Verification

After Sync-Content, Build-Desktop.ps1 -Test -NoRestore -SkipSync passed all 1,726 checks on protected Release. Verified 672 Android inventory mappings, 535 source assets and 548 packed images. UI-AUDIT.html recorded 650 captures, 3,163 observed nodes, 37 lookup only, 2,417 unobserved, 16 generated occurrences and zero gate failures. The marker is lookup only because it draws directly on the map. It is visible in smoke-finder-public-guide-783.png alongside Buttons and the active pet. Its centre follows the story area, one tile beside the letter prop in this fixture. The guide labels overlap the player at this zoom. The two unobserved empty statistics fills ui87 and ui108 remain. Reviewed guided and unguided receipts, alternate story, legacy receipt bindings, task and marker. Each new receipt has eight named nodes, five native text labels and no generated IDs. The fallback trophy is an Image. All required button ink checks passed.

During iteration the source binding guard required explicit review. A silent journal trigger intercepted travel, so both clients now ignore textless pages during automatic playback. The legacy receipt fixture exposed a missing optional layout lookup, fixed with a presence check before binding. An Android variable shadowing error and a tiny one-line reward preview were corrected. Windows reported NU1900 because NuGet vulnerability data was unavailable. Android debug assembly and 48 focused tests in eight suites passed. Verified 630 main and 599 test Kotlin files against the build mirror. Progress JSON hashes match across source, installed editor and both clients. Editor Release and SceneCheck passed, including reverse and loop exports, draft round trips and compact, landscape and tablet previews.

A local server harness read the actual editor route export and checked 3s and 5s stops, a timer between polls, nearby and early tile conditions, reversing, one-time release, conversation, instance isolation, invalid rules and pursuit while waiting. The existing Factory simulation passed both lever orders with 18 enemies and 12 pages. The extracted installer passed preview on 784 and 785 fixture trees. The harness uses stand-ins for server dependencies. Full server compilation, endpoint integration, connected devices, real combat and delivery still require the separate PC.

## What remains

Open work includes synchronized cinematics, camera choreography, marker and nameplate alignment, tuning, prior Android suite issues, inventory clipping, connection reports, sparse Snowball modes, room lifecycle, remaining UI coverage and signed update recovery.

Awaiting live verification are timed paths with two clients, room isolation, dialogue interruption, gate, switch and encounter conditions, Santa and roaming queue membership, Factory approach and first and repeat clears, the journal and immediate Leave, zone respawns, other dungeons and guild Yeti multiplayer. No claim of exact device parity.

## What's next

After Geoff installs 785, compare a three-second start, floor trigger and five-second one-time stop on both clients in the same fresh run. Return through the trigger and pull a waiting guard. Confirm pursuit before combat and no cross-room release. Next verify mixed-party Factory rewards and ordinary dungeon patrols, then Yeti multiplayer and signed distribution.

## Enemy approach and clear rewards | Windows 0.0.185

Android Alpha 0.1.243 (776), GameServer 784 and existing Game Editor 0.100.1. Deployment is unverified. This supersedes the previous Factory testing instructions.

1. Finish old runs. Use a restart window and a current database backup. On the separate GameServer PC confirm build 782 or 783. Extract IRLMMO-Approach-Rewards-Server-784.zip outside the checkout and open PowerShell there. Preview with the first command. Expect 10 changes for 782 and 8 for 783. Stop if a source digest differs. The second command installs, builds, tests and restarts API and Admin.

       .\Install-Approach.ps1
       .\Install-Approach.ps1 -Apply -RebuildApi

2. Require a ready response and build 784. The previous 783 story changes are included. No map export, release promotion, asset publication, journal reset, git push or schema change is required for the tested export. Keep Frostlight open with the Factory linked to it. Test and Pre-Release still require staff access and now award permanent rewards.
3. Close the previous Windows game. Start Launch-Desktop.cmd from this checkout and check 0.0.185. Install the 776 debug APK on Android test devices. No update feed was published. Installed clients elsewhere need distribution through the normal release process.
4. Enter through Santa in a fresh party. Test the mountain scouts, both lever orders, ordinary switch waves and The Remaker. Watch the approach before contact and the story resume after battle. After the last required objective expect a Dungeon Clear dialogue for each present player. Check +100 gold by default, +20 configured Frostlight tokens and one bound Buttons' Present per character across all releases of this map. Open the present from inventory or collect it from mail. The north exit still plays the finale. Repeat for currencies only and try Leave immediately after the last win. Old departed runs receive no backfill.

## Verification

Build-Desktop.ps1 -Test -NoRestore performed the content sync. The final protected Release build using -SkipSync after that sync passed all 1,720 checks. Verified 672 Android inventory mappings, 535 source assets and 548 packed images. Inspected smoke-finder-clear-receipt.png, the runtime capture and UI-AUDIT.html. The dialogue shows the guide, both currencies and the bag destination, with Got it and no Skip. Eight visible shared/factory IDs, five native label TextBlocks under shared text nodes, no generated receipt IDs. Overall 647 captures, 3,155 observed, 36 lookup only, 2,417 unobserved and 16 generated occurrences. No gate failures. Progress still has two unobserved empty statistic fills, ui87 and ui108. NU1900 occurred because vulnerability data was unavailable. Android debug assembly and 45 focused tests passed. Verified Kotlin main and test sources against the build mirror. Fixed a Windows fixture compilation error, a receipt visibility contract mismatch and a temporary Android approach interruption test failure during iteration.

The local server harness used the exported Factory and simulated victories in both lever orders. It checked 18 enemy placements, 12 pages, required-objective payment eligibility before exit, 22 switch-triggered approaches including both Remaker tests at 1.8 seconds, stationary contact, blocked sight and a mocked two-human delivery with repeat requests, mail, bag and credit failure. A Winder initially returned home when line of sight briefly broke. The leash now checks distance, while initial acquisition and combat still require sight. The extracted installer preview passed on local 782, 783 and 784 source fixtures. The full GameServer build and real transaction, combat, save and restart checks require the separate PC.

## What remains

Open work includes coordinated party cinematics, camera choreography, follower nameplate overlap, balance, prior Android suite issues, inventory clipping, connection reports, sparse Snowball modes, room lifecycle, unobserved UI and signed update recovery. This feature covers shared authored-map encounters. Separate overworld GPS and independent fight systems are outside this patch. Default gold is configurable through Dungeons__SeasonalClearGold on the API for maps with Frostlight token rewards. No new artwork or working draft changes.

Live checks still pending include Santa, the two clients side by side, fog and pursuit in another dungeon, event actors and respawns, split-party clearance and individual rewards, first/repeat delivery, journal continuity, roaming queues, changing party composition and the Yeti raid.

## What's next

After Geoff installs 784, verify a fresh mixed-client Factory group sees approaches, dialogue and first-clear receipts. Check immediate Leave and a repeat with server balances. Next verify a non-Factory patrol and zone respawn, then the outstanding guild Yeti multiplayer run and signed client distribution.

## Factory delivery / Windows 0.0.184

Use Android Alpha 0.1.242 (775) and the existing Game Editor 0.100.1. No Save & Export, map publication, resource release, journal reset or source push is required to test the current Factory locally.

1. Close the old game. If the editor was already open, close it before editing the Progress layout again so it reloads the current definition.
2. For the durable server fix, first verify GameServer 782. On the separate machine extract IRLMMO-Story-Playback-Server-783.zip to its own folder outside the checkout. In PowerShell there run the preview and then the installer during a restart window.

       .\Install-StoryPlayback.ps1
       .\Install-StoryPlayback.ps1 -Apply -RebuildApi

   The preview should identify three files on 782. Stop on a version mismatch. The install runs builds and regressions, restarts API and Admin and checks health and /server-build for 783. No database migration. For a check before that restart, the clients also understand the precise older public map tested here. If the server has another export, install 783 before testing.
3. Start Launch-Desktop.cmd here. Check for 0.0.184. Only Android testers need the 775 APK. Other installations require a client update through the normal release process.
4. Queue at Santa and enter a new instance. The first line belongs to Buttons on The mountain road. After the dialogue, look for the walking bear alongside your own companion and a replay panel pointing to the letter. Open the Adventure Journal only to revisit credited pages. Follow the guide to the lever on the left beyond the assembly belts.
5. Stop if there is no scene on entry. Verify the running client and server versions before changing the map. A run entered on an old build needs fresh entry.

## Guided Factory run / Windows 0.0.183

Android reference Alpha 0.1.241 (774), main Game Editor 0.100.1. Close the previous client and use Launch-Desktop.cmd. No map export or server update is needed for a server already hosting the twelve-page Factory.

On entry Buttons introduces the mountain road. Continue reads each part of the chapter. Skip closes just that chapter. Click the guide above the action bar to replay it. Follow the direction and distance to the highlighted objective. The first enemies beyond the belts appear after the left lever is pulled. Watch for the Winders, the right lever, Inspection and Captain Ratchet. The closing pages play before leaving. The Adventure Journal retains the server’s discovery record independently.

For layout changes use UI Editor → Progress → Dungeon story or Dungeon guide. Keep the portrait panel for the animated sprite. The Map Editor owns chapter triggers, cues and passages. Extra dialogue and the objective order live in the guides array on guideStory in Progress.editor.json. See [PORT-PARITY.md](PORT-PARITY.md) for the verification record and outstanding checks.

## Factory interactions / Windows 0.0.182

Android reference Alpha 0.1.240 (773). Use the existing client launch command after closing the old client. This update requires no server patch or map export. The separate GameServer should already have the Factory and journal. Build 782 also supports adding assistants while queued.

On the mountain approach, click the sealed letter from the adjacent path to read its credited page. Dungeon > Adventure Journal opens the full journal from Stats and Achievements. Click each lever from within two tiles. Click the gate to check progress. Pulled switches use server state and the gate becomes passable when the server clears its collision. The Factory approach needs both levers, in either order. See [PORT-PARITY.md](PORT-PARITY.md) for test details.

## NPC Dungeon Finder services / Windows 0.0.181

Android reference Alpha 0.1.239 (772), Game Editor 0.99.0 and GameServer 780. In Frostlight Village speak to Santa and choose Frozen Toy Factory under Services, then Find a group. Use the regular queue controls. Server 781 and later allow travel while waiting. In Game Editor 0.100.0, select the NPC and open Services to configure its dungeon and arena assignments. The greeting is on Profile. Save & Export sends changed dungeon services with the host maps. See [PORT-PARITY.md](PORT-PARITY.md) for offline evidence and staging requirements.

## Frozen Toy Factory / Windows 0.0.180

Android reference Alpha 0.1.238 (771). The main Game Editor 0.98.0 has the combined dungeon and editable wave, sync and reward settings. The client uses its existing actors, Journal tab and pet art. Install server 779 after 778 on the separate machine before uploading the factory. The current local Windows Release passed 1,708 checks. See PORT-PARITY.md for outstanding live checks.

## Adventure Journal / Windows 0.0.180

Android Alpha 0.1.238 (771) is the reference. Use Editor 0.97.0 and GameServer 778. In Stats & achievements select Journal to read discovered pages. Character still offers the separate Event Journal. The Progress layout is shared. The modal requests the archive with ?journal=true while achievement polling remains unchanged. Only the server can write discoveries. Old servers return an empty Journal. This is a local Release preview for .NET 9 Desktop x64. Production feeds remain on their previous baselines.

Release verification and live gaps are in [PORT-PARITY.md](PORT-PARITY.md). For offline layout verification run Sync-Content.ps1 -UiOnly then Build-Desktop.ps1 -Test -SkipSync.

## Save & Export / Windows 0.0.179

Use Android Alpha 0.1.237 (770), Editor 0.95.1 and Release Manager 1.3.1. Enemy pack replacements may reach 48 MiB. Keep the signed Windows update and the matching Android release bundle. New-WindowsUpdate.ps1 archives the Windows inventory beside Client and Feed. The editor can recover a missing inventory from that versioned folder or the matching Android AAB. A local preview cannot substitute for a release.

On the GameServer PC, extract Release Manager to a new folder, keep the existing feed settings and keys, and publish the Windows binary update before content for 0.0.179. Android needs the matching 770 build. Save & Export compares all 26 entries and produces a combined game content ZIP when needed. Publish that ZIP in Release Manager. If the transfer drive is unavailable, the editor shows a local copy and retries delivery on the next unchanged save. No API update or database migration is required. See PORT-PARITY.md for test coverage and open items.

## Adventure zone events / Windows 0.0.178

Reference Android Alpha 0.1.236 (769). Use Editor 0.94.0 and GameServer 772 over 771. Adventure enemies reflect the active class and authored difficulty. The map and existing selection prompt display server-assigned waves, optional objective art, phase progress and Assist. The Windows Release suite passed 1,702 tests and local pack preview. An existing guild timer fixture now starts with a fresh response. See PORT-PARITY.md for the fixture audit, known gaps and live two-room verification. Deployment and database checks remain on the GameServer PC.

## Arena queues / Windows 0.0.177

Restart Launch-Desktop.cmd for this local Release. Use Android Alpha 0.1.235 (768), Game Editor 0.93.0 and GameServer 771 over 770. This build reads the Arena service returned by an in-range NPC conversation. It preserves normal quests and shop options, carries the queue and placement to JoinQueue, and displays the modes offered by the server. Maps rotate on the server. Non-Frostlight queues are exhibitions without token awards.

Before publishing a catalogue, update both clients and verify the NPC's host map and tilesets. The existing festival attachment works until the first catalogue publication. Check the custom NPC on a staff-only map, join the same mode on both clients, then verify a second match rotates to the next compatible arena. See PORT-PARITY.md for coverage and open checks. No public updater feed was changed.

## Map Editor arenas / Windows 0.0.176

Restart through Launch-Desktop.cmd to use this local Release. The reference client is Android Alpha 0.1.234 (767). Map Editor 0.91.0 adds Snowball Fight queue selection, configurable names, independent signs and arena dimensions of 12–64 tiles per side. Matchmaking and scoring remain server controlled. The lobby only offers enabled modes. Keyboard movement and pointer throws stay unchanged.

Install Map Editor server 769 over Workspace 768 on the GameServer PC before publishing these changes. Use a village-compatible set of sheets and reattach the edited arena in Seasonal Events. Existing Snowgrounds works with the earlier rules. Live Android and Windows verification is pending.

## Combat deaths / Windows 0.0.175

Restart through Launch-Desktop.cmd for this Release. Defeated enemies finish their death animation and leave an RIP marker until they recover or leave the roster. The Bone Warden's grave slots retain their existing art. Android Alpha 0.1.233 (766) already has these markers.

For the shared Yeti combat freeze, install Guild Raid 767 over 766 R3 on the separate GameServer PC. The API startup migration adds the missing Packing Snow ability and checks all five cast references. No event republish or client data reset is needed. After the previous timed-out encounter, use a new Ready check. Keep the guardian above 18% health through its sixth cast, verify subsequent attacks and test a return to the courtyard. See PORT-PARITY.md for offline coverage and remaining verification.

## Guild raid recovery / Windows 0.0.174

Install Guild Raid 766 on the GameServer PC over 765, then run Launch-Desktop.cmd. Android Alpha 0.1.233 (766) uses the same Raid tab. Failed Ready, Leave and Awaken requests keep the server explanation on the tab. A background refresh can finish before the requested action runs. Rejoin battle asks the server for the character's existing fight. An actual spectator sees Refresh group.

The server fix moves the entire ready group from courtyard state into combat and checks each player's courtyard access on return. A rejected start releases its own reservation when there is no saved session. No database migration or seasonal publication is needed. See PORT-PARITY.md for test coverage and live checks.

## Great Guild Snowman raid / Windows 0.0.173

Use Launch-Desktop.cmd for this Release. Install Guild Raid 765 on the server PC over Courtyard 761 to fix Awaken and send the same ready deadline to each client. Android Alpha 0.1.232 (765) and Windows refresh the open Raid tab, keep the countdown running between polls and remove Awaken at expiry. Existing seconds-only responses still count down locally. The first ready member starts the window. Any ready member can awaken the Yeti before the timer reaches zero. Open the Raid tab near the completed Snowman to see the group count, join or leave.

The blue courtyard marker was removed. The existing Snowman artwork now has a soft heart glow. No seasonal republish, artwork import or progress reset is required. See PORT-PARITY.md for coverage and open checks.

## Indoor online status / Windows 0.0.172

Run Launch-Desktop.cmd to use the local Release build. A character entering or resuming the Guild Hall, courtyard, home or tavern now connects to the server's online roster even while stationary. The presence connection only authenticates. Indoor movement stays on the room channel. A failed presence connection retries independently and closes on leaving the room or signing out.

This Windows fix follows Android Alpha 0.1.231 (764) and uses the existing GameServer 761 endpoints. No editor change, event publication or server installation is needed. To check live, refresh Player activity while in the courtyard and again after returning outdoors. The selected character should appear once in both places and disappear from Online now after signing out.

## Snowman component icons / Windows 0.0.171

Launch the local build with Launch-Desktop.cmd. Android Alpha 0.1.231 (764) and Desktop use the same packed artwork for the item and its matching Snowman menu row. Includes Packed Snow, Reinforced Frame, Festive Scarf, Enchanted Top Hat and Frostlight Heart. Existing items retain their IDs, so no recrafting or event publication is required. Game Editor 0.89.3 reads these aliases from the Android project when the icon catalogue loads. GameServer 761 is unchanged.

When revising one of these illustrations, keep the corresponding icon_material_frostlight_* resource identical to its Projects > Guild courtyard image. VisualPackTest checks all five. See PORT-PARITY.md for coverage.

## Snowman workshop guide / Windows 0.0.170

Run Launch-Desktop.cmd and open Hall > Courtyard star > Guide. Scroll for all five items, including ingredient counts per craft, where to gather or refine the materials, required tools and how to deliver finished parts. The frame uses both the forge and the anvil. For the scarf, keep four fiber aside before spinning thread. A tailor can supply cloth for the leatherworker's hat.

Android Alpha 0.1.230 (763) uses the same Projects > Guild courtyard document in Game Editor 0.89.3. GameServer 761 does not send recipes in the courtyard response. If you tune a recipe, also update its guideCost and guideHow text rows before shipping client content. No server change or season republish accompanies this update. See PORT-PARITY.md for verification.

## Great Guild Snowman menu / Windows 0.0.169

Use Launch-Desktop.cmd to start the local Release build. With Edit Mode off, select the courtyard star or open Hall > Courtyard star. The menu uses the published guild project on GameServer 761. No additional server patch, placement or republish is needed. The same layout ships on Android Alpha 0.1.229 (762). Find it under Projects > Guild courtyard in Game Editor 0.89.2.

- **Build** shows the current courtyard stage and total deliveries. A snowball counts as one unit, just like a frame, scarf, hat or heart. Lights turn on as the meter fills. The five rows show what is in your bag and how many units your guild has delivered. Pack snow at the star, then choose the row and confirm a quantity to donate. Packing alone leaves the snow in your bag.
- **Raid** shows the guardian, level and group status. This tab opens automatically when construction finishes. Use Refresh group to check readiness before awakening the guardian.
- **Trophies** displays your permanent collection. Managers can store or place eligible trophies. The archive remains available when the event is inactive.
- **Guide** lists the five sources. You can trade or buy the crafted parts at auction.

The header uses the Tree's animated winter scene with the courtyard stage renderer. Layout, selected tab colors, material illustrations and meter geometry are shared editor nodes. Gameplay actions and the animated scenery come from the clients. See PORT-PARITY.md for release evidence and open verification.

## Guild Hall and automatic Snowman / Windows 0.0.168

Run Launch-Desktop.cmd. Reference builds are Android Alpha 0.1.228 (761), Game Editor 0.89.1 and GameServer 761. The Hall menu uses server management permission for Edit Mode in an unlocked hall. Temporary courtyards stay read-only. A stale offline flag for the selected character displays as online. Other members and hidden states retain their server status.

Server 761 includes 760 and applies on top of 759 or 760. When Frostlight is active for the account, the first mound appears on the courtyard star automatically. No placement, event republish or delivery is required. Turn editing off to interact. The first real delivery locks targets. See PORT-PARITY.md for the release checks and live test plan.

## Guild courtyard and Boss Monsters 2 • Windows 0.0.167

Reference Android Alpha 0.1.226 (759), Game Editor 0.88.0 and GameServer 759. The courtyard star opens the shared Guild project sheet. The server owns construction, inventory, roster, encounter scaling, credit, rewards and permanent trophy placement. Use Social > Guild Hall while the temporary courtyard is available. In the editor, sync the published season before adding the Guild project. No event was published by this build.

The protected local Release passed 1,668 checks and rendered 612 captures. The enemy pack contains 903 entries including artwork for 15 additional animated bosses. This build accepts the larger pack. Keep it paired with updated clients. See PORT-PARITY.md for the Android audit, offline limitations, open failures, manual server handoff and cross-device verification plan.

## Frostlight invitation and private presents • Windows 0.0.166

Built against Android Alpha 0.1.225 (758), Game Editor 0.87.0 and Festival API 758. The invitation follows seven states. Full Spirit before the scheduled celebration still shows the decorated tree without its star. A partial goal at celebration time lights the star and leaves the real percentage visible. Dates display in device time. The fixed countdown reference is server time when the invitation opened. Reopen after a boundary for updated offers and rewards.

Festival, Donate and Standings replace six navigation tabs. How to earn Spirit opens the activity guide. The donation bin is still an eligible-only view that leaves real bag order intact. Standings has two independent top 100 lists and personal and guild rank indicators. The player portrait uses the character appearance. Guild shields display guild tags. The Event Journal button in character Achievements opens the archived statistics, decoration counts and ranks for participating editions. Staff and public runs stay separate. With several contributing guilds, the archive uses the one credited with most of that character's Spirit. The live board uses current membership.

There is no gift claim button in the invitation. An eligible character receives a private parcel after lighting. The map renderer uses the tree marker and the existing drawing assets. The tag and box have priority over the tree. The server handles eligibility and payment again on tap. A confirmed claim focuses the camera and opens an animated receipt. More milestones can make another parcel appear after the next eligibility refresh. Automatic settlement at closing remains active.

Apply IRLMMO-Frostlight-Festival-Server-758.zip on the separate GameServer PC after Sync 756 or Donation 757. Extract and run powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-Festival.ps1 -Apply -RebuildApi. No manual migration, event recreation or audience change is required. Install the API before testing the new clients. Existing publications get defaults. In Seasonal Events, sync the current publication, open Festival appearance, preview each chapter and customize it. Keep the project key, edition and staff/public audience. Dates use the existing schedule and celebration controls. Projects and Progress in the graphical UI Editor hold layout and repeated rows. The theme selects existing bundled sprites. It does not upload arbitrary new skins.

### Verification

Android passed 283 tests in 71 suites with no skips and the signed debug APK passed apksigner verification. WPF editor build, chapter previews, full and progress-only sync, preservation of edits, revision checks and matching client documents passed. Isolated API checks used simulated stores for eligibility and donations. The installer recognized both source baselines, refused modified source, rolled back a simulated test failure and recognized a second application. No live accounts or published data were touched.

The final protected Windows 0.0.166 Release passed 1,658 checks, asset verification and the local pack preview. Sync-Content imported Android 758. Build-Desktop.ps1 -Test produced 602 captures across 594 fixture names. The build reported NU1900 because the NuGet vulnerability feed was unavailable. Production was unchanged. The editor passed 13 checks. The isolated API exercise also covered an early claim, an incomplete goal, a duplicate claim, a later daily gift with furniture and closing settlement.

UI-AUDIT.html and the capture data showed no missing or generated nodes in the 19 project and event journal captures. The guide fixture used five rows and the review used up to two. Higher optional rows and the guide overflow control were not captured. The contract now tracks the invitation, seal, stage copy, receipt, two scroll surfaces, scoped standings cells, portrait and shield art, journal cards and empty state. The old Gifts, Leaders, Guild and Journal screen checks were replaced with the corresponding world parcel, receipt, combined standings and achievement journal checks. Existing bag, allowance, review and stage checks remain. The new native drawing and timers are scoped to the shared frame and named art slots. Portrait loading is restricted to visible rows and a small margin. The off-screen test explicitly raises the receipt load event and checks the final revealed item. A repaint-only reveal previously left the text blank in the hidden test window.

### What remains

Unfinished features include the Great Guild Snowman, Frozen Toy Factory, additional season providers and dynamic NPC news. Companion crowding and Christine's speech are still open reports. The current publication and activity integration remains Frostlight-specific. The preview uses sample totals. Server installation, PostgreSQL queries, character isolation, real-device layout and side-by-side animation timing require live verification. Pending earlier checks include station minigames, inventory overflow, settlement and recovery, Say, patrols, Snowgrounds, followers and staff portal access.

### What's next

Verify the current staff edition and totals after the API restart. Compare Android touch and Desktop mouse at one marker with eligible and ineligible characters, verify exactly one payment and a new parcel on the next milestone, then reopen the journal after closing. The next planned major port is the Great Guild Snowman, followed by Frozen Toy Factory.

## Daily donation allowance and seasonal sync

Android Alpha 0.1.223 (756), Windows 0.0.165, Game Editor 0.86.0 and GameServer sync 756 over Workshop 754 R2. The UI uses the remaining allowance from the server for the whole bin. Stock stays visible in the same positions and items that cannot pay in full are dimmed. All adds only affordable complete bundles. Removing one frees its token amount. Exact fills can be confirmed. Zero-token offers explicitly configured by the designer do not use allowance. The server patch checks the aggregate again inside the transaction before consuming anything.

Seasonal Events now reads the published definition, scene and art with the existing Dungeon testing code. Use Sync from server for the whole published event, or Refresh progress for the current journal without replacing edits. A cached code loads the publication on entry. Otherwise the Community project tab offers a connection. Check the project key, edition and audience before publishing. A separate journal is selected when any of them changes. The editor keeps the saved revision with local drafts and checks it before uploads. The API checks the base revision on publication. Old drafts without a matching base should be saved separately before syncing and reapplying changes.

Android passed 245 focused tests and debug signature verification. An unavailable fixture lacked token data, so only eligible offers enter the total now. The protected Windows Release passed 1,653 checks and the local pack preview. The UI audit passed 597 captures. The new project-limit, project-cap and project-spent checks extend the existing slot and review contracts without changing renderer types. Checked all three screenshots and the review screen. All donation nodes were observed. The audit still reports 36 lookup-only nodes, 2,481 unobserved and 16 generated occurrences across the suite. No new generated IDs or failures for the changed screens. Editor Release built cleanly. Tested archive round trips, permission checks, journal selection, stale publication and over-limit rejection against local fixtures. The extracted installer passed fresh and already-applied previews and 93 isolated rule assertions.

## What remains

Unfinished work includes Great Guild Snowman and its encounter, Frozen Toy Factory, future season providers and dynamic NPC news. Companion crowding and Christine's live speech remain open reports.

Live checks remain for the staff portal, real PostgreSQL totals and concurrent submissions, Android touch and mouse drags, staff and public access, station minigames, full bags, lighting, payouts, journal persistence and shutdown. Keep the outstanding Say, patrol, Snowgrounds and follower checks. No live credentials, production publication, server installation or database changes were used here.

## What's next

On the separate GameServer PC apply IRLMMO-Frostlight-Sync-Server-756.zip after 754 R2 and rebuild the API and admin portal. Use a fresh Dungeon testing code with Manage dungeon releases to load the published event. Verify the edition and current totals first. Test two remaining donation tokens with a three-token decoration and one-token supplies. Confirm two supplies and check the journal, bag and wallet on both clients. Refresh progress during a local edit and verify the edit remains intact. Next major port is the Great Guild Snowman, then Frozen Toy Factory.

## Donation bin in Desktop 0.0.164

Android Alpha 0.1.222 (755), Windows 0.0.164 and Game Editor 0.85.1 use the same Projects.editor.json. The installed editor and both client documents match the source byte for byte and the editor parser opens all seven scenes. No new server patch, draft edit or live publication. The existing workshop integration needs GameServer 754 R2 on the separate server PC for the finished decorations.

The Donate tab shows complete, available bundles from the current project. It sorts single-item offers first and then alphabetically within each group. Icons show individual units eligible for hand-in. Moving a bundle leaves an empty cell when the stack runs out. Tap or click once for one bundle, or hold and drag on Android and drag with the mouse on Windows. Reverse the gesture on the bin to take one bundle back. Plus, minus and All apply to the selected item. Clear empties the bin. Back from review preserves it. Close discards it. Only final confirmation sends a donation, with counts in the original offer order. The screen never requests a bag sort, move or reservation.

The Android debug APK passed 242 focused tests and signature verification. The protected Windows Release passed 1,650 checks and the UI audit passed 594 captures. The first Windows run expected the remaining herb stack in the first slot even though the exhausted copper stack had occupied it. The corrected test requires the empty first slot and herbs in the second. The ten-item fixture now uses the server's Iron Bar ID and checks that each icon resolves. The corrected run had zero gate failures.

## What remains

Unfinished work includes the Great Guild Snowman and guild encounter, Frozen Toy Factory, future holiday providers and dynamic NPC news. Companion crowding and Christine's live speech remain open reports.

Live verification still covers real phone and mouse drag gestures, side-by-side presentation, staff and public access, workshop seeding, station minigames, full bags, concurrent requests, journal, guild totals, persistence and shutdown. Carry forward the tree reveals, lighting and payouts, instance Say, patrols, Snowgrounds and follower movement. No live credentials, production updater or real inventory were used.

## What's next

With 754 R2 and the staff season configured, craft two decorations on Android and note their bag slots. Drag one to the bin and back. Stage it again and close. Check quantities and positions. Reopen, confirm one, then check the remaining bag item, token cap, Spirit and journal on Windows. Verify seasonal recipes disappear after closing while leftovers remain. The Great Guild Snowman comes next, followed by Frozen Toy Factory.

## Festival Decorations in 0.0.163

Reference Android Alpha 0.1.221 (754), Game Editor 0.85.1 and server 754. The server installer accepts patch 752 or 753. After installing on the separate GameServer PC, add the decoration hand-ins to the same seasonal project in the editor and publish it for staff testing. No draft or live event has been changed automatically.

Look under Festival Decorations at the anvil, tailoring workbench, tanning station and alchemy station. Crafting awards a bag item. Bring it to the village tree to review and confirm your donation. The journal tracks delivered quantities. Closing the festival hides the station recipes while unused items remain in the bag.

The Release checks passed 1,647 assertions and the UI audit has 591 captures with zero gate failures. Android passed 241 selected tests. Server checks are isolated. See PORT-PARITY.md for the test scope, outstanding verification and next work.

## Great Frostlight Tree in 0.0.162

Use Android Alpha 0.1.220 (753), Game Editor 0.85.0 and GameServer 753 after 752. Install the server patch separately. Convert the scenery in Dungeon Editor → Project, preview and upload the village, then enable the matching Community project under Seasonal Events. Use dedicated staff characters for testing. Their event progress is separate, but materials and wallets are real.

Visitors automatically see unseen tree changes and the scheduled lighting. Click the tree to check Spirit, donate ordinary materials, review rewards and view personal and guild standings. Staff count toward the fixed population goal. The clock gates the lighting and gift claims. Kragthorn tuning is unchanged.

The protected Release build passed 1,640 checks across 588 UI captures with no gate failures. Android passed 217 selected tests. The extracted installer passed local source checks and 62 isolated rules assertions. See PORT-PARITY.md for the Windows audit, open work and two-client rehearsal. Deployment, real transactions and Android hardware checks are pending.

## Instance Say and patrols in 0.0.161

Use Android Alpha 0.1.219 (752), Editor 0.84.0 and GameServer 752 after patch 751. Player Say uses the active instance. NPC bubbles can appear even when the chat window rejects a line. In the editor, use Local speech to set the interval. Waypoints sets speed for a whole route or each approach. For patrolling enemies assign the same Fight together in encounter and give one leader a route. Members steer independently. Detection, pursuit and combat range use server positions. Publish changed maps with the event.

Release passed 1,633 checks with zero gate failures across 581 captures. Android passed 282 selected tests. Server checks are isolated pending installation and live verification. See PORT-PARITY.md for coverage and the test sequence.

## Snowgrounds visibility and NPCs in 0.0.160

The reference is Android Alpha 0.1.218 (751). Frosted edges limit live Snowgrounds action to the reference phone width. Offscreen arrows and score readouts use the clear area. This works with the existing server.

For NPCs, install GameServer patch 751 on the server PC. Use Editor 0.83.0 to set Local speech and select a placed NPC in the Dungeon Editor to add Waypoints. Reverse follows the route back and Loop returns directly to the starting waypoint along walkable tiles. Conversation holds the NPC for the entire instance until the last player closes. Publish the edited maps with the seasonal event. Merrick's custom lines use a separate Mercenaries.json export and API rebuild.

Release passed 1,624 checks and the audit of 581 captures had no gate failures. The installer was checked offline. Live cross-platform checks and the server build are pending. See PORT-PARITY.md for open issues and verification steps.

## Snowgrounds on Desktop 0.0.159 and Android Alpha 0.1.217 (750)

The full-window match uses WASD or arrows and mouse. The former joystick region accepts field clicks. Match tiles are capped at 48 logical pixels, so a larger display shows more terrain. The two clients draw bare snowball stacks. Pickup priority, aim and the map signs still use the same projected tile coordinates.

Android mirrors only the character inside a separately positioned frame. The terrain and players use one interpolated camera. The arena joystick copies the resolved dungeon HUD geometry and system insets. Authored dungeons and event villages now show the world gold and seasonal token panel, refreshed from progression on entry, resume, relevant interactions and return from the arena. No editor export, republish or server patch is required for these changes.

Verification passed 1,620 Windows Release checks, 580 captures with no UI audit failures and 253 selected Android tests. The 750 debug signing certificate matches 749. Phone animation, actual thumb placement and mixed-client play still need live verification. See PORT-PARITY.md for the test route.

## Independent followers on Desktop 0.0.158 and Android Alpha 0.1.216 (749)

The positions from 748 are now used at entry only. During normal travel each companion sets its own pace, steers toward the leader, slows as it nears a comfortable following distance and yields to nearby companions. On a U-turn you can pass the group. An assistant can briefly be ahead while you walk past. There is no rotating destination or compulsory return to a previous rest spot. Narrow corridors can still require single file.

From rest, the leader needs to move ten logical pixels from the last accepted position to prompt pursuit. Repeated small changes cancel out. Slow continuous walking accumulates. This threshold affects only how followers respond. It leaves player controls, presence, rewards and combat untouched. Their own steps and idle poses continue on individual clocks.

Check with two pets and four assistants. Nudge the joystick, stop, walk in a straight line, double back, go through a door and then wait a minute. Cross-check the other client as an observer. No new editor export, map release or server installation is necessary.

All 1,620 Windows Release checks and 238 targeted Android tests passed. The local preview left the production updater unchanged. On-device follow feel and multiplayer still need live verification. The measured movement comparison is in PORT-PARITY.md.

## Followers on Desktop 0.0.157 and Android Alpha 0.1.215 (748)

Pets and AI assistants follow the player's direction of travel. The two pets are closest. Assistants form two short staggered rows behind them. The group turns in an arc when you double back. While standing, followers take short walks, pause and play individual idle animations. Some cosmetic pets have an additional emote. Social rooms still show pets and party cards. The full group appears on the world map and in supported dungeons.

For a quick check, equip both pets and summon four assistants. Walk diagonally, reverse, pass through a narrow entrance, then wait a minute and resume after minimizing. Check spacing, animation and selecting a hire. Visual movement stays on the client. No new API, editor content or server patch is required.

The Release self-test passed 1,615 checks and the Android build passed 235 targeted tests. Assistant badges yield when blocked. Other labels can still crowd the group. A sudden reversal takes about half a second in the offline simulation. Device and multiplayer checks remain open. The local Windows build has not been published to the updater.

## Snowgrounds · Desktop 0.0.156 and Android Alpha 0.1.214 (747)

Open the updated Default draft in the Dungeon Editor. Select Frostlight Village (frostlight_bellrunner) and check Nell Snowcap, Snowball Marshal, at (17, 20). She stands one tile east and two north of the entrance. Send only the village to Test. Changing that revision ends current village runs and temporarily takes it out of public play. Check the placement in the test release and publish the village in game. Re-enter through Social → Frostlight Festival for matchmaking. The existing Arena 744 R2 server, other two zones, attached arena and festival schedule can stay in place. A schedule-only publication cannot update NPC placements.

Android reads the lobby artwork from its media pack and can show the menu without the decorative image. Both clients label the map pin Dungeon in authored runs and Location outdoors. Editor 0.81.1 adds + Snowgrounds inside Dungeon Editor. Use the Arena tab for spawn points, piles, breakable gifts, clocks and scores. The normal tile and prop controls edit the scenery. A score or clock occupies two cells, blocks shots and can be repeated. Save the content draft. In Seasonal Events, open the current Frostlight draft, choose Attach arena map, select the saved map, save and publish. Attach again after editing. There is no separate arena file to maintain. Use the village with its Frostlight 64 px atlas. Do not send the arena to Dungeon Testing.

Choose 1v1 Duel alone for public matchmaking or with one other human party member for a private challenge. Both must queue. Duel signs show character names and scores. Fully visible signs replace the corresponding HUD readouts. The default match lasts three minutes with 30 seconds of sudden death if tied. In a duel, freezing lasts up to four seconds and every hit scores. Leaving forfeits. The ordinary token cap and participation requirements apply and both players must have thrown. Practice remains free of rewards.

Enter the village through Social → Frostlight Festival. Talk to Nell and choose Services → Snowball Fight. How to play covers pickups, throwing, freezing, rescue, scoring, modes and tokens. Join the queue opens the mode picker. Each player selects a mode to start matchmaking. If the arena closes during the conversation, Nell tells you. The Dungeon button still contains the normal map actions. For two players, enter as a party and select Party practice. Press WASD or drag the joystick, release movement and click a nearby pile for an 850 ms pickup. Movement or a hit cancels it. Click in a direction to throw. Every opposing hit scores, including on ice. Stand beside a frozen teammate to rescue them. The results screen shows personal accuracy, freezes, rescues, distance and the server's token credit. Practice has no payout.

See PORT-PARITY.md for offline coverage and remaining verification. The separate server installation and publication remain manual.

## Frostlight Festival

Desktop 0.0.151 and Android Alpha 0.1.208 (741) move falling snow with the projected ground as the camera follows the character, pans or recentres. Yards use the clamped camera, including during furniture editing. The flakes keep drifting independently of the camera. No seasonal publication or server update is needed. The local Windows fixtures now include a fixed-time pan in addition to the earlier animation captures.

### Previous 0.0.150 release

Desktop 0.0.150 and Android Alpha 0.1.207 (740) give falling snow a bright white centre and a blue-grey edge over Frostlight terrain. The change applies automatically to the enabled outdoor zones. Weather intensity, timing and the event calendar are unchanged. The Windows world-frostlight and world-frostlight-drift captures now exercise the actual particle layer half a second apart.

### Previous 0.0.149 release

Desktop 0.0.149 and Android Alpha 0.1.206 (739) use 17 new village building pairs and six decorations per season. The player home and residences use stable garden or festival props within their plots. Services, guides and NPC routes are unchanged. Published art overrides the bundled buildings. The Frostlight world switch changes buildings and terrain together. The home and guild switches control outdoor yard cover. Setting the slider to zero keeps the artwork and stops the falling snow. The world flake count is 40% higher at the same slider value.

Windows places combat buffs beside the party nameplates and clears expired effects. Protected Release passed 1,600 offline checks and the 564-capture UI audit. Android passed 25 targeted tests. Neither local build has been published. No server patch is needed. Verify NPC and pet clearance on a populated village and compare five-player combat on both devices before rollout.

### Previous 0.0.148 release

Desktop 0.0.148 uses the existing public World Boss ritual endpoint. The Frostlight Idol, Cinder Lure, Hollow Standard and Skyward Seal now show a waiting message, surface blocked summons over the bag and prevent duplicate confirmation. If the outcome is uncertain, check the current World Boss and reopen the bag before another attempt. No automatic retry, server install, editor upload or Android update is required for this change. Android Alpha 0.1.205 (738) remains the reference. The local Release build is separate from the published updater feed.

Kragthorn's raid script runs on the server. The checked editor snapshot contains the seven spell keys in lookups but only Basic Strike on the boss and no server rules. The editor listing is incomplete. Do not add duplicate casts to the ordinary enemy rotation.

### Previous 738 release

Desktop 0.0.147 and Android Alpha 0.1.205 (738) show the server's adventure enemy levels. Select Assist on a tagged enemy to join the existing fight. Regular dungeons keep their fixed levels. Editor 0.79.0 can import ZIPs locally or request current server releases through Pull maps with a Manage dungeon releases code.

On the GameServer PC, apply Dungeon Sync 738 after Frostlight 737. Run Verify-DungeonSync.ps1 before rebuilding the API and Admin containers. Use a fresh dungeon code after restart. Already-corrected 737 maps stay in place. See PORT-PARITY.md for verification and remaining tests.

### Previous 737 release

Desktop 0.0.146, Android Alpha 0.1.204 (737) and Editor 0.78.4 use the Frostlight 737 map set. Social lists Friends, Guild, Party, Guild Hall, The Tavern and Frostlight Festival as access allows. Solo players and party leaders can start travel. Use the northern village route for Forest and the eastern route for Market. Approach within two tiles and click the arrow or label. Location offers nearby routes and Leave Dungeon. Santa's daily follows the party across maps. All nine Forest hostiles support manual engagement. Depleted resources disappear while unavailable. Merry uses the standard vendor and purchase review with Frostlight Tokens.

Windows Release passed 1,561 offline checks and Android passed 266 targeted tests. On the separate GameServer PC apply and verify the 737 package before rebuilding the API. In the editor open the updated Frostlight Festival.draft.json, keep staff-only access and use Publish Frostlight to send all three maps to Test. Start a fresh visit. See PORT-PARITY.md for remaining checks.

## Linked adventure maps

Desktop 0.0.141 and Android Alpha 0.1.197 (730) share the Editor 0.77.1 mining and herbalism artwork on world maps, radar, automatic dungeon markers and surveys. Custom marker images are preserved. The Release build passed 1,556 offline checks. Device comparison and live gameplay are pending.

Frostlight Forest connects to the village at (16, 4). Return at (24, 31). Use the existing Finder and Location travel actions. Clients clear queued movement and request the destination package on a server-confirmed transition. Live testing requires the existing AdventureServer patch, three world material records and the village, market and forest exports at the same stage. The local build has not been published.

## One Windows build command

Run [_deploy/Build-Website.cmd](_deploy/Build-Website.cmd) to build the MSI, portable ZIP and signed Release Manager feed together. Only MSI and StandAlone are public downloads. Transfer the ZIP from _deploy/ReleaseManager privately to the server PC. See [_deploy/README.md](_deploy/README.md) for the checks, output paths and unattended options.

The unattended run passed all three output checks, 1,553 Release tests, 552 capture checks and the local feed rehearsal. No live changes or server patch were required.

### What remains

The build performs a local rehearsal. The server audit and publication remain manual. Trusted publisher signing and the installed upgrade, cancellation and removal checks are still pending.

### What's next

Verify the installer on a test PC and select the extracted Feed folder in Release Manager on the server PC. After the separate housing handoff 727, verify visitor updates and proceed to guild editing.

## Setup completion and Windows feed

Desktop 0.0.138 introduced the build completion message and a separate Finish screen after a successful MSI installation.

Keep artifacts/Windows-0.0.138/IRLMMO-ServerFeed-0.0.138.zip private for Release Manager. The signed minimum remains 0.0.86. All 1,553 Release tests and 552 captures passed their gates. Transfer validation and publication to a temporary local Release Manager passed. No live publication or server code change.

### What remains

Full interactive install, upgrade, cancel and uninstall checks on a Windows machine remain open. Trusted publisher signing is deferred. Outstanding gameplay and housing checks are tracked in PORT-PARITY.md.

### What's next

Upgrade a test copy of 0.0.135 and verify Finish, the Start shortcut and the new compass. Run the fresh release audit on the server PC before publishing. Resume cross-device yard placement testing and guild editing after handoff 727.

## Compass icon

Desktop 0.0.137 and Android Alpha 0.1.195 (728) use the globe compass. Game Editor 0.76.0 has a silver gear on the globe. Windows embeds the icon in both the executable and the WPF window. Android uses an adaptive launcher icon. No server or content update is needed for the icons.

The Release desktop run passed 1,553 tests with 552 captures and zero UI gate failures. The Android debug APK built and its signature verified. The editor adds five map tools. See the Game Editor map-building guide for the workflow.

### What remains

The clients have not been published. Check the icons on a device and in Windows after upgrading, including existing shortcuts. The previous housing handoff, guild permissions, placement overlap and cross-device checks remain open. See PORT-PARITY.md for the verification gaps.

### What's next

Compare the installed icons with round and square masks and at small Windows sizes. Resume the yard placement and reconnect checks after server handoff 727, followed by guild editing and permanent seasonal rewards.

## Front-facing yard walls

Windows 0.0.136 follows Android Alpha 0.1.194 (727) and Game Editor 0.72.1. The nine Frostlight hangings can snap to solid, front-facing sections in the starter yard, expanded yard and guild courtyard. Drag to place, use the turn controls to switch sections and use the fine controls to adjust the hanging. Furniture Workshop exposes the environment in Rules. Doors, windows, gates and open rails have no mounts.

The local Release build passed 1,553 tests and 552 UI captures with zero gate failures. Android passed 3,500 tests. Server handoff 727 supersedes 726. Apply it before testing live saves or visitor updates. No feed or website package was published. See PORT-PARITY.md for remaining checks.

## Fine placement and website downloads (Windows 0.0.135)

Editor 0.72.0 is installed. Windows 0.0.135 and Android Alpha 0.1.193 (726) read positioning from matching catalogues. Set independent rotation and fine placement controls, horizontal and vertical limits, step, overlap, collision, drawing layer, snapping and support area in Furniture Workshop. Nine tabletop props ship with the catalogue. Limited offsets default to 2 cm steps capped at 25 cm. Free movement rebases on the nearest 5 cm anchor. A parent carries its contents, and removing a loaded support is blocked. Keep the existing 479-entry inventory pack.

Double-click [_deploy/Build-Website.cmd](_deploy/Build-Website.cmd) for a standalone x64 folder, ZIP, per-user MSI and hashes. See [_deploy/README.md](_deploy/README.md) for prerequisites, verification and optional Authenticode signing. This build is unsigned. The installer was extracted and verified offline. No live install or upload was performed.

Release passed 1,545 Windows tests, 550 UI captures and 3,499 Android tests. Server support is required for adjustments and attachments. See PORT-PARITY.md for live checks and outstanding work.

## Earlier builds

**Windows 0.0.134 | Android Alpha 0.1.192 (725) | Editor 0.71.1**

Festival lights, crystal lights and evergreen garlands follow the side wall with inward-facing drops. Picking and selection use the same projection. All 1,544 Windows checks, 549 UI captures and 3,498 Android tests passed. All 12 Android packs are unchanged. NuGet vulnerability data was unavailable (NU1900). No server update or release for this fix.

### What remains

Phone and live visitor checks are pending. Server placement enforcement, grants and guild permissions are separate work.

### What's next

Compare both strings from owner and visitor accounts after reconnecting in the Expanded Cottage. Follow with guild editing after server permissions are available.

**Windows 0.0.133 | Android Alpha 0.1.191 (724) | Editor 0.71.0**

Wall decorations snap to the nearest free wall span in the two cottages. The editor and clients project side views from the front sprite and use the existing arrows to switch walls. The interiors catalogue also maps six guild rooms. Local tests passed 1,534 Windows checks, 548 UI captures and 3,497 Android tests. NuGet vulnerability data was unavailable (NU1900). No live release.

### What remains

The server owns grants, validation and guild editing permissions. Live persistence, touch interaction, lighting and frame timing need side-by-side verification.

### What's next

Verify a wreath transfer with a visitor on staging, reconnect and compare both clients. Follow with guild furnishing controls and permanent seasonal rewards.

**Windows 0.0.132 | Android Alpha 0.1.190 (723) | Editor 0.70.0**

The permanent interiors pack adds 37 designs including nine wall hangings and nine rugs. Six original furnishings now face four ways. Inventory and shop icons keep the original artwork. Windows passed 1,524 checks and the 546-capture UI audit. Android passed 3,496 tests. NuGet vulnerability metadata was unavailable (NU1900). No live release.

### What remains

Wall art faces forward with a raised floor anchor. Automatic wall attachment and guild editing permissions remain open. Live placement, persistence, performance and light levels need a device comparison.

### What's next

Import the definitions on staging, grant test items, then move a wreath above a bench and rotate a bed on both platforms. Compare the same room after reconnecting. Follow with guild furnishing permissions and permanent seasonal rewards.

**Windows 0.0.131 | Android Alpha 0.1.189 (722) | Editor 0.69.1**

The furniture renderer reads per-design brightness from the interiors catalogue. Existing designs keep 100%. Zero hides the halo while the painted sprite remains visible. The editor supports categories, combined filters and a Light tab. Categories stay in the editor draft. Windows passed 1,521 checks and the 546-capture UI audit. Android passed 3,495 tests. NuGet vulnerability metadata was unavailable. The live feed is unchanged.

### What remains

Verify edited lights on devices with live placements once the server supports the new furniture. Guild editing permissions and reward definitions remain separate server work.

### What's next

Compare the same lantern at 0%, 50%, 100% and 200% in the editor, a physical Android client and the Windows client using one staged catalogue. Then verify guild placement and seasonal furnishing rewards after the server import.

## Previous furniture update

**Windows 0.0.130 | Android Alpha 0.1.188 (721) | Editor 0.69.0 | Furniture & Decorations**

The permanent interiors pack includes 38 designs with four upright views each. The Sunkeeper lantern has four diagonal views with a fixed base. Existing flat items retain their 15° rotation steps. Use the editor's Starter Cottage to compare a design with the original chair and table before staging art.

The Release build passed 1,516 offline checks and the 546-capture UI audit. Android passed 3,493 tests. The NuGet vulnerability service was unavailable during the Windows build. No release was published. Next, import the server definitions on staging and verify placement, rotation, ownership, item links and reconnects on both platforms. Guild permissions and gameplay rewards remain server work. See PORT-PARITY.md for coverage.

## Previous outdoor preview

**Windows 0.0.129 | Android Alpha 0.1.187 (720) | Editor 0.68.0 | Local seasonal preview**

An eligible client can fetch one verified temporary outdoor pack, render snow and substitute village or yard art. A season ending clears the temporary cache while earned items remain available. The editor ZIP passed an offline check with all 20 outdoor assets. Windows passed 1,511 checks including that sample and the UI audit. Android passed 3,491 tests. The regular content feed is unchanged.

### What's next

Review the Christmas authoring workflow before choosing the first activities.

### What remains

The server must import the definition, serve packs, control schedules and enforce gameplay rules. Test live weather and cache expiry on both platforms. See PORT-PARITY.md for coverage and limitations.

## Previous indoor equipment update

**Windows 0.0.128 | Android Alpha 0.1.186 (719) | Editor 0.67.5**

Dungeon actors now use the run's equipped appearance when available, then the matching human party member's equipped appearance, then the legacy saved outfit. Party updates refresh existing actors. Android also uses the party look for Tavern members. Both builds include dungeon confirmation and the current custom equipment art. The desktop client still uses the reviewed 479-image inventory pack.

The local Windows Release build passed 1,506 offline checks and the UI audit. Android passed 3,489 unit tests. The next live check is a mixed-platform dungeon party changing equipment after arrival. See PORT-PARITY.md for test coverage and remaining server verification.

## Previous dungeon confirmation

**Windows 0.0.127 | Android Alpha 0.1.185 (718) | Editor 0.67.5**

The dungeon queue shows party size and human readiness separately. Queueing confirms the leader. Every other human gets a role and participation prompt when the server requests confirmation, including players with one eligible role. Close defers the decision. Choose role on the queue panel reopens it. Leave party asks for confirmation before sending a personal withdrawal. AI occupy seats without needing consent.

The server owns premade eligibility, recruitment and travel. The cross-platform check is to queue Test Dungeon with two humans and three AI outside the suggested role mix, verify 5/5 and 1/2 ready, then confirm and check that both humans enter the same instance. See PORT-PARITY.md for offline coverage and live gaps.

## Previous party invitations

**Windows 0.0.126 | Android Alpha 0.1.184 (717) | Editor 0.67.3**

Select a nearby player and choose **Invite to Party** on the radial menu beside **Inspect**. A failed inspection with HTTP 500 no longer hides that action. The party server checks eligibility and creates the party if needed. Social remains available separately. The inspection service still needs live verification.

Windows passed 1,503 offline checks and the UI audit. Android passed 3,484 unit tests. The existing 479-image inventory pack remains in use. No public update was published. See PORT-PARITY.md for the two-player test.

## Previous appearance workshop 0.0.125

The local workshop adds 16 seasonal looks, two-layer creature effects, colour transitions and palette variations. In the editor open **Asset Library → Appearance sandbox** to preview clothing, weapons, a coating, one pet and up to two enemies. Use **New variation** on a creature or **Import artwork using this template** on equipment. In an animated hand preview choose Fire and enable **Handles**. Drag the turquoise ends along the blade and the gold control to bend the flame. Use the timeline, single steps and quarter speed to check attacks.

The protected Windows Release passed 1,502 offline checks. Android passed 3,474 debug unit tests. No live or device comparison was run. Rebuild and version-gate the new 53-entry avatar packs before publishing. See the workshop section of Equipment-Profiles-Server-Handoff.md. The server runs separately.

## Previous appearance studio 0.0.124

Open Character, then click the avatar or Appearance studio badge. The local display settings limit cosmetic effects and can hide remote map and visitor effects. The character collection and item coating controls require server choices. See the Pass 3 section of Equipment-Profiles-Server-Handoff.md in the GameEditor project. Clients never calculate or grant bonuses.

In the editor use Asset Library, LayerLab and an original piece of equipment. Open its preview and select Import artwork using this template. Choose a rigid part or an existing mesh, fit the new image over its silhouette and preview the animation. Saving allocates a custom style and backs up the prior sources. It does not create a game item. Use the item editor to assign the new worn style. After each import sync and rebuild both clients, review the packs and confirm client compatibility before enabling live references. The supplied right hand candy cane and left hand wreath both use index 1000 in their respective slots.

## Previous alignment update 0.0.123

Effect alignment adds optional clockwise rotation and a separate length for weapon fire. Sync-Content imports both the Android rig and the editor's WPF creature painter. The editor stores picker colours as the existing RGB strings. The server handoff describes worldEffectAlignmentV1. This update changes presentation only.

Animated equipment uses the Android VisualFx.java and EquipmentDyes.java helpers inside the existing avatar renderer. Sync-Content also imports ActorEffect.cs from the editor to draw creature effects over Windows sprite frames. Build with Build-Desktop.ps1 -Test to sync the catalogue, refresh the editor preview runtime and verify protected Release output. No player-facing purchase or use action is enabled here. Server-resolved appearances and combat bonuses require the GameServer work described in the editor's Equipment-Profiles-Server-Handoff.md. See PORT-PARITY.md for coverage and remaining checks.

Equipment profiles v1 add tint, accent and pulse to the existing avatar renderer. Sync-Content compiles the Android EquipmentDyes helper with AvatarRenderer. No local item authoring or purchases are enabled in the game. The normal build produces the Java runtime and Windows avatar pack used by the editor's optional local animated preview. See PORT-PARITY.md and the editor's Equipment-Profiles-Server-Handoff.md for verification and the server dependency.

## Previous network update • 0.0.120

This local build reduces repeated world, movement, party and combat requests. Windows keeps the initial fight snapshot while joining realtime combat. A failed join or a missing first snapshot triggers HTTP recovery. Android keeps checking creatures during nearby hostility while refreshing the rest of the world less often. Both versions use the existing server contracts.

## Measuring client traffic

- On Windows press **Ctrl+Shift+F12** once to start, then again for each CSV snapshot in `%LOCALAPPDATA%\IRLMMO\Traffic`. On Android open **Settings → Troubleshooting → Show nearby-player diagnostics** to start and reopen it to read totals. Share only the traffic section. The existing player diagnostics include character details.
- Counters are off until activated and restart with the process. They stay local. Take a reading before and after a fixed route and subtract. Compare 60 seconds stationary, walking, crossing a cell and standing near a hostile event, followed by a fight and return on the same character. Check server encounter timing and one inventory receipt for each gather.
- Each HTTP category reports responses, decoded body bytes, starts and non-2xx responses. Starts without a completed response include in-flight, interrupted and cancelled requests. Hub and scheduling rows are counts. Names ending in Ms or _MS are elapsed milliseconds. Windows combat readiness measures preparation after the session response. Android measures the whole bootstrap. Byte totals exclude SignalR, headers, compression effects, assets and media. Use a separate network measurement for bandwidth.
- The earlier ZIP, website and installer described below are unchanged. No server installation or publication is included.

**Windows 0.0.119 | Android Alpha 0.1.175 (708) | Editor 0.63.2**

Click a nearby herb patch or ore vein once to start gathering. Releasing off the node or losing mouse capture cancels the click. After a lost response, click the same node to recover the saved request. The original action and interaction session are reused.

Use the first-install ZIP under artifacts/Windows-0.0.119 for local testing. Keep its signed server feed private for Release Manager on the server PC. The previous website and MSI remain on 0.0.118. This client fix requires no game server update. See PORT-PARITY.md for verification and live checks.

**Windows 0.0.118 download package · Android Alpha 0.1.175 (708) · Editor 0.63.2**

Preview artifacts/Website-0.0.118/index.html locally. For hosting, extract the contents of artifacts/IRLMMO-Website-0.0.118.zip at the site root, preserving art/ and downloads/. Test the unsigned MSI before distributing it. The Windows Desktop Runtime 9 x64 and Java 21 on PATH or JAVA_HOME are separate prerequisites. The MSI targets the current user's local Programs folder and adds a Start menu shortcut. The alternative first-install ZIP in artifacts/Windows-0.0.118 should be extracted to its own folder. Launch IRLMMO.Desktop.exe there.

Keep the separate IRLMMO-ServerFeed-0.0.118.zip private for Release Manager on the server PC. No server patch is needed. Offline release verification uses the SDK audit fixture. The server must still complete its own fresh scan for a live publication. See Tools/DownloadPage and PORT-PARITY.md.

**Windows 0.0.118 · Android Alpha 0.1.174 (707) · Editor 0.63.2**

Close the previous client and run Launch-Desktop.cmd. Open Dungeon Finder at the Tavern Wanted Board for published dungeons and any Test or Pre-Release entries the server allows. For staff boss controls, select your own character outdoors and choose Admin → World Bosses. Players still have the Wanted Board and summon alerts. Android also retires fixed test locations and clears the saved override on world startup. No server patch or content export is needed for these changes.

The Windows Release passed 1,445 offline checks and the UI audit. Android passed 306 focused checks. See PORT-PARITY.md for the wider Android failures and outstanding live checks.

## Earlier builds

**Windows 0.0.117 · Android Alpha 0.1.173 (706) · Editor 0.63.2** supports staff invitation acceptance after sign-in. Enter the privately issued code, verify the role and authenticator and save any new recovery codes. Skip leaves the invitation pending. After activation sign in again to use the role.

The standalone Admin portal patch adds /Account/Invitation and links on both login and staff invitation issuance. Portal verification can end an active game session. Install on the GameServer PC, pass the .NET 10 checks and rebuild only irlmmo-admin. Windows passed 1,444 offline checks and the separate .NET 9 Razor fixture passed 14 checks. See PORT-PARITY.md for remaining live checks.

**Windows 0.0.116 · Android Alpha 0.1.173 (706) · Editor 0.63.2** checks the server roster after Summon and keeps confirmed party cards through System → Enter Test Dungeon. Entry shows progress or a reason for a blocked attempt. No new server patch or content export is required.

Run Launch-Desktop.cmd after closing the previous client. With a free party slot, summon one healer and confirm the card appears and follows you into the Test Dungeon. The protected Release passed 1,440 offline checks and the UI audit. Live staff access and party timing still need verification. See PORT-PARITY.md for coverage and outstanding work.

**Windows 0.0.115 · Android Alpha 0.1.173 (706) · Editor 0.63.2** fits the Test Dungeon exit to the painted south doorway without changing the map. Windows keeps a full queue of movement predictions, resets after pauses, handles zoomed arrival effects and selects the nearest eligible object. Party portraits carry over while a new skin loads for the same character. Movement speeds, zoom, fog and nameplate size are unchanged.

The protected Release passed 1,439 checks with zero UI gate failures. The Sam's Town grass probe found no gaps in 96 software frames. Android passed 244 of 245 selected tests with the existing authentication fingerprint mismatch. The editor passed its 26-pack preview. No new server patch or dungeon re-upload. Real network latency, on-device presentation and private rollout checks remain. See PORT-PARITY.md for the movement checks and follow-up work.

**Windows 0.0.114 · Android Alpha 0.1.172 (705) · Editor 0.63.1** recovers completed gathering attempts in the same dungeon run after interrupted replies. Return with the same character and entry route. The client checks the saved action automatically when safe. Tap a resource to retry. Partial strokes are discarded. The server decides the reward.

Patch Notes shows the active pack revision. Release Centre compares the last local Windows build, revision and time with the last verified feed. Android displays its selection on-device. No new server patch. The protected Windows build passed 1,434 checks, the editor preview checked 26 packs and 191 of 192 selected Android tests passed. The existing authentication fingerprint mismatch remains. See PORT-PARITY.md for live checks, release requirements and the movement roadmap.

**Equipment Visuals R5 integration** uses existing Windows 0.0.113 and Android 704 support with Game Editor 0.63.0. Deploy the one-time R5 API patch over World Creation R4 to publish assignments. No runtime or pack update is needed for existing layers. The protected Windows application passed the local release rehearsal, including a resumed download through the API file handler. Production signing, actual release distribution and live verification remain pending.


**Alpha 0.0.113** follows Android Alpha 0.1.171 (704) and Game Editor 0.62.0. Interrupted full application downloads can resume from the retained prefix. A server returning the complete package restarts the download. Verification and launch checks still precede activation. No new GameServer installation is required.

Use PowerShell 7 for Build-Desktop.ps1 -Test. After the protected build, self-test and UI audit, it records a local 13-pack preview under artifacts. The companion editor labels this separately from the Windows release baseline recorded by New-WindowsUpdate.ps1. The preview cannot enable signing. See PORT-PARITY.md for offline results, remaining checks and release order.

## Prior release 0.0.112

**Alpha 0.0.112** follows Android Alpha 0.1.171 (704) and Editor 0.58.0. Merrick's room avatar and dialogue portrait now use the published appearance after the tavern roster refreshes. Older servers retain the default bartender. Install World Publishing R2 on the GameServer PC and deploy the API to enable the new look. No content pack rebuild is needed. See PORT-PARITY.md for fixture results and outstanding live checks.

## Prior release 0.0.111

**Alpha 0.0.111** follows Android Alpha 0.1.170 (703) and Editor 0.57.2. Dungeon nameplates and role badges use the regular map size while actors and terrain keep the 20% zoom. Nearby two-tile wall corners stay readable with the existing R3 exploration data. No new server or editor change. Windows Release and targeted Android checks passed. See PORT-PARITY.md for the wider Android failures and live checks.

## Prior release 0.0.110

**Alpha 0.0.110** follows Android Alpha 0.1.169 (702) and Editor 0.57.2. Authored dungeons use 20% zoom over the original, screen-aligned terrain and persistent party portraits during vitals refreshes. No additional server or editor change. Both clients passed offline checks. Live phone testing remains open. See PORT-PARITY.md for the test report.

## Prior release 0.0.109

**Alpha 0.0.109** follows Android Alpha 0.1.168 (701) and Editor 0.57.2. The party sight radius follows the room perimeter and fills in behind pillars. A separate wall layer shows the outer trim, including corners. Both the world and the expanded map have a softer fade. No map edits are needed to upgrade existing fog. Use the cumulative IRLMMO-Dungeon-Interactions-Server-R3.zip on the server PC after Dungeon Releases R3. Deploy only the API after the installer succeeds. See PORT-PARITY.md for tests and remaining checks.

## Prior release 0.0.108

**Alpha 0.0.108** follows Android Alpha 0.1.167 (700) and Game Editor 0.57.0. Authored dungeons have a 50% closer camera, shared tile edges, player-sized rescues at default scale, soft party sight and optional fog-free rooms. The toolbar and compass stay at HUD size. Editor 0.57.0 is installed locally and supersedes the 0.56 launcher below.

Install IRLMMO-Dungeon-Interactions-Server.zip after Dungeon Releases R3 on the GameServer PC. Deploy the API after the installer passes. This enables two-tile interactions, three-second default rescue fades, circular sight and room reveals. In Explore set Party sight radius to 1 through 24 tiles. In Rooms select the named room, check No fog in this room and use Send to Test. The party remembers it after first entry. Use zero sight radius to show the entire dungeon. See PORT-PARITY.md for offline coverage and pending checks.

## Prior release 0.0.107

**Alpha 0.0.107** follows Android Alpha 0.1.166 (699) and Editor 0.56.0. Tap a nearby node to gather, Phil to talk, or a chest or rescue to interact. Mercenary contracts respond on the body. The overworld compass is shared with authored dungeons. Location still opens the large map. Travel markers use map props. The protected release passed 1,425 offline checks. See PORT-PARITY.md for the Android fingerprint failure, release verification and remaining live checks.

Close the editor and run Update-Editor-056.cmd in the project root, then use Send to Test for the updated chest. For simultaneous access, install IRLMMO-Portal-Sessions-Server.zip on the server PC after Dungeon Releases R3 and any planned Navigation R2 patch. Deploy the API first and Admin second after the installer succeeds. Sign back in. Owners can edit Concurrent portal access in Roles. The same account can use the portal alongside either Android or Windows.

## Prior releases

**Alpha 0.0.106** follows Android Alpha 0.1.165 (698) and Editor 0.54.0. The one-time IRLMMO-Dungeon-Releases-Server.zip installer supersedes the previous Test Dungeon update. Run it on the GameServer PC after Dungeon Gathering and deploy both the API and Admin portal after tests pass. The server seeds Test revision d56e0361. Owners grant testing or release management through Roles > Dungeon testing. Use Send to Test in the Dungeon Editor with a one-hour portal key. A changed export replaces that ID, ends its runs and returns it to staff testing. Compare the floating panel revision with the editor receipt after entering via staff or the Wanted Board. Managers can stage or publish from the panel. Test with dedicated characters because rewards are real. Offline release checks passed. Live installation and device comparison remain pending.

**Alpha 0.0.105** follows Android Alpha 0.1.164 (697) and Editor 0.53.0. Install IRLMMO-TestDungeon-Update.zip on the GameServer PC after Dungeon Gathering. Finish active runs before deploying. The verified staff shortcut and Dungeon Finder now read the same server-selected map. Staff progress is private and temporary, with real rewards. The previous server still serves the older staff experience. The new server requires an updated client for staff entry. No import or database migration is needed. Turn in Kill Bob to Phil to reveal the upper chest. Run the usual protected Release tests with IRLMMO_TEST_DUNGEON pointing to a filtered entry response to exercise the real map, or omit it to use the offline marker fixture.

**Alpha 0.0.104** follows Android Alpha 0.1.163 (696) and Editor 0.53.0. In an authored dungeon choose Location → Gather. Use the overworld pickaxe or sickle to complete three strokes. The receipt lists the score, server-selected materials and profession XP. The server enforces the tool, level, range, personal or shared charges and map timer. Install Dungeon Gathering after Harvest Radar on the GameServer PC. Published Mining and Herbalism nodes now use world rewards automatically. Republish nodes with other professions after changing their profession in Selection. See PORT-PARITY.md for offline tests and live checks.

**Alpha 0.0.103** follows Android Alpha 0.1.162 (695) and Editor 0.52.0. Rescue and Quest item placements can show a generated adventurer, an existing NPC avatar, an item icon or a tile. Use Location to rescue or collect. The object fades on confirmation if configured, leaves the radar and returns at full opacity on server respawn. Re-export and republish edited dungeons. The existing Dungeon Quests and Harvest Radar server supports this release. Offline checks passed. Live party timing and phone comparison are pending.

**Alpha 0.0.102** follows Android Alpha 0.1.161 (694) and Editor 0.51.1. Install Harvest Radar after Dungeon Quests on the GameServer PC. Existing published maps can stay in place. The compact and expanded dungeon maps show the overworld ore and leaf icons for learned Mining and Herbalism. Harvested nodes disappear until available. Personal nodes disappear only for the gatherer. Shared nodes disappear for the party. No harvest countdown is shown. Older servers supply no contacts, so updated clients hide harvest radar icons until the server is updated.

**Alpha 0.0.101** follows Android Alpha 0.1.160 (693) and Editor 0.51.0. Use Location to rescue an NPC or collect a quest item. The dungeon tracker and Quest Log show the steps for a local task and matching tracked world quests. The party can use a timed placement again after the server resets it. Install the Dungeon Quests server patch after Editor Pass 3 on the GameServer PC before using format 9 exports. No update to existing maps is required. See PORT-PARITY.md for offline coverage and live checks.

**Alpha 0.0.100** follows Android Alpha 0.1.159 (692) and Editor 0.50.1. Place a Wooden, Rock or Portcullis gate in the opening of a North or South stone doorway. The leaf follows the taper of the painted wall. Existing gates in matching frames fit automatically. Freestanding and custom art keep their previous rendering. No additional server patch or re-export is required for this adjustment.

**Alpha 0.0.99** follows Android Alpha 0.1.158 (691) and Editor 0.50.0. Location provides treasure, gathering, rescues, objective counts and timed Roll / Pass. Door presets use the same painted atlas, rotation and collision timing as Android. Install the Pass 3 server source after Pass 2 before publishing format 8. Keep all full dungeon exports on the server. See PORT-PARITY.md for the Release checks and live verification list.

## Earlier builds

**Alpha 0.0.98** targets Android Alpha 0.1.157 (690) and Game Editor 0.49.0. Authored dungeon runs now receive explored terrain, named-area music, moving doors, visible markers and authorized actions from Editor Pass 2. Use Location to open the map, use a nearby object, travel or return to a checkpoint. The local avatar and its assistants follow accepted travel. Human players move independently. The expanded map fits the party's explored extent. See PORT-PARITY.md for fixture coverage and remaining live checks.

**Pass 1** shipped with Windows 0.0.97 and Android 689. The shared Finder and Progress documents support type selection, optional in-progress join, minimum start and achievement art. The server update is manual and pending. See PORT-PARITY.md for validation and known gaps. Release Manager is now 1.3.0. Geoff confirmed pink and cyan effects on both clients after the shared 6.63 MB update. Live restoration of the bundled effects awaits confirmation.

Launch-Desktop.cmd starts the local Release executable. Local builds now include the approved public verification key from ReleaseTool/WindowsRelease.public.pem. Keep its exact bytes and WindowsRelease.sha256 together in Git. The build checks the fingerprint before compiling. No signing directory is required for local development. The launcher checks the signed feed before login, ignores older releases and only accepts content for its own version. Start the new client once to get the new updater. After that, signed game content switches at login, including when returning to login from an active session. Executable updates still use the separate installation flow.

### What remains

Verify the live restore and party healing. Deployment of refreshed server images, signing backups, storage cleanup, supplier terms, crowded dungeon labels and earlier gameplay gaps remain open. Desktop alerts are deferred.

### What's next

Editor expansion Pass 2 begins with connected areas and entrance validation. The R2 source and dependency update passed all 81 selected server tests. Open Security in Release Manager 1.3.0 and choose Scan now to check the actual checkout. A fresh audit also runs before every publication and version change. Moderate or higher findings and incomplete scans block changes. See [START-HERE.txt](ServerPatch/Manager/START-HERE.txt) for the separate Docker rebuild and runtime checks. Windows dungeon presentation follows server validation.

## Version requirements

Extract IRLMMO-ReleaseManager-1.3.0.zip into a fresh folder on the server PC and keep the existing keys and feed. Under Publish & versions, check the pending label and saved values. The Android content target comes from the signed catalog. Confirm that version only if it is available to players on Google Play. Choose Recommend or Require on the appropriate row, then Validate and Apply levels. Both edited rows are saved together. Use Refresh to discard pending changes. No restart is needed.

## Shared game content

Use matching builds and catalogs. For this test, export Android 688 with the new code and prepare the Windows 0.0.96 release. The older 687 and 0.0.93 test packages target different builds. Keep the existing version levels and keys. The working content API needs no patch.

Under **Game content**, select the prepared ZIP without extracting it. Verify both targets and the changed packs. Publish, test delivery and return to sign-in on each client. Windows checks at launch and on sign-out. Android checks after authentication and the Play gate. Choose Download to use verified changes in the same session. Later or a failed verification keeps the current resources. A signed restore or a fully cached selection can apply silently. No mid-fight switches occur.

For a live rehearsal, warm the old art, audio and effects first. Leave both processes running. Publish a visible change, sign out and back in, and check the first fight, inventory, map, menus, UI sounds and soundtrack. Repeat with a higher revision restoring the original content. Expect no download on a full restore. Also test Later, an interrupted transfer, retry and backgrounding Android during verification.

For subsequent updates double-click **Prepare-Game-Content.cmd** on the build PC. Review any changed source pins before approving. Transfer the one output ZIP and repeat **Game content**. It includes both signed catalogs and only the changed packs relative to each bundled build. Unchanged bytes are stored once by SHA-256. Every revision describes the entire desired set of overrides. An empty set restores the bundled assets. Test download checks the manifest and samples each piece for each platform. Publishing content leaves version requirements unchanged.

The build PC keeps the original Play documents under `artifacts/Play-<version>`, verified against the matching Android baseline. Keep that backup with the original build. Preparation uses the Android Java packers and updates only the UI entries in that document pack. The Windows layout archive cannot replace client settings or game data. Keep existing media keys, sheet dimensions, document names, node IDs, kinds, order, conditions and bindings. New runtime behavior still needs a client build. Use Prepare-Android-Update.cmd for Android alone, or New-GameContent.ps1 -WindowsOnly for Windows. Sign a fresh revision when restoring earlier artwork. The [Android setup notes](ServerPatch/Android-Content-686.md) cover first-time key trust and the Discord environment.

## Current release and distribution

Desktop 0.0.90 is the last confirmed public release. The signed 0.0.93 handoff adds shared content and clearer HTTP download errors. Skip the intermediate 0.0.92 rehearsal candidate.

- **Windows** — extract IRLMMO-ServerFeed-0.0.93.zip on the server PC. In Release Manager 1.3.0 select Feed, validate and publish when ready. The signed minimum stays at 0.0.86. For a new local installation extract IRLMMO-Desktop-0.0.93.zip into an empty directory after publishing. No key change is required.
- **Server** — if Dungeon Privacy 088 is already installed, extract IRLMMO-DungeonMovement-089.zip separately, run Install-and-test.cmd, then deploy the API normally after tests pass. The movement update and the two HUD corrections can be tested independently. Existing authoring ZIPs stay private on the server.
- **Android** — run your normal signed Play release build. Check the internal test track for login, world map, pets, chat, voice and dungeon combat before raising the minimum. Keep the exact R8 mapping for each release privately. The local verification bundle was built only for testing.
- **Development** — Debug and routine unsigned builds retain readable code. Android release enables R8. Windows signed releases and Build-Desktop.ps1 -Test rename private methods using the .NET SDK. New-WindowsUpdate.ps1 checks the published DLL and keeps the version's crash lookup under artifacts/private-maps, outside both ZIPs. Keep these files with private release records. Only distribute the appropriate ZIP.
- **Play check** — the minimap shows unread mail, or ! if only unclaimed items or Gold remain. Clicking the badge describes how to collect it at Home. Watch the enemy target ring when it switches between a class pet and a player and when a cast chooses a different target.

Keep full dungeon exports on the private server. The 088 filter applies to every dungeon sent by the current Finder. Future routes must apply the same filter. Adding new player-visible fields requires coordinated server and client support.

For graphical publishing, keep the extracted **IRLMMO-ReleaseManager-1.3.0.zip** folder on the server PC and double-click IRLMMO.ReleaseManager.exe. [START-HERE.txt](ServerPatch/Manager/START-HERE.txt) covers setup, validation, publication, history and version changes. The same 086 installer is included. Skip the installation step if already deployed. For a new signing key, compare the displayed SHA-256 against Public-key-fingerprint.txt on the signing PC.

Use **Test download** after publishing and before raising the minimum. It checks the active signed manifest and reads the ZIP header through the local API and public URL. If both the ZIP and version routes return 404 locally, confirm the running API includes 086. Installing source alone leaves the old container running. Deploy the updated API once if needed. Routine feed publications require no restart.

For signed full-client updates and server version controls, see [Windows-Updates-086.md](ServerPatch/Windows-Updates-086.md). Local development still works without a release key.

## World, interior, interface and audio packs

Run the complete local Release build from Launch-Desktop.cmd. Android Studio can build Android normally. The clients bundle six new archives for the world, interiors, crafting, interface, music and effects. A matching media.index ships with the client. A DLL-only update cannot deliver this release. No live server action is required.

Run Build-Desktop.ps1 -Test for a full sync and Release check. The first audio conversion requires FFmpeg. Sync-Presentation.ps1 caches the converted audio in Client/obj/media-audio. Keep this cache and the development Content directory private. Windows streams compressed music blocks through a dedicated output queue. Android uses seekable audio ranges within uncompressed APK pack entries. These archives are unencrypted. Review supplier terms before distribution.

Audit-UI.cjs compares packed images to the Android sources and restores each embedded image before checking all 35 editor documents. Test-CombatPack.ps1 checks the 11 packs and rejects loose game media. See [PORT-PARITY.md](PORT-PARITY.md) for test results and device checks.

## Enemy and inventory artwork

Windows and Android now bundle identical enemies.irlpak and inventory.irlpak files. They cover 167 enemy visuals including 15 boss models and 479 inventory images. Repeated artwork embedded in editor documents is replaced with a reference during staging. Authoring JSON, resource aliases and gameplay rules are unchanged.

Use Launch-Desktop.cmd with the complete Release folder. No server action is needed. The Aurora 082 launcher remains a separate combat-effects test. Never distribute the development Content directory or the standalone packs. The shipped archives are checked against SHA-256 digests. They are unencrypted.

Run Build-Desktop.ps1 -Test after changing art. Sync-Content.ps1 uses Android's tools/ActorPacks.java, config files and assets. It also builds the packed versions of the editor UI documents alongside the original imports. Audit-UI.cjs restores the icon payloads from the built pack and compares every byte, then checks that no known icon remains embedded. It also verifies all 662 semantic inventory mappings against the shipped pack. See the Android project's docs/actor-packs.md and [PORT-PARITY.md](PORT-PARITY.md) for verification and outstanding work.

## Character and pet animation packs

The character and pet archives keep their platform-specific textures and frame formats. The original character animation adapter, all 60 companion pets and the existing graphical updater use their normal local dependencies. Keep the Java runtime and Content folder with the app host.

## Aurora staging rehearsal

The server kit and keyed Windows build are in artifacts/Pilot082. The side-by-side Android debug app is artifacts/IRLMMO-Pack-Test-679.apk. Keep these test clients local. The kit contains only original test graphics, signed active and rollback manifests, staging source and installation instructions. See [Aurora-082.md](ServerPatch/Aurora-082.md). Do not use the test manifests at production addresses. The API exposes these files anonymously. Signing checks authenticity and integrity. The pack is unencrypted.

The two staging signing keys are protected for the build PC's Windows user outside Git. Never distribute the .irlmmo-staging-keys directory. Tools/PackStaging contains the generator, key helper, signing script and offline Windows verifier. These keys are for tests only. The separate Windows build requires the staging feed and may reuse existing login state. Android uses the Pack Test application ID with Discord disabled. Both connect to the usual game server. Use a test account.

Release passed 1,309 Windows checks. Six focused Android tests and 169 local server checks passed. The signed test pack, cache and return to bundled effects passed offline checks. Server installation, device tests and the public HTTPS path are still pending. See [PORT-PARITY.md](PORT-PARITY.md) for the audit and outstanding work.

## Android content staging

The editor's Account view includes Game content update. Android offers Download and Later after the Google Play check, with a size disclosure for a changed, compatible pack. Ordinary builds without a content public key continue with their embedded artwork. See the Android project's docs/combat-effect-pack.md for the private staging steps. See Shared game content above for Windows 0.0.93 and later.

## Windows effects pilot

The standard development build runs the embedded pack. A keyed launcher can also receive a signed Effects descriptor for the exact running version. Windows downloads the pack before login and validates all 34 sheet grids. A failed optional download leaves the embedded effects available. The signed feed can select either cached revision or return to the bundle. A mandatory application update still takes priority.

Run pwsh -File .\Tools\UpdateRehearsal\Test.ps1 after restoring Client and ReleaseTool. The offline rehearsal signs an isolated full release with a disposable key and tests optional and mandatory policy, package integrity, cache repair, startup rollback and relaunch. No live server is contacted.

## Sign-in verification

A rejected MFA code clears the input and shows the server's message if available. For a 401 without details, try a fresh code. If it fails again, choose **Back to sign in** to request a new challenge. Windows checks the server-provided expiry on submission. An expired challenge returns to manual sign-in with the email retained. No automatic retry or change to server requirements.

The sign-in page scrolls as messages wrap. The version badge shows the running Windows build. The imported Android content baseline is separate. See PORT-PARITY.md for the offline checks and outstanding live checks.

## Combat effects pack

The shared builder needs JDK 17 or later. Run `.\Sync-Content.ps1 -EffectsOnly` to refresh the pack and presentation table on a workstation with an existing baseline. A normal full sync also builds the pack. Run `.\Build-Desktop.ps1 -SkipSync -Test` to verify the embedded resource and all 34 reconstructed sheets. See the Android checkout's docs/combat-effect-pack.md for the format, release checks and update policy.

The pilot embeds the data in IRLMMO.Desktop.dll. No loose combat sheets are required. Older development folders can retain unused source copies. Never distribute a pre-existing installation or development folder. Other artwork and audio are still loose.

## Asset inventory

Android 677 corrected the seven missing documents. See [PORT-PARITY.md](PORT-PARITY.md) for the current verification results and [ASSET-AUDIT.md](ASSET-AUDIT.md) for the original Android 676 release omissions, Windows loose content, the pack trial and release protection order. Run `.\Tools\AssetAudit\Audit.ps1` after a Release build to refresh the local inventory in artifacts/asset-audit. This reads existing bundles and never builds or deploys clients.

## Graphical Windows updater

Launch-UpdatePreview.cmd shows an offline animation. Launch-Desktop.cmd starts the local build. A keyed installation checks before sign-in and requires a valid signed release. Keep using the original keyed shortcut. A client below minimum must upgrade. An optional upgrade offers Update now and Play now.

The full Windows ZIP carries the executable, dependencies and matching packs. The launcher verifies the signed release, package and installed files and checks startup before changing the active version. Failed startup keeps the previous installation. The first keyed install must include the complete Client folder from New-WindowsUpdate.ps1. A development build or earlier DLL launcher cannot bootstrap this process.

Follow [Windows-Updates-086.md](ServerPatch/Windows-Updates-086.md) for the separate server kit, signing and version commands. The release remains framework dependent. Production key setup, licensing review and private two-version deployment testing remain open.

## Lifetime progress and tutorials

- **Character → Stats and Achievements** opens the current adventurer. Switch to **Account** for totals across adventurers. The server supplies the records. View or dismiss an unlock to acknowledge it. Time reporting runs while signed in with a selected character and the client in the foreground.
- Adventure lessons appear on eligible milestones and screens. **Next** advances, **Skip** finishes that lesson and **Esc** puts it aside for the current visit. Go to **System → Settings → General → Reset Tutorials** to replay lessons on this PC for the selected adventurer. Completion is local. Preview mode leaves automatic lessons off.
- In your revealed village, select the Training Dummy near the profession hall. Move into range and choose **Engage**. Choose Guided Training for the basics, Class Training for the class lesson or Free Practice to experiment. Click the highlighted control, including the potion, companion command or ally when prompted. In free practice you can use keys 1–7. Use Options or Esc to restart, change mode or return. The practice bag uses borrowed supplies. Only the training endpoint can credit First Lessons.
- Windows uses the shared Progress, Notices, Windows, AdventurePrompts, Combat and Tutorials files. Android and Game Editor versions are unchanged. These are offline-tested integrations. Live play and side-by-side comparison are still required.

## Equipment icons

Windows imports Android drawable aliases during content sync. The character sheet, equipped item details, inventory and housing storage share the imported icon mappings. To update the icon index and its referenced art alone, run `./Sync-Content.ps1 -ArtIndexOnly` before rebuilding. The normal full sync includes this step.

Geoff confirmed class switching works in play. The Primal Hide Grand Finale and Graveiron icon fix has offline coverage in the overworld and a home interior. Live comparison remains pending.

## Class switching, self support and companion recovery

- **Character → Change Class** opens server-provided class cards. Confirm a switch or use Refresh to check the current class. If the connection drops, Windows checks the sheet first. Selecting the same class again reuses its saved request ID while the outcome is uncertain.
- Each class remembers its gear. The server restores eligible items and puts replacements in the appropriate placed Wardrobe, Weapons Rack or Jewelry Stand, including when away from home. Missing or full storage falls back to bags. A lack of bag space can stop the switch.
- **Player card** opens self support for Priest, Paladin, Bard and Chloromancer. Staff can choose Support in the self menu. An active cast can be cancelled. Closing the radial leaves the cast running.
- **Class pet card or world pet** opens companion commands. Use Tend or Mend when injured, Revive, Reanimate or Rebind when downed. A downed companion also adds recovery to the player card. The server chooses which commands are available. Hunters can select eligible alternatives. Rename changes only the displayed name.
- The pet card uses the original WorldHud layout. Cosmetic followers stay separate. The server controls eligibility, vitals, gear, companion selection and cast results. Live cross-device testing remains pending.

## Adventurers

- On Game Home, open **Choose Adventurer**, then **Create Your First Adventurer** or **Create Another Adventurer**. Set Face and Hair, scroll to Identity, enter a name and choose one of the server's starting classes. **Create and Select Adventurer** returns to Game Home. Use **Enter game world** when ready.
- Open **Appearance** on Game Home or on an individual roster card. In the world, open **Character** and choose **Customize Character**. Try the five motions and Randomize. The disk saves and the close button discards unsaved edits. Editing another character preserves your selection. Equipment stays separate.
- From **Choose Adventurer**, use **Delete** on the intended card, review the warning, then type the exact name including capitalization. Deletion frees a slot. Only an Administrator or Owner can restore the archived character. If the response is interrupted, **Try again** refreshes the roster. Check it before confirming any further change.

These features use the existing Android and Editor layouts and server endpoints. Tested with synthetic accounts. Live return to the world and on-device comparisons remain outstanding.

## Account & sessions

Open **Account & sessions** from Game Home. Back and both tabs stay above the scrolling area.

- **Security** shows your account, email verification and authenticator status. Change your password, manage MFA or log out on this device.
- **Devices** shows the active session count. Your current device appears first. Refresh the list, revoke a session, or log out everywhere. Use **Show revoked sessions** to review older entries.

Changing your password, disabling the authenticator or revoking this device returns you to manual sign-in and removes saved sign-in details on this PC.

Use **Set up authenticator** to display a locally generated QR code. Scan it in your authenticator, or use the manual setup key. Enter the current password again and the six-digit code to confirm. Save the recovery codes before dismissing them. Generating new codes replaces all previous ones. Eligible players can verify a session with an authenticator or recovery code. Privileged accounts cannot disable MFA here.

The Editor's AccountPrompts book contains **Account & sessions** and **Account security fields**. Windows and Android use these same scenes for the fixed header, tabs, scrolling page, session cards and credential fields. Both reuse the nine existing prompt designs. The Editor exposes the available states together for editing. The clients decide which controls apply to the signed-in account.

## Home crafting

Walk up to a station and click it. Search learned recipes by name or ingredient, combine type, tier, class and availability filters, and choose a material source when the station allows it. Click any recipe for its costs, outputs, requirements, profession XP and HQ chance. Set the batch size up to the server limit of 20, then click Craft. One interaction covers the batch.

- **Alchemy** starts at the top of the mortar. Hold and circle in the indicated direction, then lift between grinds.
- **Anvil** asks for four evenly timed clicks on the marked targets.
- **Forge** uses press and release on the bellows for six seconds. Keep the heat in the ideal band, then click Pour.
- **Tailoring** uses four passes along the thread guides. Start at the glow and release at the end.
- **Leatherworking** uses four blade strokes. Follow each lane and keep pace with the moving marker.

Escape goes back before submission. If a reply is lost, reopen the same station with the same character and use Recover. Windows saves the original action and evidence under the Windows user account. Only the server confirms consumption, output, HQ and XP. Skinning remains automatic on eligible kills.

The recipe book and batch use Crafting.editor.json. The build checks the Editor and the Android debug JSON assets, including all 147 crafting nodes in offline fixtures. Android retains its classic release fallback. The work and interaction reward screens remain native like Android. Run Sync-Content.ps1 -CraftingOnly to refresh the 14 work images. Build-Desktop.ps1 -Test checks local station fixtures, including a lost Forge reply. Live scores, actual inventory mutations and device comparisons remain to be verified.

## Herbalism and mining

Click a herb patch or ore deposit on the outdoor map. **Details** shows the distance and base reward. **Gather** becomes available in range. The server decides eligibility and checks the required tools. Learning Herbalism and Mining unlocks their respective radar icons.

- **Herbalism** — hold the left mouse button and sweep across the herbs, then release. Go left to right, right to left, then left to right.
- **Mining** — hold the left mouse button, lift the pickaxe, bring it down toward the target and release. Repeat for three strikes.
- Use **×** or **Esc** to cancel before submission. An incomplete gesture can be tried again. The work area, sounds and reward panels follow the native Android mini-games. The HUD, radial art and profession celebration use the shared layouts.
- **Done** dismisses the server receipt and shows any profession level-up. The XP total already includes any bonus. The timer over the node shows its cooldown.
- If a response is lost, select the same node and choose **Recover**. The next world session can also retry when the node loads. Windows stores the original action and gesture data under the current Windows user, separated by server, account and character.

No server patch is required for gathering. The Windows port does not grant offline walking rewards.

## Session ended and multi-target combat

Windows and Android use the same **Session ended** prompt from AccountPrompts.editor.json. Select **OK** to return to manual sign-in. A confirmed rejection can end a session even while the character is idle. Temporary network errors, bad login credentials and ordinary permission denials have separate handling.

For specific reasons, install the separate IRLMMO-Session-Reasons-Server.zip on the server PC. The existing API can return a bare rejection, which displays a general message. A login through the admin portal counts as another sign-in. The server does not identify the portal in the reason.

Combat text groups each effect by cast across all encounters. For example, **SHIELD +798 (5)** indicates 798 shield points across five recipients in the combat update. Individual targets still receive their effects. New casts and periodic ticks display separately. This change works with the existing server.

## Event combat on Windows

Click **Engage** or **Assist** once. If a position update is underway, Windows waits for it and checks the spawn again. After combat, WASD can resume once the server clears the encounter, independently of the NPC list. Enemy focus portraits appear on the left. Ordinary combat has up to five rows, ordered by name and participant ID. Numbered duplicates keep their rows when the same roster arrives in another order. Authored encounters keep their assigned slots.

## Bone Rising

Follow the purple marker. Click the event label to check the timer, skeleton groups and graves. Fight the skeletons guarding each grave. The server reports which groups have risen again and which graves have broken. During the Warden fight, watch for **Rise, my minions!** in the cast bar, the graves beside him and the Bone Ward line beneath his bars. Review each phase receipt with **Continue** or **Return to World**.

## World Buffs

Click your player card to see your active effects beneath the self radial. Timed effects show seconds, minutes or hours. World buffs display their server-provided summary without a timer. The portrait shows up to three icons. Character is still available in the radial and through the C shortcut.

Staff with the World Buffs permission can choose **Admin** and then **World Buffs**. Toggling a checkbox changes the setting for all players until staff change it again. If a save cannot be confirmed, choose **Refresh** to read the current setting before retrying. **Done** closes the prompt. The server controls all bonuses.

## Playing Slime Bloom on Windows

Follow the green event marker into the fog. Select its label for the countdown and group progress. Engage a nearby slime or use Assist when available. The server chooses the enemies in each fight. Watch for the phase announcement as the single slimes give way to packs and then Bloomheart.

The world event window shows XP, gold and any items already awarded for the phase. It indicates which items went to Mail. Choose **Continue** or **Return to World** to confirm the receipt. Closing the window leaves it available for the next event check. This uses the existing server API.

## Choosing a procedural dungeon level

After the Dungeon Scaling server update, the party leader gets two buttons above Refresh and Start in **Dungeon Ready**.

- **Dungeon level** keeps normal enemy level rules. In the Corrupted Faerie Garden, enemies can have different levels based on distance from Home.
- **Scale to my level** locks elites and the boss to the active class level of the leader when the party starts. This applies when another member engages or the party reconnects.

Gold marks the selection. Retry Start keeps the choice. A fresh run defaults to Dungeon level. Older servers keep the original screen. The authored Test Dungeon is unchanged.

When Mantis Flower uses **False Bloom**, stop attacking the marked target. Watch the timer in the combat header. Striking the flower during the six-second window can trigger a counterattack.

The server operator must run Install-DungeonScaling.ps1 from the separate package on the GameServer machine. Use -CheckOnly to check the source first. The installer rebuilds and restarts the API and startup adds the nullable level to dungeon admissions. See PORT-PARITY.md for verification, open checks and next work.

## Completing a procedural dungeon

After the final boss fight, Windows checks your current admission with the server. When the server closes participation and supplies the result, **Dungeon Complete** shows the dungeon name, class XP, gold and Dungeon Fatigue. Bonus XP is included in the total. A delayed result can be checked with **System** → **Refresh Dungeon Status**.

**Return to World**, the close button and Escape dismiss the result and refresh your character. Closing the game first keeps the admission ID so the next login can recover the unread result. A new admission gets its own enemy cycles and boss eligibility. The server controls when shared enemies and daily fatigue reset.

During recovery the entrance marker shows the server's return radius. Choosing **Leaving Dungeon Area** hides the dungeon overlay. If the deadline expires while disconnected, Windows waits for the server to confirm the attempt ended. Previously earned credit is preserved.

## Dungeon enemies and map markers

A gold **Dungeon Entrance** points toward a nearby published site. Green **Slime Bloom** and purple **Bone Rising** diamonds point toward nearby events. Select an event label to see its phase, server countdown, objectives and progress. Inside its radius the title docks above the action bar. Android and Windows use the same **World Event Status** scene in WorldPrompts.editor.json. Both events use the shared phase notices and reward window.

Inside a procedural dungeon, select an eligible enemy in range and choose **Engage** or **Assist**. The boss stays locked until the server confirms the prerequisites. After victory the defeated enemy stays off the map until a newer spawn cycle. **Retreat** opens a confirmation and waits for the server before returning you to the map.

## Procedural dungeon rooms, entrance and recovery

Wait for an accepted outdoor position, then select a nearby **Dungeon Entrance** marker. The **Dungeon Ready** scene in AdventurePrompts.editor.json shows the server's party seats, distance, readiness and Dungeon Fatigue. Only the leader can start a ready party. After an interrupted response, **Retry Start** reuses the original request ID within the session. Windows never supplies a GPS fix.

Use **System** to refresh status, request a late join when offered, or choose **Leaving Dungeon Area** to return to the world view temporarily. **Recover at Entrance** asks the server to resume the attempt. **Leave Dungeon** opens a separate confirmation that forfeits completion eligibility. Reopening the character checks the saved admission ID with the server.

The dungeon map draws server-published room polygons, wall strips, corners and doorway openings using the Android stone atlases. Rotated walls follow their own endpoints. Narrow corridors reduce wall depth to leave the center lane visible. The map draws no extra passages between room centers. Indoor dungeon attempts hide outdoor creatures while preserving NPCs. Away mode restores the outdoor creature roster.

The procedural captures include six room layouts. The route checks step Windows movement through the rendered floor in both directions. They cannot establish live server traversal or collision. The offline tests now cover completion, interrupted return and the next admission. A live party run is still needed. No server update is needed for this patch.

## Login notices

When the guild snapshot arrives, the Guild chat channel displays the current message of the day. It appears once per login and again when the text changes. Blank messages stay hidden. The Guild chat filter applies.

Social notices describe the event and offer the relevant action. Opening or dismissing an update marks it handled. Choose **Later** to keep a pending invitation in its roster. Only actions with a deadline show a countdown.

## Party followers and boss reports

Both clients show World Boss summons and ready checks at home, in the Guild Hall and in the Tavern. Choose **Later** to stay or open the Finder to return to the map. Dungeon runs stay quiet.

Windows displays nearby players' assistants with the optional GameServer update. On the server PC run `.\Install-NearbyAssistants.ps1 -CheckOnly` followed by `.\Install-NearbyAssistants.ps1`. The script backs up the two source files and rebuilds and restarts the API. Allow a roster refresh (about 20 seconds) for changes. Room alerts and local followers work independently of this patch.

AI assistants and hired mercenaries follow outdoors and in authored dungeons. In the Tavern, Guild Hall and homes, party cards and pets remain while assistants wait outside. Pets prefer opposite sides. The first assistant or hire trails the summoner. Each remaining member walks the route of the one immediately ahead, in formation index order. In tight interiors they look for open floor. Badges stay centered above or below their own avatar. A narrow doorway can temporarily compress the formation.

The loot countdown is centered between Pass and Roll. After a boss victory, authorized staff can open **Fight Stats** and use **Back to Victory** to return without leaving the encounter. The server must grant `gameAccess.canViewRaidReports` for the current MFA session.

## Dungeon Finder and staff testing

- Approach the Tavern Wanted Board and choose a dungeon from the server list. Select a role and join the queue. Only the party leader chooses the destination. After completing a dungeon unlock quest, reopen the board to fetch the current list.
- Staff with dungeon testing access can use the same board for Test and Pre-Release entries. The server controls visibility and status changes.
- To exit, use Location → Leave Dungeon. During combat, Stay cancels the retreat prompt. A confirmed retreat takes three seconds and can be interrupted. An individual casualty can watch for a revival. After a party wipe, wait for the release window or automatic release. Windows reads the server's run state again before resuming movement.

The Windows build imports the same Test Dungeon layout, linked content and five image atlases as Android. Server-published packages are supported. The server validates release transitions and dungeon unlocks.

## Assigned dungeon encounters

Engage a creature or rejoin an assigned fight. Windows reads the encounter from the server, pauses dungeon movement during the fight, and checks the run again before you can move. A human can take an assistant's seat when the server assigns it. The next run update determines which hires follow you. Contract time and any restoration remain server decisions.

When offered group loot, click Pass on the left or the dice on the right. The timer follows server time. A score stays visible for two seconds. If submission fails, you can retry while the offer is still open. The result lists the server's winner, separate AI test rolls and any items sent to mail. Scroll for the rest of a long result. After a boss victory, select View Rewards. Return to World resumes the dungeon while the run is still active.

Dungeon NPCs show the Android quest icons for available, active and ready-to-turn-in quests. The icon clears on turn-in. The Quest Log includes accepted dungeon quests. Turn them in at the NPC. As on Android, these quests have no tracking checkbox.

## Tavern Wanted Board

Approach the board left of Merrick. Choose a preferred role and either Random Dungeon or an unlocked destination. Only the leader can queue the party. Other members can save their preferred role. Drag the queue summary to move it, or use Leave Queue to cancel. Windows remembers the position. The server sends the group straight to an assigned run. Leave Dungeon is under Location.

Human replacements come from the server. Windows updates the group, removes displaced hires and restores them when the server reactivates their IDs. Check Mercenary Contracts for paused paid time. The roster, contract timer and party membership remain server-owned.

## World Bosses

- Check **World Boss Ritual Recipes** on the Tavern Wanted Board. Bramble's Cinder Lure summons Cinderback, Hollow Standard calls the Hollow Marshal and Skyward Seal calls Angel. Outdoors, select the item in your bag and choose **Summon World Boss**. Review the warning before confirming. The server checks the site and spends the item.
- Use the summon alert or **World bosses** on the Tavern board. Pick a role, form a group and respond to the ready check. The server moves accepted groups to staging.
- Verified staff can open **Admin → World Bosses** from their own character outdoors. When no event is active, the server controls access to the summon picker. **Start Now** locks the roster and requires separate permission.
- Use WASD inside the staging ring. The shield countdown follows server time. **Leave Encounter** offers Stay or Leave. The server starts combat and determines targets, group eligibility, rolls, honors and rewards. After combat the client requests departure and restores the saved outdoor position. A result recovered on login can be dismissed.
- In Game Editor choose **Finder > World Boss staging** to edit the caption, counts, actions and result controls. The preview shows all editable rows together. The game shows only rows appropriate to the current state and permissions.

The Windows checks use offline fixtures. Real rituals, mixed-device groups, reconnects, boss mechanics, item consumption and payouts still require a live playtest.

The authored run, encounter recovery and group loot have offline coverage. Cross-device reconnects and real loot delivery still need verification. Use the offline Release tests for regression coverage. No installation on the game server is required.

## Menu and inventory sounds

Button8 now plays for existing menu, prompt, bag, equipment and item feedback on Windows and Android. Master Volume and Game Sounds still control the clip. Inventory potions use the same button cue, while potions consumed during combat retain the drinking effect. Teleport arrival, class switching, combat, gathering, crafting, music and voice keep their own sounds. The Windows importer reads the Android cue table and converts the original MP3 to stereo PCM.

## Game Home and indoor companions

Sign-in, reconnect and returning from the world open the Account editor's Game Home. Use Choose Adventurer to change selection, then Enter game world. Closing the picker returns home. The first-adventurer and staff variants use the same scenes as Android. A verified privileged desktop session can see the staff layout. The expanded staff console remains scheduled last. Patch notes and the creature gallery use the Windows and Gallery editor documents.

The Tavern, Guild Hall and player housing render local pets and nearby visitors' pets using the original creature assets. Pets hide with their owner during decoration. A click on a contracted mercenary opens the ring. A second click selects Contract or closes it. No server installation is needed.

## Editor UI checks

Every non-design build runs the source check in Audit-UI.cjs. It requires Node.js with recursive directory support and both sibling projects. The check compares imported files to GameEditor Source and Android assets, verifies node identity, and flags increases in native UI call counts by file and control type.

Run `.\Build-Desktop.ps1 -Test` after each patch. The offline equivalent with existing dependencies and content is `.\Build-Desktop.ps1 -SkipSync -NoRestore -Test`. The test suite checks the rendered tree against UiContract.json. Test and publish runs create [UI-AUDIT.html](UI-AUDIT.html) and verify the built content. Publish also compares the packaged JSON files. A failure blocks the script. Desktop launch does not run development checks.

Use the report to filter by document, element ID, scene, or evidence. A factory can supply an entire native subtree. Inspect its children before claiming parity. The native source inventory is a review threshold for existing code, including known gaps. New bindings and intentional native controls need fixture evidence and review. See [PORT-PARITY.md](PORT-PARITY.md).

## Overworld followers

On the world map, your pets take short independent walks and pause nearby when you stop. As you move, your cosmetic companion catches up on the left of the screen and your class pet on the right. Turning or reversing keeps each pet on its own side. AI assistants and hired mercenaries trail behind in formation order. The same arrangement applies to other players on the map. Movement, pet ownership and combat are still server-controlled.

## AI Assistants and Tavern contracts

Windows 0.0.46 uses the same game services as Android 0.1.131 and the existing Game Editor 0.47.2 documents.

- On the overworld, staff with an MFA-verified session and assistant permissions can use **your portrait → Admin**. Summon a Tank, Healer, DPS or Support when solo or leading a party with room. Dismiss All requires the corresponding permission and a party with assistants. Ordinary accounts keep the character sheet shortcut. Windows uses only the permissions returned for its own session.
- Approach a mercenary in the Tavern. Select the avatar, review the offered time and gold, then confirm payment. Prices and time limits come from the server. An existing hire offers **Contract**. Select your hired follower or their party card, or use **Social → Party → Roster → Manage mercenary contracts**. The roster entry also works when a human has taken the mercenary's seat.
- Use **+ time** to cycle through extension periods. Review the total before paying for selected contracts, all eligible contracts or the maximum. Dismissal requires confirmation and forfeits unused time. When a contract approaches expiry the client displays the grouped reminder and final call from server time.
- Offline tests cover the rendered hire, management and confirmation sheets, party controls and avatar rings. The standalone local preview sends no transactions. Staff permission grants, live gold and timing, combat, replacement and return of hired followers still require live checks.

## Village Auction House

Talk to Vale Goldgavel in range, then select **Auctions** in the vendor greeting. Browse supports search, sorting, filters, more results and partial-stack buyouts. Select Sell and click or drag an eligible bag item. Review Listing requests a deposit quote. Once quoted, only Create Listing is offered. Editing an item, price, quantity or duration restores Review Listing. My Listings shows active and recent listings. Cancel Remaining Quantity warns about the deposit before returning unsold items by Mail.

Windows 0.0.45 uses the shared Npcs.editor.json greeting, AuctionHouse.editor.json from Game Editor 0.47.2 and six existing ServicePrompts dialogs. Android 0.1.131 builds the main screen in AuctionHouseActivity. The Windows layout is a new editor document based on that screen. The client uses the existing server endpoints. Windows Release checks and direct Kotlin tests passed. Android APK packaging, live account transactions, mail delivery and side-by-side comparison are still open.

## Village merchant recovery

Windows 0.0.43 introduced refreshes of the bag, Gold and offers after furniture purchases, floor plan unlocks, pet purchases and village sales. Changed prices and quantities return to the editor confirmation panel. An explicit rejection for stale versions can trigger one retry if the terms are unchanged. Windows never automatically repeats an order after a lost response. If the furniture merchant shows **Retry same transaction**, it resends the original action ID. Check your bag and Gold before making a new order.

Geoff confirmed housing, Mining, Herbalism and all crafting worked in playtests. Geoff also confirmed the equipment icon fix. Next, verify the companion client and server changes on a staging system before requiring a minimum. All remaining staff tools, including Disable Admin and any portal integration, are last in the port order. World dungeon difficulty and Mantis Flower pacing are tracked separately. See [PORT-PARITY.md](PORT-PARITY.md) for remaining work and live checks.

## Character sheet and Village Gameplay

Character > Progression shows the seven Android tool images. Locked professions use dimmed art. Avatar & Gear frames the visible character and equipment together. The editor controls the center on both Phone and Compact.

- Use the Home Seed in your bag at the desired outdoor position. After a two-second cast the server assesses the site and can place it immediately. **Location > Home > Choose Home Site** offers the separate site preview and confirmation flow for an unplaced Home.
- For a revealed village, choose **Location > Your Player Village**. Use WASD or arrow keys. The private position and movement sequence stay separate from the saved outdoor joystick position. **Location > Return to Outdoor Map** leaves the session.
- Talk to Bramble and choose his village story to claim Mini Bramble when eligible or review a Relocation Seed. Plant that seed outdoors to preview a new site. Confirming moves the Home and village for the account. Dismissing keeps the current site.
- Windows uses ordinary no-GPS joystick presence. All placement, movement, prices, entitlements and rewards require server approval. GPS-dependent rejections remain possible. No live transactions have been performed.

## Player housing

- Click the Home badge or choose **Location > Home**. The server decides entry range and which homes you can visit. Friends and Guild profiles also offer Visit Home.
- Starter and Expanded Cottages use the shared full-screen room view. Walk to a door or the front gate and click the ring, or use the room menu. If the server still has an active owner or guest session at login, Windows restores its floor and position before starting outdoor presence.
- As owner, open **Home > Edit Mode**. Drag placed furniture to move and save it. Drag a matching item out of the Bag to start a new placement. The wheel or R rotates by 15 degrees, arrows nudge by 25 cm and Enter saves. Escape clears a selection or finishes editing. The two curved arrows rotate the selection in 15-degree steps. Pick Up returns removable items to the bag. Home also offers fixture reset and Housing Move Storage.
- Use **Home Access** to manage invitations, permissions and guests. Unlock a plan at the furniture merchant. Activation is a separate permanent action under **Housing Management**.
- Approach the chest, Wardrobe, Weapons Rack, Jewelry Stand or mailbox and click it. Click to inspect and drag to transfer items. A green ring and name appear within interaction range. Manual equipment transfers are owner-only. Changing class uses the same server request as Android. Placed specialized fixtures on an eligible active plan work remotely. Unavailable or full fixtures fall back to bags. The server blocks a switch if there is insufficient space.
- Local preview offers both cottages and guest mode. Preview edits are temporary and transfers are disabled. Live resume, two-player access, server-side placement, mail, upgrade, storage and equipment swaps need game-server playtesting. Indoor companions and the housing walkthrough remain open.

## World and social features

The Home badge sits below the village house at all zoom levels. Windows remembers each adventurer's last outdoor joystick position and original range center on this PC. The saved position is protected by the Windows user account. New characters, changed homes and unusable saves follow the normal server anchor selection. Party visits and indoor coordinates stay separate.

Village buildings and residents appear directly over the map without a tinted boundary or road overlay. The map samples villager positions on each display frame using a continuous route clock. Spine poses have a separate rendering budget.

Keyboard movement is 20% faster. The Guild Hall courtyard uses 300 cm/s and interiors use 450 cm/s. Install the matching movement update on the server before testing live instances.

The Guild Hall and Tavern keep a fixed scale as the window grows. Larger windows reveal more of the room. Small rooms stay centered against the same dark background as Android. The Guild Hall uses a 3× Android phone as its density reference. The Tavern already defines its scale in density-independent units. Cottages use the same density conversion and per-axis clamping.

- Select a nearby player for **Create & Invite**, **Invite Party** or **Trade** when the server allows it. Use **Resume** on the trade notice to reopen a session. Click or drag an eligible stack, right-click an offered stack to edit its quantity, then update the offer. Both players must confirm the same revision.
- **System > Settings > Discord account** handles account linking and optional Rich Presence. Run the Windows x64 executable via Launch-Desktop.cmd for the temporary browser callback. The sign-in flow uses a per-user protocol registration during authorization and removes it on completion or cancellation. The game saves the sharing preference per server and account. It never publishes chat, character names or coordinates.
- **Social > Party > Voice** opens Discord voice. Hold **V** or the microphone control to talk. Gold means the mic is open. Green waves indicate speech. Mute, deafen, opt-in voice activation and player volume are available. Leaving the foreground disconnects the call and clears activity.
- Use a Tavern Stone from Inventory to unlock **Social > Teleport to Tavern**. Local preview includes a synthetic room with the Android art and a visitor. The live client reads the actual room geometry and occupants from the home hub. Walk with WASD or the arrow keys. Use **Location > Join Tavern Voice** for proximity chat, **/tavern** for Tavern messages and **Location > Leave Tavern** to return. Select a Tavern chat sender to join their room when the server allows it.
- In the Tavern, keep **Say** visible for Merrick's comments and the four mercenaries' exchanges. Speech appears over the speaker and in chat. The room schedules a line about every 48 seconds with jitter. Every third slot can feature one mercenary, followed by Merrick six seconds later if the server supplies a reply. Nearby player speech takes priority. Keep the client in focus. In local preview the demo room starts 98 seconds into the schedule, with a sample mercenary exchange after about 16 seconds.
- Choose **Social > Enter Guild Hall** with an eligible active guild at level 12 or above. In preview the option is always available. Walk north from the courtyard to the Great Hall. Approach a door or stair ring and click it when green, or use **Location**. The Treasury is southeast of the Great Hall. Click the vault nearby for items, gold, donors and authorized management tabs. Return to the courtyard's south gate to leave. **Location > Join Hall Voice** uses room proximity.
- Live cross-device testing remains for party travel, trading, Discord, both indoor hubs and bank actions. Preview uses sample bank data and sends no transactions. Verify the Wanted Board and indoor pets on both devices. Interactive crafting and full dungeon progression remain in development.

- Press Enter to type in chat and Enter again to send. Shift+Enter inserts a line break. Click the channel beside the input to change recipients. Use /say, /tell "Character Name" message, /tell CODE2345 message or /reply message. The channel menu reflects server availability. Filter affects the displayed history. Click a sender for player actions.
- Drag the chat header to move it, resize with the lower right grip, or use the up and down buttons to expand and collapse. Chat preferences persist locally. Local messages can appear over nearby avatars.
- Social lists Friends, Guild, eligible Guild Hall and Tavern destinations, and Party. Friends includes search by name or social code, Tells and Safety. Settings > Privacy controls invitations, visibility and chat preferences. Guild actions follow server permissions and include membership, the message of the day, perks, transfers and history.
- Click a party member to see their status and travel options. An eligible teleport takes two seconds. The server controls the destination, tether radius and return. Select a nearby ghost to offer a Lantern Shard or an eligible class revival.
- Party changes refresh the encounter. Raid views show your group and pets while preserving the boss focus portrait.

Defeated enemies play their map death animation once. The sprite disappears at the end of the imported clip. The target, nameplate and radar contact clear at defeat. A later server-confirmed respawn restores the enemy.

Desktop playback reduces effects by about 9 dB and music by 6 dB at the same slider positions. Saved settings are preserved. A buffered Windows mixer smooths volume changes, interpolates pitched sounds and limits peaks across overlapping effects.

Character and Social share the same shortcut rows. Click the same button to dismiss its menu or any other bar button to switch directly. The Talents trophy comes from Android. See [COMBAT-PARITY.md](COMBAT-PARITY.md) and [PORT-PARITY.md](PORT-PARITY.md) for the tested scope and outstanding differences.

After defeat or signing in as a ghost, look below the radar for the nearest Veilkeeper distance, free call countdown and Lantern Shard status. Walk to a Veilkeeper and click it to return to life or talk about the Lantern quest when available. Incoming revival offers use the shared Notices layout. Veil Grace shows how long combat protection lasts. Recovery uses the existing server endpoints. Outgoing revival offers also use server state.

Press 1 through 7 to use the combat slots. Retreat requires a click. Hold an ability for half a second or right-click it for details. Hovering over combat actions no longer opens a Windows tooltip. Settings > Sounds stores the five Android volume settings locally. The player voice setting is reserved for voice integration.

Content refresh through `Sync-Content.ps1` includes `Sync-Presentation.ps1` and its Node.js extractor. To import changed audio, install FFmpeg or set `FFMPEG_PATH` to a local ffmpeg.exe. Existing builds play the packaged audio directly. The Windows executable accepts `--audio-test` to play ten overlapping cues at digital silence, check for buffer starvation and stream each packed track at digital silence. Read `audio-test.txt` in the build output to check each track.

This is the first native Windows client milestone, not a gameplay-complete replacement for Android. It targets .NET 9 WPF and uses the existing shared account APIs and editor-authored layouts. It deliberately does not implement separate game rules.

The desktop radar uses a square frame at the shared editor layout width, maximizing the map area without changing its 200 m detection range. The aligned quest tracker moves below the radar automatically; the imported Android layout is unchanged.

Dragging an inventory item or ability displays its original icon (including inventory stack quantity when applicable) beside the mouse and dims the source until the drag ends. This noninteractive desktop drag preview does not move items until the original drop is accepted by the server.

Equipment comparison and equipped-item detail now bind the authoritative allowed classes and minimum level. The shared comparison cards expand to fit multiple class names, description, rarity/type, handedness and any server restriction message; no local equipment rule has been introduced.

Discard actions in the shared inventory JSON render the original Android trash icon, including the comparison and permanent confirmation buttons. This reproduces the GameEditor preview and Android runtime adornment without modifying the imported JSON or gameplay actions.

The abilities and loadout screens resolve their server icon keys and ability IDs using the Android icon catalogue and button labels generated by `Sync-SkillContent.ps1`. Ability cards use the original shared JSON rows with Android ordering, learned/locked and assigned badges, cooldowns, and resource costs. Ability details use authoritative effect, timing, target and unlock data.

The HUD action bar is centered at a maximum of 440 logical pixels and Gold is retrieved from the Android world progression API. Party and friend windows use the shared Social editor document; the party roster, invitations, friend requests and nearby player actions use the existing authenticated contracts. The combat adapter uses the original v5 layout, animated assets, existing encounter/assist, combat session and command endpoints and the SignalR combat stream (with REST fallback). It fetches the independent combat loadout, supports class-specific targeting, the combat Bag popup, retreat and server-settled results. Detailed class tactics and additional instance types remain open. Raid mechanics, loot voting and guild bank transactions still need live checks. Live multiplayer behavior has not yet been verified.

During combat, keys 1–7 (including the numeric keypad) activate the seven left-to-right action slots. Retreat remains click-only with its existing confirmation. Hotkeys respect disabled slots and cooldowns, and do not repeat on a held key.

Combat timers use accepted server timestamps, the Android 100 ms refresh cadence, distinct ability/global cooldown sweeps, and authoritative queue, stun and resource checks. Ordinary abilities now submit through the existing combat SignalR hub with an idempotent REST fallback. Every class now has a dedicated presentation scenario in the regression tests, including Bard server-projected next-note and harmony state, Mage Threads, healer targeting, Corruption, and class pet commands. The Bag is a fixed combat action, not an assigned potion. Map creature plates now include authoritative levels, disposition and health. Full class cue and live combat parity are not yet complete; see COMBAT-PARITY.md and PORT-PARITY.md for the remaining differences.

## Try it

From PowerShell in this folder:

```powershell
.\Build-Desktop.ps1 -Test -Preview
```

The offline preview does not connect to the game server or touch a player account. To start the normal login flow:

```powershell
.\Build-Desktop.ps1 -Run
```

After building, run `Client\bin\Release\net9.0-windows\IRLMMO.Desktop.exe` directly. Pass `--preview` to bypass the release check and login. The framework-dependent build requires the .NET 9 Windows Desktop Runtime and Java 21 (the JDK used by this Android development PC). JAVA_HOME or java.exe on PATH locates the animation worker. The sync requires javac and the original Spine 4.2.12/libGDX 1.14.0 Gradle dependencies, already cached by the Android build. Public distribution will need a bundled runtime and a verified installer.

If sign-in reports that Windows could not resolve the hostname, the game server has not been reached yet (no credentials were checked). Desktop uses the same `IRLMMO_PUBLIC_API_URL` as the reference Android build. Verify the hostname with `Resolve-DnsName irlmmo.neevel.playit.plus` and check the GameServer's Playit hostname/tunnel if it no longer resolves. If the official address changes, update `Client\client-settings.json` and rebuild. Do not bypass HTTPS or substitute an unverified address.

### Remembered sign-in

On your own trusted PC, select **Remember sign-in on this PC** before signing in. The client saves the email and password in Windows Credential Manager only after successful authentication, including any required MFA, and loading your adventurers. On the next launch, after the update check, the client makes one normal sign-in attempt; if the server requests MFA, enter a current verification or recovery code. Otherwise, Game Home opens. Closing the client keeps the saved sign-in. Explicitly signing out or unchecking the option removes it. Temporary network failures leave it available for manual retry; a rejected saved password is removed. When the saved email is displayed, you can leave the password blank to retry. This does not bypass MFA or automatically resume an in-world session.

The build script imports current UI documents from the sibling Game Editor and art from the sibling Android project. `-SkipSync` uses the previously imported content. Generated content is excluded from Git; source assets retain their original project as authority. Do not modify Android or Game Editor from this project.

## Controls

| Control | Action |
| --- | --- |
| WASD / arrow keys | Joystick movement |
| Right mouse drag | Pan the map independently of the player |
| Mouse wheel | Zoom the map |
| Home | Recenter the map on the player |
| C | Character sheet |
| I or B | Inventory |
| J or Q | Quest log |
| T | Talents |
| K | Abilities |
| Esc | Settings / world exit |
| F11 | Borderless fullscreen |
| Title bar drag | Reposition an in-game window |

Hotkeys toggle windows, and panel positions persist in a local layout-only preferences file. Settings has a Reset window positions control. Movement stops when focus leaves the client or a text input has keyboard focus.

## Current functionality

- Graphical launch and release-manifest check; test builds can continue when the release endpoint is absent. No unverified downloads are executed.
- Existing account login, MFA challenge, account registration, email verification resend, password reset, character roster/select, and logout. Password inputs bind to the existing editor account nodes, mask by default, and have an inline reveal eye. Login displays progress, connection errors and server rejections next to the submit button. Optional remembered sign-in uses the Windows user's machine-local Credential Manager, scoped to the configured HTTPS server. Passwords are not written to client configuration or logs; MFA codes and session tokens are not persisted. Tokens are kept in memory and renewed when needed. The developer/user verified live sign-in on 0.0.2 after resolving a local VPN DNS issue; the new reconnect and gameplay requests still need live testing.
- Native vector-map viewport uses the same OpenFreeMap Liberty/OpenMapTiles source as Android with the original meadow, lush meadow, forest, earth, water, cobble and dirt artwork, 512-pixel Web Mercator projection and zoom 18/19/20. WPF paints the original style rules and road widths from real tile geometry, with basic street labels. Terrain is rasterized once per 512-pixel chunk on a dedicated background STA, with a bounded least-recently-used cache and adjacent chunk prefetch. Camera movement translates cached chunks instead of rebuilding every road and polygon. Local preview renders an explicitly synthetic vector scene through the same painter, without network access. Unavailable live map tiles retry with status feedback; no made-up live geography or OSM raster substitution.
- Original LayerLab humanoid atlas, 519 skins and Spine 4.2.12 animation runtime (same as Android); a small Java worker renders the same animated meshes, attachments, skin colors, gear and facing into native WPF views. Local player, nearby humanoid NPCs, adventurer roster, HUD portrait and character sheet use the authoritative effective appearance. The original Android creature catalogue and sprite-sheet assets are imported, with catalogue-driven idle frames, scale, direction and foot anchor. Source asset and Spine runtime license notices are preserved.
- Home-first server joystick mode, last-GPS fallback if home is absent, and server-approved fallback if no GPS location is available. The current Android/server contract has a 500 m limit; desktop does not bypass it. Local preview has unlimited range. WASD uses the Android 2.4 m / 180 ms full-joystick cadence at zoom 18 and its reciprocal movement scale at zoom 19 and 20. WASD and arrow keys move an invisible target. The avatar and camera follow it together on each WPF display frame. Facing updates immediately without waiting for a new Spine frame. Indoor movement commands retain their 100 ms interval. NPC updates are staggered; large creature sheets load asynchronously.
- Existing authenticated SignalR presence protocol with a no-GPS movement state. The nearby roster and deltas render remote adventurers using interpolated server positions, their original effective appearance/equipment, guild tags and life state. Movement and life-state broadcasts are processed even when the envelope identifies another character; only roster responses are checked against the requesting character. Position rendering continues independently of local keyboard input. The one-second movement presence cadence is no longer blocked by NPC/creature HTTP refreshes. Versioned visual fetches do not block movement; stale and out-of-range entries are removed. No GPS fix, walking steps, offline XP, or mobile-specific staff elevation is claimed by this client.
- Home and server-revealed village map overlays use original Android artwork and road-relative layout coordinates. Home markers open server-checked entry and visitor controls. Active local and nearby companion/class-pet metadata drives visual following with Android trail offsets and sprite-sheet idle/walk animations and cached 24 fps map frames generated from the original Spine pet rigs using the original atlas, bounds, animation duration and facing. The sync script generates the separate frame cache without changing the Android catalogue; the mini Bramble alias maps to the original pet.titan rig. Companion nameplates use Android styling and are only shown when the actor is rendered. Private village movement remains pending. The client keeps private coordinates out of outdoor presence.
- Inventory (summary, expansion bags, square item cell grid and item details), character sheet (equipment and four page layout), talents, abilities and loadout use the Android/editor authored scene nodes, populated by server endpoints. Inventory now supports moving items into vacant grid slots, dropping expansion bags into empty expansion slots, removing expansions, item details, standard and strong discard confirmations, use of ordinary potions and pet cages, and learning recipe items. Gear opens the server-authored comparison before equipping/replacing; equipped items can be inspected and unequipped. Drag compatible inventory items onto the character equipment slots to compare. The character progression page uses the class roster for server-approved class switching and reads professions from the existing profession API. Talents have rank detail, allocate/refund and reset prompts. Learned combat and utility abilities may be dragged to eligible loadout slots; non-reserved utility abilities can be removed by right-clicking their slot; Bag remains a fixed action. No local success or reward is fabricated.
- Quest Log and HUD tracker: active/claimed tabs, descriptions, objectives, required items, relevant NPCs, rewards, server-authoritative tracking and explicit reward claim where allowed. NPC-related quest choices and turn-ins use the dialogue flow and server eligibility. The local preview tracks sample quests only and never claims rewards. The tracker refreshes the quest snapshot every 20 seconds and after user changes. No automatic claim retries.
- Select nearby NPCs and players using their visible body, full nameplate or quest marker on the map to open the original editor-authored radial ring, centered on the actor. Talk and inspect respect NPC reach and server interaction flags. NPC dialogue binds the original shared conversation layout to server greeting, available/active quests, dialogue choices, progress and rewards. Village NPCs and Bramble now load from the separate village story roster, with server-clock route interpolation, original skins and the original animated Bramble rig. The Bramble story choice uses the original versioned story dialogue API. NPC interaction requires server-confirmed proximity. Desktop click selection extends by 25% (minimum 2 m, maximum 4 m extra), while Talk and Inspect remain disabled beyond the original server range. Pointer targets include a small desktop margin. Out-of-range clicks show a nonmodal movement hint. NPC nameplates use the original Android 40-DIP height, name and distinct server-provided role on separate lines, quest marker and selection colours; the full plate is clickable. All on-screen humanoids receive a visible Spine pose, including class mentors; only continuous animation is budgeted using the Android eight-actor priority policy. Empty HUD and floating-window canvas regions pass mouse clicks to the map. Inspection is a read-only port of Android native inspection. The NPC dialogue services now expose the server-authored generic merchant catalogue, buy/sell review with quantity controls, and profession recipe training. Dedicated village furniture and pet merchant catalogues and item purchases/sales use their original owner-scoped routes. No repairs are implemented. The furniture merchant also offers floor-plan unlocks. The Auction House uses the existing auctioneer service.
- Camera drag, wheel zoom and recenter are view-only: they never change server location. The player card consumes the nested editor node geometry, text and meter colors, including numerical health. The HUD action bar uses the same icon and label art, including Android vector social icons. Unsupported destinations and staff capability are not available yet.
- Shared editor documents are imported unchanged. The WPF shared renderer consumes nested editor node geometry, Android responsive band rules, stack/scroll flow, text alignment, node styles, original image references, and live data/action bindings for account, roster, inventory, character, quest, and skills windows. Windows-specific interactions (drag, hotkeys and remembered sign-in) remain platform bindings.

## Validation

`Build-Desktop.ps1 -Test` runs a standalone WPF self-test and writes `self-test.txt` and offscreen render captures to the Release output directory. It checks movement normalization and boundaries, shared art/layout loading, mocked login/MFA/roster, remembered sign-in (including rejection, temporary failures and sign-out), quest read/track/claim, quest list/detail and tracker interaction, camera invariants, layout preferences, release failure behavior, nearby roster/delta ordering and interpolation, versioned appearance requests, companion following, village reveal/coordinate conversion, imported artwork, visible pixels for all imported Spine pet idle/walk animations (including remote presence and mini Bramble), radial menu geometry, NPC talk/inspect API contracts, NPC dialogue choices, and UI rendering. The 0.0.16 tests additionally cover exact mutation request payloads and revision fields, discard restrictions, ability slot rules and swap, class switching, server rejection, and offline rendering of shop, trade, trainer, item, discard, class and rank/detail screens. It does not send requests to a live account. To test native Windows Credential Manager independently, run the executable with `--credential-vault-test`; it uses a unique dummy entry, removes it, and writes `credential-vault-test.txt`.

## UI source-of-truth and current limits

Sync imports the actual Android runtime editor JSON when present and the shared GameEditor source for layouts embedded in the Android build. It imports both Android drawable resource sets, Android key-to-drawable associations, and vector HUD resources. Desktop popups use a 440 × 840 logical phone profile and uniform scaling to fit the desktop viewport. Do not create a separately authored desktop design for a shared screen. Native controls only bind live data and actions; new gameplay UI must be authored once in the shared editor.

The WPF vector painter is a port of Android's MapLibre presentation, not a binary copy of the Android renderer. Fine geometry union/cul-de-sac wear, street label placement, other server-world overlays, live village recovery and interaction, additional Spine creature/boss rigs outside the imported catalogue, companion idle wandering, and remaining actor interactions and live cross-device checks for trade, combat and social features still need parity work. Special Hunter/Necromancer pet command world screens, specialized world-action and quest items, notification settings and remaining audio triggers, chat and other unimplemented services are not yet at Android parity. The native desktop controls and unavailable actions must not masquerade as implemented server services. Rendering has been tested in WPF preview, including the original Spine animation and actual texture frames. No live OpenFreeMap or GameServer account test or pixel-by-pixel comparison against a running Android build has been performed.

## Full-screen instance requirement

All playable indoor and instanced scenes (homes, tavern, guild halls, housing, dungeons, and other instances) must occupy the full desktop world viewport, not a phone-shaped popup. Keep the common Android action menu/HUD in place with context-specific controls; only menus and interaction panels use the draggable phone-sized window treatment. Instance coordinates, movement, privacy, entry/exit and recovery remain server-authoritative. The Tavern, Guild Hall and cottages follow this rule.

## Next milestones

1. **Live server protocol validation:** server-approved desktop platform capability, no-GPS transition/session recovery, authoritative unlimited range rules, anti-abuse, map geography/water policy, remote player presence and session switching. Desktop should never claim GPS movement or offline walking rewards.
2. **Map and UI parity:** fantasy vector map and art layers, animated player/class pets/creatures using shared Spine assets, complete JSON node renderer, desktop scaling profiles, draggable HUD and saved panel positions, camera, actor radial menus, NPC dialogue, and interactions.
3. **Gameplay parity:** inventory mutations and equipment, quests, talents/ability loadout, combat and raid recovery, groups, chat, social, guild, dungeons, home/village/tavern, crafting, mail/auction, voice, sound, tutorials and staff workflows.
4. **Release service** needs a trusted signing setup and a private deployment rehearsal of both optional and mandatory upgrades. Then tackle release cleanup and obfuscation. Keep Android on Play.
5. **Cross-client workflow:** make UI documents and API contract tests shared artifacts; update desktop/Android together, test both and publish independent version numbers.

See `SERVER-INTEGRATION.md` for the server-side decisions that cannot be made safely in client-only code.






