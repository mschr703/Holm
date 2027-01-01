# Holm Local changes

## [2.10.5](https://github.com/mschr703/Holm/releases/tag/v2.10.5)

- Turn on ChatGPT alerts under Alerts to see a short status card for a response, a question or an approval request. Holm uses desktop notifications and keeps chat titles and answer previews out of the card and the matching list entries.
- Questions and approval requests stay visible longer. A simultaneous completion cannot replace them. The switch is included in settings exports and starts off for older backups.

## [2.10.4](https://github.com/mschr703/Holm/releases/tag/v2.10.4)

- Joining a call opens the detached Discord notch from the edge nearest the main notch. The timer and portraits follow the outline into place. The motion follows the existing animation and bounce settings.
- Leaving folds the notch away even when the controls were expanded. A quick rejoin reverses the transition. Voice controls and portraits are cleared as soon as the call ends.

## [2.10.3](https://github.com/mschr703/Holm/releases/tag/v2.10.3)

- On Windows, an optional Discord StreamKit voice widget can update the roster, pictures and speaking rings while Discord is minimized. Authorize StreamKit in Discord first. Server voice channels must be identifiable. The local view remains available without StreamKit.
- Preserve existing custom design files during settings import. Changed files get a backup and equivalent designs retain comments and metadata. Older profiles leave the new network option off.
- Export and restore a single settings file under Backup. It includes the selected design, layout, feature switches and startup preference. Account credentials and local content stay on the device.
- The Discord call view matches the main notch. The optional compact row keeps up to five participants and a count visible. Profile pictures are a separate option on Windows. The Discord badge disappears when participants are visible and green rings appear only for active speakers.
- Recognize the current Windows Discord voice channel and German audio switches, including minimized windows that still expose their controls. Failed clicks show a brief hint.
- Discord can now open in its own notch next to the main one. Use the Position menu or the arrows in a call to detach and reattach it. Existing permissions and alert filters still apply.
- Added a Position menu for the left edge, centre, right edge and free dragging. The notch can now reach either edge of the selected display and opens towards the centre.
- Added an optional Discord card under Alerts. It shows the desktop notification title, an initial and one line of text for a few seconds. It uses the existing notification permission, filters and quiet hours. Message previews default to off.
- Added an independent Discord call tab under Privacy on Windows. The compact view estimates duration from microphone use. The open view can show visible participants, speaking indicators and Discord's own mute and deafen controls where the desktop client exposes them to accessibility tools. The tab defaults to off.

## [2.10.2](https://github.com/mschr703/Holm/releases/tag/v2.10.2)

Forked from [Holm 2.10.1](https://github.com/ademerci/Holm/tree/575524cac9b09bf85e5816e0dd70369c7547bafd).

- Removed Holm accounts and profiles, social features, messages, file transfer, built-in calls, screen sharing, remote sync, web services, automatic updates and release publishing.
- Excluded phone linking, the browser extension and achievements.
- Added an Extras page with separate switches for weather, synced lyrics, clipboard history and notifications. All four start off.
- Weather uses a chosen city or optional approximate system location. Lyrics load only for the open player. Clipboard and notification history stay in memory and clear when switched off.
- Added desktop status switches for network and VPN changes, removable drives, low disk space, Caps Lock and volume or media key handling. Network details and a manual speed test are separate.
- Added a one-shot color picker, screenshot preview and local OCR, web search, a browser-based AI launcher, and usage reports for Antigravity, GitHub Copilot, Gemini CLI, Pi and Cursor.
- Added optional camera and microphone indicators, external call detection and music pause, Handy recording status, clearing of protected copies, unread counts, quiet hours, exclusions and exceptions.
- Added a settings lock and optional local TOTP enrollment for PingID organizations that support an external authenticator.
- Added sky colors, jelly motion, a virtual pet and a winter scene. Each group can be disabled.
- Kept local desktop controls, media, clock, timers, notes, reminders, calculator, file shelf, design customization and optional download and Bluetooth features.
- Added separate controls for Codex and Claude Code usage. Removed transcript, command history and credential readers.
- Added an independent Windows option for reading the Claude Desktop usage indicator. Connected providers stay visible with a dash while a measurement is unavailable. A reported zero still shows as 0%.
- Added optional clock and battery pins to the closed notch. Claude and Codex rings can be hidden individually while keeping both providers connected.
- Separated local settings, autostart and single-instance handling from upstream Holm.
- Added regression tests for provider data, configuration changes and the packaged application.

See the [upstream changelog](https://github.com/ademerci/Holm/blob/575524cac9b09bf85e5816e0dd70369c7547bafd/CHANGELOG.md) for earlier releases.
