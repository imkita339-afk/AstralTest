# Astral — тестовые сборки

Сборки Astral для Windows x64 доступны в разделе [Releases](https://github.com/imkita339-afk/AstralTest/releases).

1. Скачайте и запустите [AstralLauncher.exe 1.3.0](https://github.com/imkita339-afk/AstralTest/releases/download/launcher-v1.3.0/AstralLauncher.exe).
2. Проверьте путь в строке **Папка установки**. Чтобы указать другой диск или каталог, нажмите **Выбрать папку**. Затем нажмите **Установить**, дождитесь загрузки и нажмите **Играть**.
3. Через **Открыть папку** можно найти `Astral.exe` в Проводнике. Через **Перенести игру** можно сменить место уже установленной копии.
4. При следующем открытии лаунчер проверит обновления. Если доступна свежая сборка, нажмите **Обновить**.

Для ручной установки скачайте `Astral-Windows-x64.zip`, распакуйте его целиком и запустите `Astral.exe`.

## Исходники

Игра открывается в Unity **6000.3.29f1**. Основная сцена находится в `Assets/Astral/Scenes/Expedition.unity`. Команда **Astral → Build Windows prototype** создаёт сборку в `Builds/Windows`.

Лаунчер для Windows x64 собирается командой `pwsh -File Tools/AstralLauncher/Build-Launcher.ps1`. Инструкция по публикации находится в [Tools/AstralLauncher](Tools/AstralLauncher).
