# VS Code Switcher for macOS

A native Swift and AppKit app for switching between windows of VS Code, VS Code Insiders, and VSCodium. The macOS implementation follows the workflows of the Windows version.

## Build and run

Requires macOS 13 or later and Xcode with Swift 6 support. There are no external dependencies; the app is built for the current Mac's architecture.

```sh
make test
make build
open "dist/VS Code Switcher.app"
```

The scripts use `/Applications/Xcode.app` for their own process without changing the system-wide `xcode-select` setting. Set `DEVELOPER_DIR` to use a different Xcode installation.

On first launch, use the button in the app to open System Settings. Drag the **VS Code Switcher** icon into the Accessibility list and enable access. You can also click **+** and choose the app from Applications. If an existing entry is enabled but access stops working after an update, remove that entry with **−** and add the app again. Accessibility permission is needed to discover and activate windows; screen recording permission is not required.

For ongoing use, move the `.app` to `/Applications` before granting permission or enabling launch at login. macOS may ask you to grant access again when the signature of a local build changes.

## Features

- Search a full list of projects, active tabs, and remote connections.
- Switch with a click or Enter, navigate with the arrow keys, and hide the panel with Escape.
- Open the switcher with **⌃⌥W** by default. The shortcut is configurable and requires at least two of Control, Option, and Command.
- Reorder projects by dragging or with **⌘⌥↑/↓** when search is empty. Multiple windows belonging to one project remain separate rows.
- Use the vertical panel by default, a horizontal panel, the full list, or a title-free strip as narrow as 68 pt. Your chosen mode is saved.
- Scroll horizontal badges with a mouse wheel or trackpad. The narrowest strip displays one project at a time.
- Move the strip with its left handle and resize it with the right handle. Its context menu can lock the position, restore the header, open settings, or hide the strip.
- Restore each mode's size and position relative to its display. If the display is disconnected, the panel returns to an available screen.
- Keep the panel above other windows, leave it open after switching, or show it on all Spaces.
- Choose the system, light, or dark theme; use emoji or letter avatars; and hide avatars in compact views.
- Open projects from the macOS menu bar and enable launch at login through `SMAppService`.
- See blue indicators for questions or confirmations and yellow indicators for completed or unread responses. Manual marking, a counter, and a filter are available.

The close button and Escape hide the app. To quit, use the menu-bar menu or press ⌘Q while the app is active.

## How automatic detection works

Project names are extracted from window titles. The parser supports standard macOS and Windows separators, editor suffixes, and SSH, WSL, Dev Container, and Codespaces labels. A custom `window.title` can omit information or use an ambiguous order. The original title is available in the tooltip.

A live window's identity does not depend on its title. Saved project preferences use the editor, project name, and remote label as a key. Two directories with the same displayed name on the same host can share their avatar and order because the standard title does not contain the full workspace path; both windows still appear in the list.

Claude Code detection uses Accessibility heuristics rather than Claude's internal API. It depends on the extension version and language, panel visibility, and the availability of Electron's accessibility tree. An unavailable or incomplete scan is not treated as a completed response. The project menu shows scan status, and manual marking works independently. Terminal-based Claude Code is not a supported source for automatic state detection.

Whether the panel appears above full-screen apps and whether a window can be activated on another Space depend on macOS. The app checks the result and reports when focus cannot be confirmed.

## Storage and privacy

Settings are stored in `~/Library/Application Support/VSCodeSwitcher/settings.json` using atomic writes. A damaged settings file is preserved and reported instead of being overwritten. To recover, keep a copy and remove the original while the app is closed.

The app sends no data over the network, stores no chat or editor contents, and does not change VS Code settings. It uses Electron's documented `AXManualAccessibility` attribute. Temporary accessibility objects and window states stay in memory; manual marks apply to the current windows.

## Development

- `Sources/SwitcherCore`: title parsing, attention state, ordering, and settings, independent of AppKit.
- `Sources/SwitcherApp`: AppKit UI, Accessibility, shortcuts, and app lifecycle.
- `Tests/SwitcherCoreTests`: title parsing, state transitions, persistence, grouping, and geometry.
- [Validation](docs/VALIDATION.md): manual test matrix and completed checks.

For an isolated integration check, `bash Scripts/open-test-windows.sh` opens Alpha and Beta using a separate VS Code profile under `.build/live-fixtures` with extensions disabled. The main editor profile is not changed. Close those windows after checking.

## Distribution

Local builds receive an ad-hoc signature. For distribution, run `SIGNING_IDENTITY="Developer ID Application: …" make build`, then notarize and staple the app using your Apple credentials. Secrets and certificates are not included in the project. App Sandbox is disabled because the utility controls other applications' windows with Accessibility permission.

## Platform documentation

- [AXObserver and notifications](https://developer.apple.com/documentation/applicationservices/1462089-axobserveraddnotification)
- [Accessibility timeouts](https://developer.apple.com/documentation/applicationservices/1459345-axuielementsetmessagingtimeout)
- [Application activation](https://developer.apple.com/documentation/appkit/nsrunningapplication/activate(from:options:))
- [Accessibility in Electron](https://www.electronjs.org/docs/latest/tutorial/accessibility)
- [Launch at login with SMAppService](https://developer.apple.com/documentation/servicemanagement/smappservice)
