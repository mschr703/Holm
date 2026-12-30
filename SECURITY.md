# Holm Local data handling

This file describes the changes in the independent Holm Local fork. Review the build and its source before enabling an integration. The limits depend on your provider and may be stale or unavailable.

## Local desktop features

The overlay uses the OS for displays, power, volume controls, active media and fullscreen detection. Disabling media controls stops player subscriptions. The mixer can show audio-session names. Browser detection only requests a program name for maximized windows when enabled. Windows may also check a fullscreen window to distinguish it from the desktop. The file shelf remembers paths. Notes, reminders and settings are local files in plain text. Anyone who can access your user files may be able to read them.

Download monitoring, Bluetooth scanning, the global shortcut, reactive equalizer and autostart are optional. Hiding the notch reserves the shortcut so you can reopen it. The calculator and manual setup can write to the clipboard when you click Copy. The app has no clipboard history. No server, friend list, social profile, presence upload or updater is included.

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
