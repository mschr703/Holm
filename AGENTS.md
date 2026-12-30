# Holm Local contributor guide

Modified for this fork of Holm. The [upstream guide](https://github.com/ademerci/Holm/blob/575524cac9b09bf85e5816e0dd70369c7547bafd/AGENTS.md) describes the parent project and its release process.

## Architecture

- `Holm.App` contains Avalonia views and window state. The settings pages are built in `NotchWindow.Settings.cs`. Keep both the classic and instrument layouts usable. Use the active design’s ink, accent and other theme colors.
- `Holm.Core` holds portable logic, private storage, settings, timers and usage reports. Keep quota parsing independent of any desktop or real account.
- `Holm.Platform` declares system interfaces. `Holm.Platform.Windows` and `Holm.Platform.Linux` implement them. Use a platform capability flag for features that cannot be offered on both systems.
- `Holm.Tests` contains xUnit tests. `tools/selftest` tests the packaged app and compares screenshots.

The desktop should work without an account. Optional provider features start off and are controlled independently. Avoid storing identifying information in logs, settings, tests and screenshots.

## Check a change

Use .NET 10. Run `dotnet test Holm.Tests -c Release` and `dotnet build Holm.App -c Release` on each target. Windows can also build `Holm.slnx`. Set `HOLM_SELFTEST` to an empty scratch directory to exercise the UI with synthetic usage samples. On headless Linux run the app under Xvfb. The test writes screenshots and a text report.

- Keep Windows and Linux in every build. The matrices in `cross-platform.yml`, `dev-release.yml` and `release.yml` must include both `windows-latest` / `win-x64` and `ubuntu-latest` / `linux-x64`. A change is complete once both systems pass builds, tests and the self-test. Both manual checks produce test builds only.
- Preserve the runtime footprint MSBuild properties in `Holm.App/Holm.App.csproj`.
- Check icon codepoints against `tools/icon-font/icons.txt` and the bundled HolmIcons font. Check both desktop layouts, including light themes.
- Publish portable test packages with `dotnet publish Holm.App -c Release -r <rid> --self-contained -p:PublishSingleFile=true -p:PublishReadyToRun=true -p:DebugType=none` for both RIDs. Include the license and notices.
- Use `Holm-<version>-test-build.<n>.exe` and `Holm-<version>-test-build.<n>-linux-x64`, incrementing the test number. Reserve `Holm.exe` and `Holm` for official releases. Never publish a release without an explicit request.

## Collaboration

- Make one branch per change from the current origin base. Use lowercase ASCII names such as `feature/local-only` or `fix/volume-slider`. Merge only when requested. Preserve Git author configuration.
- Write a plain English commit subject of at most 72 characters, without a final period. Explain the reason and checks when helpful. Credit the AI assistant used in the final `Co-Authored-By` line. PRs describe the changes, tests, self-test and builds.
- The version comes from `Holm.App/Holm.App.csproj`. Raise it in the first app change after a release. Keep the same island for patches. Choose a new island for a new minor series.
