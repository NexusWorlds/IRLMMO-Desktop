# Desktop integration notes

Reference Android Alpha 0.1.130, build 663. Housing contracts were checked against Android and a local GameServer snapshot. The running GameServer is on another machine. No live account was used.

## Existing contracts consumed

| Feature | Contract |
| --- | --- |
| Account | POST /api/auth/login, POST /api/auth/login/mfa, POST /api/auth/refresh, GET /api/auth/me, POST /api/auth/logout |
| Account maintenance | POST /api/auth/register, POST /api/auth/password/forgot, POST /api/auth/confirm-email/resend |
| Adventurer | GET /api/game/characters, POST /api/game/characters/{id}/select |
| Home | GET /api/game/home and /visitable, POST /enter, /visitable/{homeId}/enter and /leave under /api/game/home |
| Home owner | /visitor-access, /visitor-access/permission, /visitor-access/invitations, /guests/{id}/kick, /floor-plans and /floor-plans/{key}/activate under the Home API. Unlock separately via /api/game/village/merchant/furniture/floor-plans/{offerKey}/unlock |
| Decoration | /realtime/home with BeginEdit, RenewEdit, EndEdit, PlaceFurnishing, MoveFurnishing, RotateFurnishing and RemoveFurnishing. Use the server lease and exact row, layout and zone revisions |
| Home services | /storage, /equipment-storage/{anchorId}, /services/{anchorId}/interact and /services/{anchorId}/recipes under the Home API. Mailbox uses /api/game/mail for recipient checks, quotes, sending, folder reads, claims and deletion |
| Class switch | POST /api/game/classes/switch with targetClassId and clientActionId. The server performs the entire equipment swap. Never issue a second manual deposit for a class switch. Refresh any open equipment fixture and inventory after the result |
| Village (read-only geometry and NPC roster) | GET /api/game/village; GET /api/game/village/story |
| Bramble story dialogue (0.0.12) | POST /api/game/village/story/dialogue/open; POST /api/game/village/story/dialogue/choose |
| Nearby player rendering (0.0.8) | SignalR RequestNearbyState, NearbyStateUpdated, PlayerAppeared, PlayerDisappeared; GET /api/game/nearby-players/{id}/visual?appearanceVersion=...&equipmentVisualVersion=... |
| Location | SignalR /realtime/presence, TransitionLocationMode, UpdatePresence |
| Cell/geography | GET /api/world/cells/resolve, GET /api/game/world/cells/{cell}/npcs and /creatures |
| Read-only windows | GET /api/game/character-sheet, /api/game/world/inventory, /api/game/objectives, /api/game/talents/active, /api/game/abilities/active |
| Actor interaction (0.0.11) | POST /api/game/npcs/{id}/talk; GET /api/game/npcs/{id}/inspection; GET /api/game/nearby-players/{id}/inspection?appearanceVersion=...&equipmentVisualVersion=... |
| Quest actions (0.0.3) | POST /api/game/objectives/{key}/track (`tracked` boolean); POST /api/game/objectives/{key}/claim (empty JSON, explicit click only) |

Remembered sign-in (0.0.4) uses the existing normal login and MFA endpoints on startup. The optional local Windows credential is scoped to the HTTPS server origin. The client does not persist session tokens, remember verification codes, or request an exemption from MFA. Reconnect stops at the adventurer roster after authentication, with character selection and world entry remaining server-authoritative. No new server route or configuration is required for this feature.

Quest tracking uses the returned `CharacterObjectivesSnapshot`, including the character ID, tracked keys, flags and maximum tracked objectives. Claiming follows Android's journal eligibility flags and requires a successful server result, followed by a fresh snapshot; it never applies XP or items locally. These actions have mock coverage but have not yet been tested against the live GameServer. NPC conversations now use the existing talk contract, with explicit landingOnly, objectiveKey, dialogueId and choiceId as required by the interaction. The client validates actor reach and target identity and refreshes quest state after dialogue changes. It never invents rewards or repeats a failed choice automatically. Read-only NPC/player inspection uses existing server endpoints. Preview and mocked contract tests do not verify live server behavior. Generic shops and profession recipe trainers are now supported in 0.0.16 (see contracts below); social actions and special world-action follow-ups remain unsupported. Bramble uses the same NPC spawn talk flow as Android; its village story choice opens the existing owner/definition dialogue contract, preserving state versions. Server proximity validation remains authoritative; desktop village-local movement is not yet implemented.

Desktop enters the existing no-GPS mode with the home anchor if present, otherwise requests last_gps. If the server reports that last GPS is unavailable, the original home-fallback mechanism is requested. Only server-returned coordinates are accepted. The first live movement implementation limits the client to the existing 500 m radius and sends no_gps presence without GPS evidence.

The current movement implementation is a development adapter, not yet a proven live gameplay feature. Confirm server-side checks for active combat, instances, ghost recovery, GPS histories and walking reward exclusion. A normal desktop client must not be able to impersonate staff, a GPS device or a privileged location source.

The map and humanoid rendering pass (0.0.6) requires no new server route. The client uses the existing character-sheet effectiveAppearance and NPC effectiveAppearance; the compatibility path combines base appearance with validated equipment overrides in display order when effectiveAppearance is absent. Creature sprite assets come from the existing visualAssetKey. Real geography uses Android's public OpenFreeMap source separately from authenticated game traffic. The native painter is not a geography authority, and missing map tiles never alter the player's position or permit a movement action.

The 0.0.8 nearby presentation uses the existing Android roster and delta protocol, appearance/equipment version keys and the original creature catalogue. Companion follow positions are visual-only. Home/village overlays are read-only: a village is shown only after server reveal, and an active private village movement session blocks desktop overworld entry pending its proper implementation. No new authorizations, visit actions or instance entry APIs were introduced. Live integration is still pending. In 0.0.9, movement and life-state broadcasts no longer treat the envelope characterId as a recipient filter; roster responses remain scoped to the requester. The movement presence lane is independent of NPC/creature snapshot refreshes.

## Required new desktop rules

The server should authorize a first-class platform capability, not trust a freely chosen platform string. Desktop mode should be server-recognized and use home location first, last authentic GPS second, and an explicit approved fallback third. Keep mobile GPS/no-GPS rules independent. Unlimited desktop range is a server setting; server continues to enforce travel speed, encounter state, access restrictions and any verified water/terrain rules. Do not treat desktop joystick motion as walking, GPS proof or eligibility for walking-based progress. Define what happens when the player switches between devices, disconnects, or returns during an encounter/instance.

Instances (homes, guild halls, tavern, dungeons, and other playable indoor scenes) must fill the desktop viewport, sharing the world HUD/action menu with context-specific controls. Do not expose indoor/private coordinates through overworld presence. Implement server-authoritative instance resumption, entry/exit, movement and recovery; draggable phone-sized popups are for menus and interactions, not the playable map.

Water collision is not yet defined. Map rendering alone is not sufficient to authorize movement across terrain; use server-authored geography policy consistently across both clients.

## Desktop distribution

Proposed endpoint (not implemented on server): GET /desktop/manifest.json.

The current foundation reads only a `version` field and never executes a remote payload. A release update service should use an independently installed bootstrapper with a pinned release verification key. The signed manifest should include release version, channel, minimum supported client, architecture, package URL, byte length, SHA-256 digest, and a signature over a canonical payload. The launcher verifies the signature before downloading and verifies the package hash and bounds before extraction. Install to a separate version directory, switch a local current-version pointer only after validation, retain rollback, and show actionable errors or retry progress.

No signing key, package URL, update service, desktop server capability, or deployment path has been created yet. These need to be integrated with the GameServer repository before public distribution.



## 0.0.16 NPC and inventory/skill mutations

All use Android's existing authenticated endpoints; no server changes, repair mechanics or new game rules were introduced. Transactions retain their server snapshot row/content/layout revisions and offer/sale version tokens, plus the Android action identifiers where required. A single desktop mutation lane prevents overlapping requests; outcomes are refreshed from the server and rejected/ambiguous actions are not replayed. In local preview, no game transaction is submitted.

- Generic `/api/game/npcs/{npcSpawnId}/merchant` GET, `/purchase` and `/sell` POST, `/recipes` GET and `/recipes/{recipeDefinitionId}/train` POST. Village pet/furniture vendors use `/api/game/village/merchant/pets` and `/furniture`, including owner and definition IDs for purchases and sales. Floor-plan unlock and Auction House remain for housing/auction milestones.
- `/api/game/world/inventory/move`, `/discard`, `/consumables/use`, `/expansions/install`, `/expansions/remove` POST; `/api/game/professions/recipes/learn-item` POST. `expectedLayoutRevision`, `expectedInventoryContentRevision`, and `expectedInventoryItemRowVersion`/`expectedItemRowVersion` are used according to each Android contract.
- `/api/game/equipment/comparison/{inventoryItemId}?targetSlotKey=...` GET; `/api/game/equipment/equip` and `/unequip` POST; `/api/game/classes/switch` POST; `/api/game/professions` GET. Class switch outcome is checked against the returned operation result and refreshed character sheet.
- `/api/game/talents/mutate` POST with known talent revision; `/api/game/abilities/loadout` PUT with complete combat slots, compact utility list, consumable identifier and known loadout version. The fallback and reserved abilities cannot be dragged/replaced. Combat-specific consumable policy and special quest/world-action items are not covered by this pass.

Contract and offline WPF rendering tests are not live gameplay validation. Test these with a nonvaluable item and low-cost offer before relying on them for expensive trades or irreversible operations.
### Alpha 0.0.21

No server patch required for the initial adapters. Gold: GET /api/game/world/progression. Party: GET /api/game/party, creation/invitation/member/leave/disband mutations and /realtime/social invalidations. Friends: GET /api/game/social/state, friend request and removal routes. Combat: creature engage/assist, encounter acknowledgement, GET /api/game/combat/definitions and /api/game/combat/sessions/{id} (active discovery), /realtime/combat and JoinCombatSession, existing actions/retreat/release and consumables/use routes. Commands carry a unique action id and current server state version, with the inventory row version for consumables. REST snapshots remain authoritative; no desktop calculation awards rewards. These adapters have offline test coverage but require live Android-to-desktop integration testing. Group loot, raid-specific mechanics/UI and recovery travel are not complete.

### Alpha 0.0.31

The desktop build uses the existing Android contracts. It subscribes to /realtime/chat and /realtime/social and refreshes authorized histories and snapshots over HTTP. Public, party and Tell messages use distinct routes and fresh client message identifiers. The party invitations endpoint owns any implicit party creation. Guild and social writes use the existing authenticated routes.

Party travel uses /api/game/party/local-session and its move and exit actions. Movement carries the session ID, expected state version and next movement sequence. An active visit uses server coordinates for local map rendering without sending those coordinates through UpdatePresence. Revival offers use /api/game/revival/offer/{characterId} with the class ability method only for class revivals. No server code or live account was changed.

### Alpha 0.0.34

No server changes. Occupancy, home and zone snapshots can advance the Tavern clock. A repeated timestamp retains its original receive time. Roster data can still change. The client retries missing mercenary quotes after five seconds and keeps the last valid roster on transient failure. Dialogue requires the room start time, occupant presence and local chat permission. The live frequency of duplicate timestamps is unknown.

### Alpha 0.0.33

Guild Hall entry uses POST /api/game/home/guild/enter and exit uses POST /api/game/home/leave. The home hub loads zone, occupancy, furnishings and service snapshots. TransitionZone carries the instance, transition key and expected state and zone revisions. A proximity call leaves before the crossing and requests a fresh grant for the confirmed zone. Presence distinguishes the courtyard from indoor guild areas.

The Treasury uses /api/game/home/guild/{instanceId}/access, /vault and /vault/log under the same instance path, with /api/game/home/storage for inventory and storage transfers. Server ranks, item versions, storage and inventory revisions guard changes. Vault retries reuse the original action ID. Preview sends no bank transactions.

The Tavern requests the roster with action sync from /api/game/party/mercenaries. Ambient dialogue is scheduled locally from openedAt and the occupancy server clock. It is never submitted as player chat. No server patch is included.

### Alpha 0.0.32

Trade uses /api/game/trade/state, invitations and sessions plus the existing social notifications. Offer writes include inventory row versions and the reviewed session revision. Confirmation carries that revision. Never infer completion from a successful transport alone.

Discord uses /api/game/social/discord, link and unlink, and party-voice and hall-voice join, refresh and leave. The temporary protocol registration is for user-initiated browser authorization only. Proximity calls require the current instance, floor, zone and zone revision. The speaker meter checks brief levels in memory for a solo call. Rich Presence uses fixed Android phrases and optional party size. World event activity checks the current spawn against /api/game/world-events/nearby.

The home snapshot is checked before public joystick admission. The Tavern uses /api/game/home/tavern/unlock, /api/game/home/tavern/enter, /api/game/home/leave and /realtime/home. While indoors, the client does not start public presence or a party tether. The home hub owns room movement, occupant updates, zone geometry and the 12-second heartbeat. On exit the client checks the server's current home state before re-entering the outdoors. No server patch or live account mutation was performed.
