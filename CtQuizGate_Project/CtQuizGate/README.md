# CtQuizGate (CounterStrikeSharp)

Плагин: вход всегда за T, за CT можно попасть только пройдя тест (/ct).
Если CT заняты по балансу 1:X (X = TPerCt), игрок встаёт в очередь.
При ошибке в тесте выдаётся кулдаун (запрет на повтор /ct), который хранится в SQLite (не сбрасывается при перезаходе).

## Требования
- .NET SDK 8.0
- CounterStrikeSharp установлен на сервере
- DLL CounterStrikeSharp API для компиляции (см. ниже)

## Сборка
1) Скопируй DLL CounterStrikeSharp API в папку `lib/` рядом с `.csproj`:
   - `CounterStrikeSharp.API.dll`
   - `CounterStrikeSharp.API.Core.dll`
   (их можно взять с сервера из `addons/counterstrikesharp/` или из релиза CounterStrikeSharp)

2) Собери:
   ```bash
   dotnet restore
   dotnet build -c Release
   ```

3) Установи на сервер:
   - Скопируй `bin/Release/net8.0/CtQuizGate.dll` в:
     `addons/counterstrikesharp/plugins/CtQuizGate/`
   - Рядом положи зависимости, если они не подтянулись автоматически:
     `Microsoft.Data.Sqlite.dll` и `SQLitePCLRaw.*` (обычно копируются при сборке из-за CopyLocalLockFileAssemblies)

4) Конфиг:
   - Создай файл:
     `addons/counterstrikesharp/configs/plugins/CtQuizGate/CtQuizGate.json`
   - Пример: `configs/CtQuizGate.json` в этом репозитории.

## Команды
Игроки:
- `/ct` (или `!ct`) — пройти тест и попытаться попасть в CT
- `/ctstatus` — показать статус баланса и очереди

Админы (или консоль сервера):
- `css_change <userid>` — форс-перевод за CT на текущую карту (без записи в БД)
- `css_ctunban <userid>` — снять кулдаун на /ct
- `css_ctban <userid> <minutes>` — выдать кулдаун на /ct (0 = снять)

## Поведение
- Тест нужно проходить каждый раз: при перезаходе и при смене карты.
- Если игрок был в CT и перешёл в T — допуск сбрасывается, нужен новый тест.
- Очередь продвигается только когда CT освобождается (CT->T или CT disconnect).
