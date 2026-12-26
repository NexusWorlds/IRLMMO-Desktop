# IRLMMO | Terms and privacy review

Prepared 24 December 2026 for Nexus Worlds. These drafts have no effective date. Open terms.html or privacy.html from the same extracted folder. Both pages contain the IRLMMO logo and can be printed. No MSI replacement is needed to host them.

## Pass 6 review

Verify call-scoped playback, microphone controls and the block behavior described in the privacy draft. Confirm that no support logs contain tokens, callback links, call secrets or audio. Obtain a live recording with consenting test users separately.

## Pass 5 review

Check the new Ignore disclosure, retention after unlink and account deletion, and the effects of removing friends on Discord. Verify both sides of invitation filtering, including the temporary invitation shown after sign-in, before publishing.

## Pass 4 review

The drafts now cover the one-time age declaration and optional guest profile. Before enabling guests publicly, test how Discord handles merge, unmerge, blocks, retention and guest deletion requests. The server remembers confirmation until account deletion. Stopping guest access pauses game use. Confirm the deletion workflow separately with support and Discord. Assess age assurance for each market before relying on the declaration. No public policy or Developer Portal value was changed.

## Decisions before publishing

1. Confirm the legal operator name, applicable regions and contact details. Replace the bracketed support and privacy contacts with a monitored channel that works without a Discord account. Test a deletion request and a moderation appeal. Do not require passwords or sign-in codes.
2. Confirm the minimum game age, parental permission process and how age limits apply to existing accounts. Review the proposed test reset, virtual goods, conduct and moderation terms. Have qualified counsel check the text for the actual markets and business model.
3. Check the production database, web and API logs, providers and backups. Verify storage regions, actual retention periods, access and deletion handling for account records, precise location, activity history, chat, reports, Discord identifiers, tokens and voice. Add any processing not described, including analytics or purchases if enabled. Distinguish display of position in the game from sharing on Discord.
4. Confirm optional permission prompts and account controls match deployed builds. Check Discord token revocation, stopping linked and local presence, visibility after blocking, and whether additional age controls are needed before release.
5. After approval replace the review label and date with the effective date. Upload only the two approved HTML pages to the public website root and link them in the site footer and game. Check that both links open while signed out, on a phone and on Windows. Do not upload this checklist or a debug APK.

## Proposed portal values after publication

- Terms of Service URL — https://irlmmo.nexusworlds.com/terms.html
- Privacy Policy URL — https://irlmmo.nexusworlds.com/privacy.html
- General Information — https://discord.com/developers/applications/1578606018185924701/information

The homepage remains the download destination. Its URL should not be used for both policies. Do not use these proposed URLs until the approved pages are online. Saving the two values does not complete Social SDK communications review.

## Reference material

- Discord developer obligations for privacy, data sharing and deletion — https://support-dev.discord.com/hc/en-us/articles/8562894815383-Discord-Developer-Terms-of-Service
- Discord Social SDK terms — https://support-dev.discord.com/hc/en-us/articles/30225844245271-Discord-Social-SDK-Terms
- Discord review requirements — https://docs.discord.com/developers/discord-social-sdk/core-concepts/communication-features
- Canadian guidance on meaningful consent — https://www.priv.gc.ca/en/privacy-topics/collecting-personal-information/consent/gl_omc_201805/
