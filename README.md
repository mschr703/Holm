# Holm Local

A small desktop notch for Windows and Linux, forked from [ademerci/Holm](https://github.com/ademerci/Holm). It shows the time, controls media and volume, and can display how much of your Codex and Claude Code allowances you have used.

No Holm account is needed. This fork removes chat, friends, calls, presence, Beam, remote sync, the browser extension and the upstream updater. Both usage integrations start **off**.

<img src="docs/usage.png" alt="Example limits for Claude Code and Codex" width="600" />

*Illustrative readings from the desktop self-test.*

[Schnellstart auf Deutsch](LIESMICH.txt)

## Start

1. Unpack a portable test build into a folder you want to keep. The x64 builds include .NET. Run the `Holm-…-test-build.…` executable. Linux needs a desktop with X11 or XWayland.
2. Hover at the top of the screen to open the notch. Choose the gear, then **AI usage**. In German, choose **Einstellungen → KI-Nutzung**.
3. Connect either provider or both. The closed notch shows a percentage next to each ring. Hover a ring for the time windows, reset times and timestamp. Percentages mean **used**. The first active window appears in the closed notch. Older readings dim after 15 minutes. Expired windows disappear.

You can also use the clock, timer, reminders, notes, calculator, local file shelf, media player and per-app mixer. Enable download alerts or Bluetooth devices in **Local features**. Autostart, the global shortcut and audio-reactive bars are off by default. The folder button reveals a download in your file manager.

## Where the numbers come from

**[Codex](https://developers.openai.com/codex/app-server/)** uses the signed-in Codex CLI. On Windows the app looks for the native executable bundled with the Codex desktop package, then `codex.exe` on PATH. On Linux it looks for `codex` on PATH. The CLI must support `app-server`. Every five minutes while active or on manual refresh, Holm Local starts the CLI over standard input/output and requests `account/rateLimits/read`. The CLI handles sign-in and the connection to OpenAI. Holm requests that this process disable plugins, apps, startup update checks and analytics without changing your CLI configuration. Holm keeps the report in memory. An API key or a plan without account limits may give no result.

**[Claude Code](https://code.claude.com/docs/en/statusline#rate-limit-usage)** reports limits on its status line after a response on supported plans. Confirming the setup adds a `statusLine` command to Claude Code’s local `settings.json`. Restart Claude Code and send a prompt. Keep the executable in place. The command displays the reported percentages in your terminal and writes a small `claude-usage.json` file. The notch checks this file every 30 seconds. Refreshing the notch cannot force a new reading from Claude.

If you already use a custom status line, Holm Local leaves it alone. Choose **Copy command** to integrate it manually. Have your wrapper read stdin once and pass the same JSON to both commands. Send Holm Local’s output to `/dev/null` (Bash) or `Out-Null` (PowerShell) to keep your current display.

To remove the integration before moving or deleting Holm Local, choose **Disconnect** in **AI usage**. It removes its own matching command and deletes the local report. If you wrapped the command yourself, remove that call from your script too.

## Privacy and updates

Settings, notes, reminders, file shelf paths and any Claude report stay in `%LOCALAPPDATA%\HolmLocal` or the `HolmLocal` directory under your Linux configuration directory. The old Holm folder is left alone. There is no built-in updater. See [data handling](SECURITY.md) for what the optional features can access.

## Build from source

Use the .NET 10 SDK on Windows or Linux.

```sh
dotnet test Holm.Tests -c Release
dotnet run --project Holm.App -c Release
```

[Cross-platform checks](https://github.com/mschr703/Holm/actions/workflows/cross-platform.yml) build self-contained Windows and Linux test packages, exercise the packaged status line with synthetic data, run the desktop self-test and compare screenshots. Test builds are unsigned. The workflows have read-only repository access and do not publish releases.

## Credits

Holm Local modifies Holm 2.10.1 by ademerci and [its contributors](CONTRIBUTORS.md). Changes are described in [NOTICE](NOTICE) and [CHANGELOG.md](CHANGELOG.md). The [Apache 2.0 license](LICENSE) applies. The usage rings derive from [Codenotch](https://github.com/vinzdg/codenotch) by Vinz under MIT. See [third-party notices](THIRD-PARTY-NOTICES.txt).
