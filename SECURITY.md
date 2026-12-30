# Holm Local data handling

This file describes the changes in the independent Holm Local fork. Review the build and its source before enabling an integration. The limits depend on your provider and may be stale or unavailable.

## Local desktop features

The overlay uses the OS for displays, power, volume controls, active media and fullscreen detection. Disabling media controls stops player subscriptions. The mixer can show audio-session names. Browser detection only requests a program name for maximized windows when enabled. Windows may also check a fullscreen window to distinguish it from the desktop. The file shelf remembers paths. Notes, reminders and settings are local files in plain text. Anyone who can access your user files may be able to read them.

Download monitoring, Bluetooth scanning, the global shortcut, reactive equalizer and autostart are optional. Hiding the notch reserves the shortcut so you can reopen it. The calculator and manual setup can write to the clipboard when you click Copy. No server, friend list, social profile, presence upload or updater is included.

## Optional extras

All four switches start off. Changing one leaves the others and both usage providers alone. If a preference cannot be saved, enabling fails. Disabling still stops the feature for the session and shows a warning.

- **Weather** sends the submitted city or postal code and UI language to [Open-Meteo geocoding](https://open-meteo.com/en/docs/geocoding-api). Selecting a result saves its name, label and coordinates in local settings. The [forecast service](https://open-meteo.com/en/docs) receives coordinates rounded to four decimal places. Forecasts refresh every 30 minutes and retry after five minutes on failure. Turning weather off cancels requests and keeps the selected place. Use **Forget city** to erase the selection.
- **Lyrics** can send track title, artist and, when available, album and duration to [LRCLIB](https://lrclib.net/docs) when you open the media player in the notch. Media controls must also be on. Synced text is held in memory for the current track. Switching off cancels the lookup and clears the text.
- **Clipboard history** listens for new copies on Windows or via XFixes on X11. Holm keeps up to 20 text or image entries in memory, including up to 32 MiB of compressed image data. It skips recognized private formats. Unmarked passwords or other sensitive material can still appear. Clicking an entry puts it back on the system clipboard.
- **Notifications** uses the Windows notification listener if permission is available. Windows returns a snapshot of current alerts, from which Holm keeps only new ones. Linux listens for desktop Notify calls if the session bus permits this. Up to 20 previews stay in memory. The notch shows an app name and count. Open the list to display titles and message text.

Switching off clipboard history or notifications stops its listener and clears the corresponding in-app list. The operating system retains control of its own clipboard, history, alerts and access permissions. Clearing Holm's list does not change them.

Weather and lyrics requests go directly over HTTPS. The service receives the network address of the connection. Turning a feature off cannot recall a request already sent. Holm does not send clipboard contents or notification previews to these services.

## Provider boundaries

| Integration | Inputs | Retention |
| --- | --- | --- |
| [Codex](Holm.Core/CodexUsage.cs) | The installed CLI’s stdio replies to initialization and `account/rateLimits/read` | Numeric quota windows in process memory |
| [Claude Code](Holm.Core/ClaudeStatus.cs) | Status line JSON passed on stdin by Claude Code | Provider, usage percentages, window durations, report time and reset timestamps in `claude-usage.json` |

Use a trusted installation of the CLI and keep your PATH under your control. Enabling Codex allows Holm Local to start that program. Codex may contact OpenAI and handles its own authentication. Holm Local does not request a session, send a prompt or open credential files, transcripts or chat databases.

Claude Code can include other fields such as the working directory in the input it sends to status line programs. The handler extracts only the two rate-limit windows. It never follows a transcript path. Connecting needs your confirmation before writing the `statusLine` property under `CLAUDE_CONFIG_DIR` or `~/.claude`. Custom commands are preserved. Disconnect before moving the executable.

## Local files and removal

Quit via the notch menu. To remove the app, disconnect the providers and turn off autostart first, then remove the unpacked application. You can optionally remove the `HolmLocal` data directory after saving any notes or reminders you want to keep. Removing it will erase those notes and settings. This fork does not import or delete upstream Holm data.

Do not attach real CLI responses, Claude settings or personal configuration files to public bug reports. Reproduce problems with synthetic data where possible.
