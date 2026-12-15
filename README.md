# RibbonWM

A small scrolling window manager for Windows. Your applications live on a horizontal strip, keep their widths as more windows open, and slide into view as you navigate with the keyboard.

**Version 0.1.0 is a working native prototype.** It manages real application windows on the primary display. Smooth movement, stable ordering, and an easy way back to ordinary Windows are its priorities.

## Run

Extract the standalone ZIP and open **RibbonWM.exe**. No separate .NET installation is needed for the standalone release. Windows 11 x64 is the initial target.

RibbonWM opens **paused**. Select **Try sample windows** to practice with five disposable windows. Select **Pause & restore** when finished, then **Start my windows** to manage your own open windows. Close another tiling manager first so the two apps do not compete.

The app stays in the notification tray if you choose **Minimize to tray**. Closing its main window exits and restores your windows. There is no automatic startup, account, network service, or telemetry.

## Shortcuts

| Shortcut | Action |
| --- | --- |
| Ctrl + Alt + Left / Right | Focus the neighboring window; scroll only when needed |
| Ctrl + Alt + W | Cycle focused width: 50%, 66%, 100% |
| Ctrl + Alt + Shift + Left / Right | Reorder the focused window |
| Ctrl + Alt + F | Release focused window to floating for this session |
| Ctrl + Alt + P | Pause/resume the current mode |
| Ctrl + Alt + R | Show the controls |
| Ctrl + Alt + Escape | Pause, restore all managed windows, and show controls |

The ends of the strip do not wrap. Left/right supports key repeat. All other commands trigger once per press. Shortcuts are fixed in this first release; RibbonWM reports unavailable bindings and refuses to start without navigation and the emergency restore shortcut.

## Predictable behavior

- Existing windows initially enter in left-to-right order. New windows enter to the right of focus.
- Opening another window does not change existing window widths.
- Navigation preserves the camera position while the selected window is already fully visible.
- A 210 ms cubic ease-out animation follows focus. A new command interrupts the previous movement from its current position; it is never queued behind it.
- A closed window leaves the strip. Closing the focused window selects its right neighbor, or its left neighbor at the end.
- Dialogs/owned windows remain floating. Alt+Tab to a managed window reveals it on the strip.
- Pausing restores the original position, size, maximized state, and window region. A separate recovery process restores these after the main process exits unexpectedly. Starting RibbonWM also attempts recovery of a leftover session file.

Set duration (0 means instant), gaps, default width, and process exclusions in the controls. Default-width changes apply to new admissions. Process exclusions are checked on admission; pause/start to reapply exclusions to an existing session. Use process names such as `notepad`, `Code`, or `chrome`, with optional `.exe` suffixes.

Preferences and bounded diagnostic logs are local in `%LOCALAPPDATA%\RibbonWM`. Window titles and document contents are not written to diagnostic logs. The recovery file contains window/process identifiers, placement coordinates, and original clipping regions. It is cleared after restoration. `--data-dir PATH` overrides this directory for development/testing.

## Build

Install the .NET 10 SDK, or run the included bootstrap script to download the official SDK into the ignored `.tools` directory:

```powershell
.\scripts\bootstrap.ps1
.\scripts\build.ps1
```

The build script compiles the app, runs the core tests, publishes a standalone x64 release, and creates `artifacts\RibbonWM-v0.1.0-win-x64.zip`. It does not publish to GitHub or change your Windows startup configuration.

For a smaller developer build using your installed .NET desktop runtime:

```powershell
.\scripts\build.ps1 -FrameworkDependent
```

To run the native integration test, **close RibbonWM and its samples first**:

```powershell
.\scripts\smoke.ps1
```

It launches only generated sample windows, checks admission/navigation/widths/reordering/close/release/restore, forcibly terminates a separate test controller, verifies watchdog recovery, then cleans up its own windows. Results are saved under `artifacts\smoke`. It does not enroll your everyday applications. Run this in an interactive Windows session; GitHub's headless builds run the core tests instead.

## Source

- `src/RibbonWM.Core`: platform-independent strip and interruptible animation model.
- `src/RibbonWM.App`: WPF controls, native Windows integration, keyboard shortcuts, sample clients, recovery helper, and desktop smoke test.
- `tests/RibbonWM.Tests`: dependency-free executable test suite, including 5,000 randomized layout operations.
- `scripts`: SDK bootstrap, build/package, smoke test, and private GitHub repository setup.
- `.github/workflows`: Windows build/test workflow and release packaging on version tags.

The Windows layer uses a small explicit P/Invoke surface so the prototype has no external NuGet dependencies. Movement is applied in batches through Win32. WPF renders the controls and strip preview; the actual application windows move through native APIs. Frame events drive animation while visible, with a timer fallback when controls are hidden.

## Current limits

- The primary display has one strip. Independent strips per monitor and Windows virtual desktop integration are future work.
- The strip is clipped to its viewport, including when another monitor is adjacent. Monitor/work-area changes pause the session and restore windows; start again afterward.
- Fullscreen games, protected/elevated windows, unusual custom window regions, and apps that enforce their own placement may not cooperate. Release or exclude these applications.
- Very narrow presets can conflict with application minimum sizes. Browser, editor, and terminal compatibility still needs broader testing; current automated desktop coverage uses this project's sample clients.
- Frame pacing depends on the system and application repaint behavior. The native test checks intermediate frames and continuous retargeting, not a guaranteed frame rate.
- Released windows rejoin after the next pause/start. Manual dragging/resizing is temporary; the next strip command reapplies the layout.
- No custom keybinding editor, installer, signing, automatic updates, or startup integration in 0.1.

## Version control

This is an independent Git repository. The source and automation are tracked; SDK downloads, builds, logs, and local recovery state are ignored.

After signing in with GitHub CLI:

```powershell
.\scripts\github.ps1
```

This creates a **private** `RibbonWM` repository under the authenticated account and pushes the existing local history. Use `-Visibility public` only if you want the source public. Use feature branches for changes and version tags such as `v0.1.0` to trigger draft release packaging. GitHub Actions builds on pushes and pull requests.

MIT licensed. The code is original; no existing window manager is bundled or required.
