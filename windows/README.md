# VS Code Window Switcher for Windows

A native Windows utility for finding and switching between open VS Code windows.

## Build and run

Build with the .NET 8 SDK:

```powershell
dotnet publish windows/VsCodeWindowSwitcher/VsCodeWindowSwitcher.csproj -c Release -r win-x64 --self-contained false -o windows/dist
.\windows\dist\VsCodeWindowSwitcher.exe
```

The published app requires .NET 8 Desktop Runtime on the target computer. The executable is unsigned.

Open the switcher with **Ctrl+Alt+W**, from the taskbar, or from its tray icon. Find a project with search, select a row with the arrow keys, and press **Enter**. Clicking a row also switches to its window.

Each row shows a project folder name and the active tab, followed by connection information when available. When no tab is open, the row says so beneath the project name.

## Panels and ordering

The vertical compact panel is the default for new installations. You can switch to a full list or a horizontal panel in the settings. In the horizontal panel, use the mouse wheel or scrollbar to browse projects and the arrow keys to select one. Enter switches to the selected window.

Drag project rows or badges to reorder them, or use **Ctrl+↑/↓** when search is empty. This order applies inside the switcher and does not change VS Code's taskbar buttons.

The horizontal panel can become a title-free strip. Drag the left handle to move it and either edge to resize it. Its context menu can lock its position, restore the header, open settings, or hide it. Position and width are saved per monitor and restored to an available screen if a monitor is disconnected. At the minimum width of 68 pixels, the strip shows one project icon at a time; the mouse wheel moves between projects.

## Project icons and attention

Projects use a folder icon by default. Use the pencil next to **Projects** and the row's **⋯** menu to choose one emoji, two letters, or restore the folder icon. The choice is saved for both full and compact views. Compact-view avatars can also be turned off in settings.

A blue dot marks an explicit Claude Code question or confirmation; a yellow dot marks a completed or unread response. Blue takes priority when both are present. You can add or remove a manual mark from the row's context menu. Automatic detection checks the accessible interface periodically and depends on the extension's UI and availability.

## Tray and settings

Left-click the tray icon to open the current project list. Click a project to switch to it; when several windows belong to the same project, their tab names help distinguish them. Double-click opens the main window, and right-click opens the settings and exit menu.

Escape and the close button hide the app in the tray. Choose **Exit** from the tray menu to quit. Settings include always-on-top, launch at sign-in, system/light/dark themes, compact-panel layout, avatar visibility, and a reset for project order.

## Language

Choose the Windows system language or one of 41 supported languages in Settings. The selection is saved and takes effect after restarting the app. Translations are bundled and work offline.
