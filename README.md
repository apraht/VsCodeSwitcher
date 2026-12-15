# VS Code Window Switcher

Нативная утилита для переключения между окнами VS Code. Репозиторий содержит независимые реализации для macOS и Windows:

- [macOS](macos/README.md) — Swift 6 и AppKit, macOS 13 или новее.
- [Windows](windows/README.md) — C# и Windows Forms, .NET 8 Desktop Runtime.

## Сборка

На macOS с установленным Xcode:

```sh
cd macos
make test
make build
open "dist/VS Code Switcher.app"
```

На Windows с .NET 8 SDK:

```powershell
dotnet publish windows/VsCodeWindowSwitcher/VsCodeWindowSwitcher.csproj -c Release -r win-x64 --self-contained false -o windows/dist
.\windows\dist\VsCodeWindowSwitcher.exe
```

При публикации `--self-contained false` на компьютере пользователя потребуется .NET 8 Desktop Runtime. Сборки GitHub Actions доступны как артефакты. Локальные сборки macOS подписаны ad-hoc; для широкого распространения необходимы Developer ID и нотариализация. Сборка Windows не подписана.

Обе версии работают локально и не требуют интернет-соединения для обычного использования. Сборка может требовать загрузки инструментов или компонентов SDK.

## Локализация

Обе версии позволяют выбрать системный язык или один из 41 языка; каталог встроен в приложения. На Windows выбор применяется после перезапуска. Черновики и исключённые переводы хранятся локально и не входят в сборки. Остальные переводы не проходили независимую вычитку носителями.

## Публикация исходного кода

Перед открытой публикацией владельцу проекта нужно выбрать лицензию и проверить права на исходные материалы. Лицензия в этот репозиторий пока не добавлена. Файлы сборки, локальные архивы и исходные снимки экрана исключены через `.gitignore`.

Проверить покрытие каталога для обеих платформ можно командой `python3 scripts/audit-localization.py`.
