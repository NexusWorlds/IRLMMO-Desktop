# IRLMMO Desktop development

## Windows UI port requirements

These rules apply to each Windows patch, including small follow-up fixes and new chats.

1. Before changing code, trace the Android controller, presentation rules, fixtures and editor JSON for every affected state. Identify the document, scene, child IDs, binding names, artwork and any runtime drawing done by Android. Record findings in PORT-PARITY.md.
2. Use the same document, subtree and assets. A shared frame with hand-built contents does not establish parity. Use SharedUi for editor nodes. Scope dynamic rows to their own template. For native drawing or desktop input, document the Android source or the specific Windows adaptation.
3. Give each changed screen meaningful offline coverage of the body, nested controls, alternate states and actions. Add the expected IDs and renderer kinds to UiContract.json. Keep existing checks. Do not regenerate or relax a baseline to clear a failure. Investigate every regression. Record a reason and evidence for each intentional contract change in PORT-PARITY.md.
4. Run Build-Desktop.ps1 -Test on the actual Release output. Review the affected captures and UI-AUDIT.html, including missing nodes, native controls and generated IDs. A passing build or a matching file alone is insufficient. Fix discrepancies where possible. Explicitly identify any open ones. Never claim exact or complete parity without side-by-side and behavioral verification.
5. Update README.md and PORT-PARITY.md and give Geoff a patch report with versions, coverage, failures, live gaps, server impact and next priority. Use local fixtures only unless Geoff requests live testing. Leave server installation to Geoff.

## Project rules

- End every major patch with an updated Windows porting report for Geoff, both in chat and in PORT-PARITY.md. Include versions, changes, tests, failures and any manual server patch. Keep the roadmap current and include these two sections in both reports.
  - **What remains** lists unfinished features and known defects separately from implemented work awaiting live or side-by-side verification. Carry unresolved items forward.
  - **What's next** names the first concrete task, how to verify it and the next major port in order. Identify any dependency on Geoff or the server separately.

- Desktop is a native Windows client for the same IRLMMO server, not a separate game.
- Preserve server authority for gameplay, account data, movement, XP, inventory, combat and content. Never simulate live rewards or claim GPS or offline walking XP.
- Treat sibling Android and GameEditor projects as read-only unless the workspace explicitly grants editing permissions.
- Android is the source of truth for **every** gameplay and presentation port. Before implementing or changing a desktop feature, audit the complete corresponding Android workflow: activity/controller, presentation policy and helper dependencies, editor layout, art/audio, API and realtime contracts, timing, input, available states, errors and edge cases, and existing tests. Port the actual rules, not a visual approximation. Only intentionally desktop-specific adaptations (keyboard/mouse, window positioning and scaling) should differ. Verify with equivalent fixtures and document any unresolved parity gap explicitly before calling the feature complete.
- Use `Sync-Content.ps1` to import existing editor JSON and art. Preserve document identity, node identifiers and semantics; don't silently duplicate or replace editor content.
- Any new UI should have an editor-authored shared definition, with a platform binding layer instead of divergent game rules.
- Test in local preview or against mock HTTP handlers by default; don't use live credentials or mutate the live game without explicit testing intent.
- Increment the desktop version independently of Android; maintain the reference Android build and integration status in README.md.
- All playable instance maps (homes, guild halls, tavern, dungeons, and other instances) must fill the full desktop world viewport, using the common Android action menu/HUD with instance-specific controls. Only menus and interaction windows use draggable phone-sized panels. Keep private instance coordinates out of overworld presence.
