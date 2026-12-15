# VS Code Switcher validation

## Automated checks

Run `make test`. The tests cover standard macOS and Windows window titles, remote connections, profiles, empty windows, question priority, suppression of repeated unread states after switching, partial Accessibility observations, closing dialogs, settings persistence, defaults for older settings, damaged files, multiple windows for one project, and display geometry.

## Manual test matrix

| Area | Checks |
| --- | --- |
| Permissions | Deny, grant, and revoke Accessibility without a crash; clear guidance while access is unavailable |
| Discovery | 0, 1, and 20 windows; open or close a window; restart VS Code; Insiders and VSCodium |
| Activation | Two windows from one process; a minimized window; a hidden app; another Space; full-screen mode; Stage Manager |
| Titles | Changing tabs preserves selection; SSH and containers; duplicate names; custom `window.title` |
| List | Search across three fields; Enter, Escape, and arrow keys; drag and drop; prevent reordering during search |
| Compact panels | Vertical and horizontal modes; saved selection; scrolling; reordering; return to the full window size |
| Strip | 68 pt width; tooltip; mouse wheel; left drag handle; right resize handle; lock; context menu |
| Displays | Retina and non-Retina; disconnect an external monitor; restore the panel without overlapping the Dock or menu bar |
| Attention states | Claude generating → finished; unread → viewed; question; disabled Submit answers; sheet; hidden panel; inaccessible tree |
| Settings | All themes; multi-scalar emoji; letter avatars; relaunch; conflicting shortcut |
| Launch at login | Enable and disable; check system status; verify after sign-in |
| Resources | No busy polling without editor processes; bounded Accessibility traversal; sleep and wake; an unresponsive editor |

## Checks completed on November 29, 2026

Environment: macOS 26.6, Apple Silicon, Xcode 27.2, VS Code 1.148.0. Inclusion in the matrix above does not mean a scenario was tested.

- All 20 unit tests passed with `make test`.
- A production `.app` was built with `make build`; `plutil -lint` and `codesign --verify --strict` passed. The local signature was ad hoc; Developer ID signing and notarization were not performed.
- Images of the full list, vertical and horizontal panels, normal and minimum-width strips, settings, and light and dark themes were checked. Horizontal badge clipping and insufficient dark-theme folder-icon contrast were corrected.
- The installed build in `/Applications` was checked without Accessibility permission, after granting permission through System Settings, and while discovering two windows named Alpha and Beta in an isolated profile.
- Verified Alpha → Beta → Alpha switching, search and Enter, the global ⌃⌥W shortcut, hiding after selection, restoring a minimized Beta window, and switching by clicking a badge in the strip.
- Verified manual attention marks and the attention filter, switching to the strip, persistence of mode and ordering after relaunch, and keyboard reordering.
- Verified badge reordering by dragging between real windows. Compact mode uses mouse events and an insertion indicator; the full list uses native `NSTableView` drag and drop.
- Checked minimum 68 pt width, scrolling to the next icon, locking, and preventing changes to a locked strip through the UI.
- Verified theme changes in the settings window and restored the system theme afterward.
- Closed both isolated VS Code windows after the checks. The switcher was returned to the full list, system theme, and an empty custom order. The final build was installed in `/Applications/VS Code Switcher.app` with Accessibility permission; the normal empty state was visible with no windows open.

During local rebuilds, macOS retained Accessibility permission for the previous code hash. After user confirmation, only the `app.vscodeswitcher.mac` entry was reset with `tccutil reset Accessibility app.vscodeswitcher.mac`, and the current installed build was added through System Settings. The TCC database was not edited. Stable distribution requires a consistent Developer ID signature.

## Configurations not verified

Claude Code generating, unread, and approval states; SSH and containers; Insiders and VSCodium; multiple physical displays; mixed display scales; full-screen Spaces and Stage Manager; an actual sign-in with launch at login; macOS 13–15; and Intel Macs. Claude state-classification and transition logic was tested, but not against the UI of a specific extension version. Automatic detection remains best effort.
