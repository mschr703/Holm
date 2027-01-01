# Holm Local data handling

This file describes the changes in the independent Holm Local fork. Review the build and its source before enabling an integration. The limits depend on your provider and may be stale or unavailable.

## Local desktop features

The overlay uses the OS for displays, power, volume controls, active media and fullscreen detection. Disabling media controls stops player subscriptions. The mixer can show audio-session names. Browser detection only requests a program name for maximized windows when enabled. Windows may also check a fullscreen window to distinguish it from the desktop. The file shelf remembers paths. Notes, reminders and settings are local files in plain text. Anyone who can access your user files may be able to read them.

Download monitoring, Bluetooth scanning, the global shortcut, reactive equalizer and autostart are optional. Hiding the notch reserves the shortcut so you can reopen it. The calculator and manual setup can write to the clipboard when you click Copy. No server, friend list, social profile, presence upload or updater is included.

## Optional extras

A fresh profile starts with these four switches off. You can enable each feature separately from the usage providers. If a preference cannot be saved, enabling fails. Disabling still stops the feature for the session and shows a warning.

- **Weather** sends the submitted city or postal code and UI language to [Open-Meteo geocoding](https://open-meteo.com/en/docs/geocoding-api). Selecting a result saves its name, label and coordinates in local settings. For a manual place, the [forecast service](https://open-meteo.com/en/docs) receives coordinates rounded to four decimal places. **Approximate location** asks Windows or GeoClue at refresh time and rounds the result to one decimal place before requesting a forecast. Holm does not save that position. Forecasts refresh every 30 minutes and retry after five minutes on service failure. If system location is unavailable, you can retry in Extras or switch back to a manually selected place. Turning weather off cancels requests and keeps the selected place. Use **Forget city** to erase the selection.
- **Lyrics** can send track title, artist and, when available, album and duration to [LRCLIB](https://lrclib.net/docs) when you open the media player in the notch. Media controls must also be on. Synced text is held in memory for the current track. Switching off cancels the lookup and clears the text.
- **Clipboard history** listens for new copies on Windows or via XFixes on X11. Holm keeps up to 20 text or image entries in memory, including up to 32 MiB of compressed image data. It skips recognized private formats. Unmarked passwords or other sensitive material can still appear. Clicking an entry puts it back on the system clipboard.
- **Notifications** uses the Windows notification listener if permission is available. Windows returns a snapshot of current alerts, from which Holm keeps only new ones. Linux listens for desktop Notify calls if the session bus permits this. Up to 20 previews stay in memory. By default the closed notch shows the app name and count. Open the list to read messages.
- **Discord preview** is a separate opt-in under Alerts. Anyone viewing your screen can see the notification title and one line of text for a few seconds. Holm uses the app name supplied by the desktop to select this layout. A matching name is no proof of the sender's identity. Holm uses the first character of the title for the avatar and never connects to Discord or fetches profile photos. The same hidden apps, mute and quiet hours rules apply.
- **Separate Discord notch** changes where enabled previews and calls appear. It grants no permissions. Previews can appear beside an open main notch. Hovering over a detached call opens its participant view with the same visibility and access as the call tab.

Disabling either history clears its in-app list. With **Clear protected copies** enabled separately, Holm still watches clipboard markers. It asks the OS to clear a recognized private copy after 30 seconds if the clipboard is unchanged. Clearing a list in Holm does not erase the OS history. Quiet hours, hidden app names and exception rules are saved locally. These filters apply to Holm alone.

Weather and lyrics requests go directly over HTTPS. The service receives the network address of the connection. Turning a feature off cannot recall a request already sent. Holm does not send clipboard contents or notification previews to these services.

## Desktop tools

New tools are optional. Web requests disclose the connection's IP address to their destination.

- **Color picker** takes a one-time screenshot when you start a pick. The overlay discards the frame when closed. On Linux the desktop portal or screenshot utility may create a file. **Screenshot preview** watches for new PNG files in the OS Screenshots directory. **Text recognition** runs Windows OCR or local Tesseract on a preview or a PNG you choose and can copy the recognized text. A saved QR or screenshot may contain secrets. Protect it separately.
- **Network** displays local interface data and may display the Wi-Fi name when allowed. Starting the speed test contacts Cloudflare, can transfer hundreds of MB and may show your public IP. Connection, VPN, USB, free space and Caps Lock indicators use system information. A VPN indication is a best-effort system status. Eject a removable drive only after saving your work.
- **Media keys** can take over supported volume and playback keys while enabled. **Privacy**, **calls** and **Handy** query OS reports of microphone use. Only the privacy switch requests camera status. App names and timing can be incomplete. Muting changes the system microphone for other apps too. Auto-pause can control the active media session. Dictation is handled by the separately installed Handy application.
- **Discord call overlay** is a separate Windows opt-in. The OS reports microphone use, which estimates the start time and can include microphone tests. The open call view uses Windows UI Automation to read the current call's participant list, speaking labels and paired local controls. A minimized Discord window can still supply this information. A click on a supported control requests a change in Discord and can turn your microphone back on. These buttons never send global shortcuts or change the Windows microphone. Missing controls remain disabled.
- **Compact Discord participants** is off by default. When enabled, the separate notch continues reading the active call's roster through accessibility even without hovering. Others looking at the screen can see portraits or initials, names on hover and any available speaking status. Closing or hiding both views discards the roster. Holm makes no Discord service requests, reads no Discord credentials, records no audio and stores no call history.
- **Discord profile pictures** is a separate Windows opt-in. While a call view is active and the matching voice rows are visible, Holm asks Discord to paint the left part of its window into a temporary local buffer ending at the avatar column. Only the round portraits in those rows are kept in memory for the active view. The window can be covered. Minimizing it stops sampling, so new portraits and some speaking indicators may be unavailable. No desktop capture, image uploads or image files are involved.
- **Settings backup** is a readable JSON file. It can contain the selected weather location, monitor name, notification filters, custom design and enabled integrations. Keep it private and only restore files you trust. Restoring can enable local integrations and startup after confirmation. The backup excludes credentials, lock hashes, authentication keys, report paths, notes, reminders, shelf contents, call pictures and histories. Device permissions and provider access must be set up separately.
- **Search** opens the selected provider in your browser when you submit. **AI launcher** opens the selected website without attaching a query. Files on the shelf stay local.
- **Settings lock** gates the settings UI. It does not encrypt the profile or replace operating system access controls. **PingID** is for [organizations allowing an external authenticator](https://docs.pingidentity.com/pingid/pingid_service_management/pid_configuring_authenticator_app_authentication_for_pid.html). Supply the new TOTP setup key or select a local QR PNG. No PingID push approvals or imports from an existing authenticator. The optional key is encrypted locally with AES-GCM using a separate passphrase derived with PBKDF2-SHA256. Treat the QR image and passphrase as sensitive. The first pairing display lasts up to one minute. After unlocking in the notch the code is visible for up to 30 seconds. Turning off hides it. Removing the local key does not unregister it with PingID. Keep an alternative sign-in method.

## Provider boundaries

| Integration | Inputs | Retention |
| --- | --- | --- |
| [Codex](Holm.Core/CodexUsage.cs) | The installed CLI’s stdio replies to initialization and `account/rateLimits/read` | Numeric quota windows in process memory |
| [Claude Desktop on Windows](Holm.Platform.Windows/WindowsClaudeDesktop.cs) | Windows accessibility labels on the installed Claude app’s usage button, named progress bars and their reset captions | Usage percentages, durations and timestamps in memory |
| [Claude Code](Holm.Core/ClaudeStatus.cs) | Status line JSON passed on stdin by Claude Code | Provider, usage percentages, window durations, report time and reset timestamps in `claude-usage.json` |
| Antigravity | Local `agy usage --json` or a linked report | Quota summaries in memory |
| GitHub Copilot | `gh api` for personal AI credit usage or a linked report | Credit summaries in memory |
| Gemini CLI, Pi and Cursor | Explicitly linked JSON reports or Cursor CSV | Reported limits, context, token or cost summaries in memory |

Holm keeps enabled provider IDs and selected report paths in settings. A linked file replaces that provider's CLI query. Use exported summaries only. For example, a JSON report can include `provider`, `reported_at`, `used_percent`, `resets_at` and `total_tokens`. Files refresh about every 30 seconds and CLI queries about every five minutes. Each CLI handles its own sign-in and may contact its service. Context usage and token counts differ from subscription quotas.

Use a trusted installation of the CLI and keep your PATH under your control. Enabling Codex allows Holm Local to start that program. Codex may contact OpenAI and handles its own authentication. Holm Local does not request a session, send a prompt or open credential files, transcripts or chat databases.

Claude Desktop has its own opt-in. Holm checks the package family and the owning process of the Claude window, then asks Windows for matching usage controls. It does not open a window, click, capture screenshots, inspect browser tabs, read chats or access login files. The check runs about every 30 seconds in the background and every five seconds when Claude is in front. Support depends on the app's German or English accessibility labels. The second meter expires after 15 minutes or earlier on a reset or a changed badge. Disconnecting clears the readings.

Claude Code can include other fields such as the working directory in the input it sends to status line programs. The handler extracts only the two rate-limit windows. It never follows a transcript path. Connecting needs your confirmation before writing the `statusLine` property under `CLAUDE_CONFIG_DIR` or `~/.claude`. Custom commands are preserved. Disconnect before moving the executable. Fresh terminal reports take precedence. Holm never combines windows from the terminal and desktop sources.

## Local files and removal

Quit via the notch menu. To remove the app, disconnect the providers and turn off autostart first, then remove the unpacked application. You can optionally remove the `HolmLocal` data directory after saving any notes or reminders you want to keep. Removing it will erase those notes and settings. This fork does not import or delete upstream Holm data.

Do not attach real CLI responses, Claude settings or personal configuration files to public bug reports. Reproduce problems with synthetic data where possible.
