# Тестовые релизы Astral

Лаунчер устанавливает игру в `%LOCALAPPDATA%\AstralTest` без прав администратора. Он проверяет публичные релизы AstralTest при запуске, скачивает полный архив выбранной сборки и сверяет SHA-256 из GitHub перед установкой. До завершения установки запускается прежняя версия. Для игры с уже установленной версией подключение к GitHub не требуется.

## Подготовка следующего релиза

1. Собери Windows x64 в новую папку. В пакетном режиме используй `Astral.Editor.InventoryFlightReviewBuild.Build` и передай `-astralBuildPath` с путём к `Astral.exe`. Этот метод берёт текущую игровую сцену.
2. Упакуй содержимое папки игрока в `Astral-Windows-x64.zip`. `Astral.exe`, `UnityPlayer.dll`, `Astral_Data` и `MonoBleedingEdge` должны лежать в корне архива. Включи остальные файлы Unity, исключив папки с пометкой `DoNotShip`.
3. При изменениях лаунчера собери его через `pwsh -File Tools/AstralLauncher/Build-Launcher.ps1`. Для запуска нужен Windows x64 с .NET Framework 4.8. Лаунчер обновляет игру. Новую версию самого лаунчера можно скачать вручную из релиза.
4. Создай черновик релиза с новым тегом в [AstralTest](https://github.com/imkita339-afk/AstralTest/releases). Прикрепи `Astral-Windows-x64.zip` и `AstralLauncher.exe`, затем опубликуй как предварительный релиз. После публикации лаунчер увидит сборку при следующей проверке.

Обновление интерфейса можно выпустить отдельно с тегом `launcher-v<версия>`, приложив `AstralLauncher.exe`. Такие релизы лаунчер пропускает при проверке обновлений игры.

Иллюстрация `astral-launcher-cover.jpg` создана встроенным ImageGen по исходному концепту героя. Запрос для иллюстрации сохранён в [astral-launcher-cover.prompt.txt](astral-launcher-cover.prompt.txt). Контур окна использует нижнюю правую ячейку игрового атласа `nebula-atlas-v2.png`.
