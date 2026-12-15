# RibbonWM

A small scrolling window manager for Windows. Your applications live on a horizontal strip and slide into view as you navigate with the keyboard. Choose side by side, a wide centered main, or horizontal-only sliding with fixed window sizes.

**Version 0.4.0 is a working native prototype.** It manages real application windows on the primary display. Smooth movement, stable ordering, and an easy way back to ordinary Windows are its priorities.

## Run

Extract the standalone ZIP and open **RibbonWM.exe**. No separate .NET installation is needed for the standalone release. Windows 11 x64 is the initial target.

RibbonWM opens **paused**. Select **Try sample windows** to practice with five disposable windows. Select **Pause & restore** when finished, then **Start my windows** to manage your own open windows. Close another tiling manager first so the two apps do not compete.

The app stays in the notification tray if you choose **Minimize to tray**. Closing its main window exits and restores your windows. There is no automatic startup, account, network service, or telemetry.

## Layouts

Select a layout using the three illustrated choices above the strip preview. Changes apply immediately and are saved automatically, including when RibbonWM is paused.

| Layout | Behavior |
| --- | --- |
| **Side by side** `[ ] [ ]` | Original scrolling strip. Each window keeps its preferred width; the viewport scrolls only when needed. |
| **Centered main** `[ ] [    ] [ ]` | The focused window sits in the middle, with its previous and next neighbors on the sides. Left/right navigation promotes the selected window into the wide center. |
| **Slide only** | Focus stays centered while every window keeps its saved width and height during navigation. The strip translates horizontally, with neighboring windows partially visible at the edges. |

The centered layout starts with a 50% main window and 25% neighbors, after allowing for gaps. `Ctrl+Alt+W` widens the main to 66% or 100%; the sides share the remaining space. At 100%, neighbors are off screen. At strip ends, the missing neighbor's space stays empty so the main remains centered. On narrow displays the side windows may be partly clipped to keep useful minimum widths.

Switching layouts preserves window order and each window's preferred width. Returning to side by side restores those widths. Existing 0.1 preferences default to the original side-by-side layout.

Slide only uses the same width presets as side by side, and centers focus on every navigation command. It never animates dimensions or vertical positions. Joining the strip, switching from another layout, or explicitly changing a width preset applies the required size once; subsequent movement uses Win32 move-only flags. A partially visible neighbor keeps its full window size and is clipped by the viewport. This avoids repeated application resizing during animation; actual frame pacing still depends on the system and application rendering.

In **Slide only**, enable **Freeze: click windows in place** to work across visible neighbors without shifting the strip. Ordinary clicks focus the clicked window at its current position; an ordinary click during a slide stops it in place. Hold **Ctrl+Alt while clicking** to center that window, including one that already has focus. Keyboard navigation and the window list still center the selected window. This preference saves automatically, starts off for existing settings, and applies only to Slide only. Alt+Tab focus changes also keep positions fixed while Freeze is enabled. New/closed windows and explicit layout or width changes can still rearrange the strip.

## Shortcuts

| Shortcut | Action |
| --- | --- |
| Ctrl + Alt + Left / Right | Focus the neighbor; reveal it or promote it to the center, depending on layout |
| Ctrl + Alt + W | Cycle focused width: 50%, 66%, 100% |
| Ctrl + Alt + Shift + Left / Right | Reorder the focused window |
| Ctrl + Alt + F | Release focused window to floating for this session |
| Ctrl + Alt + P | Pause/resume the current mode |
| Ctrl + Alt + R | Show the controls |
| Ctrl + Alt + Escape | Pause, restore all managed windows, and show controls |

The ends of the strip do not wrap. Left/right supports key repeat. All other commands trigger once per press. Shortcuts are fixed in this first release; RibbonWM reports unavailable bindings and refuses to start without navigation and the emergency restore shortcut.

## Predictable behavior

- Existing windows initially enter in left-to-right order. New windows enter to the right of focus.
- In side by side, opening another window does not change existing window widths. Navigation preserves the camera position while the selected window is already fully visible.
- In centered main, focus determines the wide center and narrower neighbors; their positions and sizes animate as focus changes.
- A 210 ms cubic ease-out animation follows focus. A new command interrupts the previous movement from its current position; it is never queued behind it.
- A closed window leaves the strip. Closing the focused window selects its right neighbor, or its left neighbor at the end.
- Dialogs/owned windows remain floating. Alt+Tab to a managed window reveals it on the strip, except when Slide only Freeze is enabled.
- Pausing restores the original position, size, maximized state, and window region. A separate recovery process restores these after the main process exits unexpectedly. Starting RibbonWM also attempts recovery of a leftover session file.

Set duration (0 means instant), gaps, default width, and process exclusions in the controls. **Default width accepts any percentage from 33% to 100%**, including decimals such as `47.5`. Enter the number and select **Save preferences**. Invalid or out-of-range values are shown beside the field and are not saved. Default-width changes apply to new admissions; the focused-window keyboard shortcut continues to cycle the existing 50%/66%/100% presets. Process exclusions are checked on admission; pause/start to reapply exclusions to an existing session. Use process names such as `notepad`, `Code`, or `chrome`, with optional `.exe` suffixes.

Preferences and bounded diagnostic logs are local in `%LOCALAPPDATA%\RibbonWM`. Window titles and document contents are not written to diagnostic logs. The recovery file contains window/process identifiers, placement coordinates, and original clipping regions. It is cleared after restoration. `--data-dir PATH` overrides this directory for development/testing.

## Build

Install the .NET 10 SDK, or run the included bootstrap script to download the official SDK into the ignored `.tools` directory:

```powershell
.\scripts\bootstrap.ps1
.\scripts\build.ps1
```

The build script compiles the app, runs the core tests, publishes a standalone x64 release into `artifacts\RibbonWM-v0.4.0-win-x64`, and creates the matching ZIP. Each version has its own output directory, so an older running build is not overwritten. The script does not publish to GitHub or change your Windows startup configuration.

For a smaller developer build using your installed .NET desktop runtime:

```powershell
.\scripts\build.ps1 -FrameworkDependent
```

To run the native integration test, **close any RibbonWM sample windows first**:

```powershell
.\scripts\smoke.ps1
```

It launches only generated sample windows, checks all three layouts, navigation, widths, Freeze, preference persistence, reordering/close/release/restore, forcibly terminates a separate test controller, verifies watchdog recovery, then cleans up its own windows. Slide-only checks sample actual window sizes throughout navigation and verify no native resize requests are issued. Results are saved under `artifacts\smoke-v0.4.0`. Test controllers do not register global shortcuts or enroll your everyday applications. Run this in an interactive Windows session; GitHub's headless builds run the core tests instead.

Measure animation updates with the same generated clients, controls shown and hidden:

```powershell
.\scripts\benchmark.ps1
```

The report records update gaps, native work, and allocations. It measures application updates rather than displayed frames. Reports are generated locally under `artifacts` and can be deleted after testing.

## Source

- `src/RibbonWM.Core`: platform-independent strip and interruptible animation model.
- `src/RibbonWM.App`: WPF controls, native Windows integration, keyboard shortcuts, sample clients, recovery helper, and desktop smoke test.
- `tests/RibbonWM.Tests`: dependency-free executable test suite, including 5,000 randomized layout operations.
- `scripts`: SDK bootstrap, build/package, smoke test, and private GitHub repository setup.
- `.github/workflows`: Windows build/test workflow and release packaging on version tags.

The Windows layer uses a small explicit P/Invoke surface so the prototype has no external NuGet dependencies. Movement is applied in batches through Win32. WPF renders the controls and strip preview; the actual application windows move through native APIs. A monitor-rate waitable timer drives animation with the same cadence when controls are shown or hidden. It sleeps while idle and permits at most one queued or running update. Cached placements skip unchanged native moves and repeated bounds queries; motion buffers and preview visuals are reused. Discovery waits until an active slide finishes.

## Current limits

- The primary display has one strip. Independent strips per monitor and Windows virtual desktop integration are future work.
- The strip is clipped to its viewport, including when another monitor is adjacent. Monitor/work-area changes pause the session and restore windows; start again afterward.
- Fullscreen games, protected/elevated windows, unusual custom window regions, and apps that enforce their own placement may not cooperate. Release or exclude these applications.
- Very narrow presets can conflict with application minimum sizes. Browser, editor, and terminal compatibility still needs broader testing; current automated desktop coverage uses this project's sample clients.
- Frame pacing depends on the system and application repaint behavior. The native test checks intermediate frames and continuous retargeting, not a guaranteed frame rate.
- Released windows rejoin after the next pause/start. Manual dragging/resizing is temporary; the next strip command reapplies the layout.
- No custom keybinding editor, installer, signing, automatic updates, or startup integration in 0.4.

## Version control

This is an independent Git repository. The source and automation are tracked; SDK downloads, builds, logs, and local recovery state are ignored.

After signing in with GitHub CLI:

```powershell
.\scripts\github.ps1
```

For a fresh checkout without a remote, this creates a **private** `RibbonWM` repository under the authenticated account and pushes the existing local history. The existing project is at [MRKSC/RibbonWM](https://github.com/MRKSC/RibbonWM). Use feature branches for changes and version tags such as `v0.4.0` to trigger draft release packaging. GitHub Actions builds on pushes and pull requests.

MIT licensed. The code is original; no existing window manager is bundled or required.
