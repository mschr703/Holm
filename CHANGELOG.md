# Holm Local changes

## 2.10.2 (test build)

Forked from [Holm 2.10.1](https://github.com/ademerci/Holm/tree/575524cac9b09bf85e5816e0dd70369c7547bafd).

- Removed Holm accounts and profiles, social features, messages, file transfer, calls, screen sharing, remote sync, web services, automatic updates and release publishing.
- Removed screen capture, phone integration, dictation, the browser extension, pets and achievements.
- Added an Extras page with separate switches for weather, synced lyrics, clipboard history and notifications. All four start off.
- Weather uses a manually chosen city. Lyrics load only for the open player. Clipboard and notification history stay in memory and clear when switched off.
- Kept local desktop controls, media, clock, timers, notes, reminders, calculator, file shelf, design customization and optional download and Bluetooth features.
- Added separate controls for Codex and Claude Code usage. Removed transcript, command history and credential readers.
- Separated local settings, autostart and single-instance handling from upstream Holm.
- Added regression tests for provider data, configuration changes and the packaged application.

See the [upstream changelog](https://github.com/ademerci/Holm/blob/575524cac9b09bf85e5816e0dd70369c7547bafd/CHANGELOG.md) for earlier releases.
