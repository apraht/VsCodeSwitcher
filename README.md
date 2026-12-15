# VS Code Window Switcher

A native window switcher for people who work with multiple VS Code projects. See your open projects and active tabs in one place, find the window you need, and switch to it with a click or a keyboard shortcut.

## Why use it?

- **Move between projects quickly.** Search by project, tab, or remote connection and switch with your keyboard or mouse.
- **Keep your workspace compact.** The vertical panel is the default; a full list, horizontal panel, and title-free strip are also available.
- **See what needs attention.** Colored indicators help surface Claude Code questions and responses, and you can mark windows manually. Automatic detection depends on the extension's interface.
- **Make it yours.** Reorder projects, choose icons, and keep the panel above other windows.
- **Work offline.** The app works without an internet connection, supports 41 languages, and uses your system language by default.
- **Use a native app on either platform.** [macOS](macos/README.md) uses Swift and AppKit and requires macOS 13 or later; [Windows](windows/README.md) uses C# and Windows Forms and requires .NET 8 Desktop Runtime.

## macOS screenshots

<table>
<tr><td align="center"><strong>Full list</strong></td><td align="center"><strong>Vertical panel</strong></td></tr>
<tr><td><img src="docs/screenshots/macos-full.png" alt="Full project list on macOS" width="520"></td><td><img src="docs/screenshots/macos-vertical.png" alt="Vertical project panel on macOS" width="250"></td></tr>
</table>

<details>
<summary>macOS settings</summary>
<br>
<img src="docs/screenshots/macos-settings.png" alt="Settings window on macOS" width="510">
</details>

## Build

On macOS, with Xcode installed:

```sh
cd macos
make test
make build
open "dist/VS Code Switcher.app"
```

On Windows, with the .NET 8 SDK:

```powershell
dotnet publish windows/VsCodeWindowSwitcher/VsCodeWindowSwitcher.csproj -c Release -r win-x64 --self-contained false -o windows/dist
.\windows\dist\VsCodeWindowSwitcher.exe
```

The Windows build above requires .NET 8 Desktop Runtime on the target computer. GitHub Actions builds are available as artifacts. Local macOS builds use an ad-hoc signature; distribution requires a Developer ID signature and notarization. The Windows build is unsigned.

Both versions work locally without an internet connection. Building may require downloading the SDK or its components.

## Languages

Both versions use the system language by default and let you choose from 41 languages. Translations are bundled with the app. On Windows, a language change takes effect after restarting the app.

## License

[MIT](LICENSE)
