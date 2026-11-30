# Тестовые релизы Astral

Путь по умолчанию — `%LOCALAPPDATA%\AstralTest`. Перед установкой нажмите **Выбрать папку**. Если выбрать `D:\Games`, лаунчер разместит игру в `D:\Games\Astral`. Путь виден в окне и сохраняется для последующих обновлений. Кнопка **Открыть папку** покажет в Проводнике каталог с `Astral.exe`, а **Перенести игру** переместит уже установленную копию после её закрытия.

Лаунчер проверяет публичные релизы AstralTest при запуске, скачивает полный архив выбранной сборки и сверяет SHA-256 из GitHub перед установкой. До завершения установки запускается прежняя версия. Для игры с уже установленной версией подключение к GitHub не требуется.

Начиная с 1.4.0, при открытии проверяется и версия самого лаунчера. Кнопка **Обновить лаунчер** скачивает проверенный EXE, заменяет текущий файл и заново открывает окно. Для перехода со старой версии достаточно один раз заменить `AstralLauncher.exe` файлом по [постоянной ссылке](https://github.com/imkita339-afk/AstralTest/releases/latest/download/AstralLauncher.exe).

## Подготовка следующего релиза

1. Собери релизную Windows x64 в новую папку: `Unity.exe -batchmode -quit -projectPath <проект> -executeMethod Astral.Editor.PrototypeSetup.BuildWindows -astralBuildPath <папка>\Astral.exe`. Этот метод проверяет каталог, применяет настройки производительности и собирает без `Development`.
2. При изменениях лаунчера подними `AssemblyVersion` в `Launcher.cs` и собери его: `powershell -File Tools/AstralLauncher/Build-Launcher.ps1 -OutputDirectory Builds/AstralLauncher-v<версия>`. Скрипт работает в Windows PowerShell 5.1 и PowerShell 7, для запуска лаунчера нужен .NET Framework 4.8.
3. Опубликуй игру: `powershell -File Tools/AstralLauncher/Publish-Release.ps1 -Tag v<версия> -NotesFile notes.md -GameBuild <папка сборки> -Launcher <AstralLauncher.exe> -Publish`. Скрипт сам упакует `Astral-Windows-x64.zip` без папок `DoNotShip`, загрузит файлы, сверит SHA-256 и опубликует предварительный релиз. Без `-Publish` остаётся черновик.
4. Новый лаунчер публикуется тем же скриптом с тегом `launcher-v<версия>` и только `-Launcher`: такой релиз становится **Latest**.

Первый абзац описания релиза лаунчер показывает под строкой статуса как «что нового», поэтому начинай описание с короткой сводки изменений.

Выпускайте обновления лаунчера с тегом `launcher-v<версия>` и файлом `AstralLauncher.exe`. Опубликуйте такой релиз как обычный и отметьте как **Latest**, чтобы постоянная ссылка вела на новый EXE. Игровые сборки публикуются как предварительные релизы с архивом `Astral-Windows-x64.zip`.

Иллюстрация `astral-launcher-cover.jpg` создана встроенным ImageGen по исходному концепту героя. Запрос для иллюстрации сохранён в [astral-launcher-cover.prompt.txt](astral-launcher-cover.prompt.txt). Контур окна использует нижнюю правую ячейку игрового атласа `nebula-atlas-v2.png`.
