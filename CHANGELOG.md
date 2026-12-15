# Changelog

## 0.3.0

- Default width now accepts a custom percentage from 33% to 100%, with inline validation and saved custom values.
- Added Slide only: focus stays centered and navigation translates windows horizontally without resizing.
- Explicit width presets apply once, with no width/height animation; movement uses native no-size flags.
- Added intermediate-frame size checks and native resize-request checks for navigation, rapid retargeting, and explicit width changes.

## 0.2.0

- Added illustrated choices for side-by-side and centered-main layouts, with live switching and automatic preference saving.
- Centered main follows keyboard focus: the selected window becomes the wide center, with narrower neighbors on each side.
- Preserved ordering and preferred widths when switching back to side by side.
- Added centered-layout geometry, animation interruption, native-window, and preference migration checks.
- Versioned build directories preserve older running releases; test controllers no longer reserve global shortcuts.

## 0.1.0

- Native horizontal scrolling strip on the primary Windows display.
- Interruptible ease-out movement with stable widths and window order.
- Global focus, width, reorder, release, pause, show, and restore shortcuts.
- Local preferences, tray controls, and isolated sample mode.
- Original placement/region restoration and independent crash-recovery helper.
- Core tests, native desktop smoke tests, standalone packaging, and GitHub workflows.
