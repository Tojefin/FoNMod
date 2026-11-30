*Основная версия документа — на английском: [README.md](README.md).*

# FoNMod — модлоадер и моды для Force of Nature (Steam AppID 568570)

Проект содержит: модлоадер для .NET-игры (C#/.NET 3.5, обфускация .NET Reactor), патчер exe,
два готовых мода (**Sprint**, **Minimap**) и встроенные QoL-фиксы окна/курсора.
Целевая сборка игры: **ForceOfNatureDX11.exe** (DX11). DX9 запускается с лоадером, но моды на нём
неактивны (карта токенов снята только для DX11).

Возможности из коробки:
- **Sprint**: Shift — бег ×2.2 (настраивается), опциональный расход стамины с гистерезисом;
  FOV-буст при беге (`fovHook`, включён по умолчанию).
- **Minimap**: круглая миникарта в правом верхнем углу — **родная карта игры** (цвета ландшафта +
  туман войны), без фона, click-through, поворот по взгляду героя, F7 — вкл/выкл.
- **QoL-фиксы ядра** (CorePatches, применяются всегда): окно не сворачивается при потере фокуса;
  рендер идёт, когда окно в foreground (лечит «пустое/прозрачное окно» после фонового старта через Steam);
  курсор корректно скрыт в мире и виден в меню/инвентаре.

---

## 0. Быстрая установка (игрокам — без компиляции)

1. Скачайте свежий релиз-архив (`FoNMod-vX.Y.Z.zip`) со страницы Releases репозитория.
2. Распакуйте его В каталог игры (`...\steamapps\common\Force of Nature`), чтобы `Install.bat`
   лежал рядом с `ForceOfNatureDX11.exe`.
3. Дважды кликните **Install.bat** (патчит exe; оригинал сохраняется как `.bak`).
4. Запустите игру через **Steam** и выберите **Force of Nature (DirectX 11)**.

Добавить моды: положите `.dll` в `Mods\` — подхватятся автоматически.
Писать моды: см. `ModSDK\` внутри релиз-архива.

## 1. Установка из исходников (разработчикам)

Требования: Windows 10/11, Steam с установленной игрой, включённый компонент .NET Framework 3.5
(игра на нём и работает), PowerShell.

```powershell
# из корня игры (или откуда угодно — путь передаётся ключом):
powershell -NoProfile -ExecutionPolicy Bypass -File "<путь к игре>\Modding\install.ps1"
# опционально: -GameDir "D:\Games\Force of Nature" -AlsoDX9
```

Что делает `install.ps1`:
1. Копирует в каталог игры: `FoNModLoader.dll`, `0Harmony.dll`, `Mono.Cecil.dll`, `FoNPatcher.exe`,
   `Mods\SprintMod.dll`, `Mods\MinimapMod.dll`.
2. Запускает `FoNPatcher.exe`: создаёт резервную копию `ForceOfNatureDX11.exe.bak` (оригинал) и
   внедряет в начало `Main` вызов-прокси `FoNModBootstrapProxy.Run()` =
   `try { Assembly.Load("FoNModLoader")…Init() } catch {}` — игра стартует даже без лоадера.
   Патч идемпотентен (всегда пересобирается из `.bak`).

Запуск игры: **только через Steam** (кнопка «Играть» → в диалоге выбора версии —
**Force of Nature (DirectX 11)**). Прямой запуск exe не работает: штатная DRM-проверка
Steam Encrypted App Ticket («Unable to verify Steam user ID») — это свойство игры, не модов.

После первого входа в игру появятся `Mods\config\Sprint.ini` и `Mods\config\Minimap.ini`.

### Откат
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File "<путь к игре>\Modding\uninstall.ps1"   # -KeepModData сохранит конфиги/логи
```
Либо Steam «Проверить целостность файлов» вернёт оригинальный exe (после этого снова `install.ps1`).

### Диагностика
- `Mods\loader.log` — лог лоадера/модов/DIAG.
- `Mods\config\diag.txt` — создайте файл, чтобы включить посекундный DIAG-лог (окно/курсор/рендер).
- `Mods\strings_ForceOfNatureDX11.json` — дамп расшифрованных строк игры (создаётся сам).
- `Mods\map_debug.png` — дамп композита карты (для проверки ориентации).
- `Modding\diag_screen.ps1` — скриншот + список окон (когда игра запущена).

---

## 2. Конфигурация

`Mods\config\Sprint.ini`
| ключ | дефолт | смысл |
|---|---|---|
| key | LeftShift | клавиша бега (имя из SlimDX.DirectInput.Key) |
| factor | 2.2 | множитель скорости |
| drainStamina | true | тратить стамину |
| drainPerSecond | 5* | расход в секунду (*в твоём ini стоит 0.3) |
| minStamina | 3 | порог включения бега |
| fovBoostDeg | 5 | добавка FOV при беге (градусы) |
| fovHook | true | включить транспайлер проекции (0x06002498) |

`Mods\config\Minimap.ini`
| ключ | дефолт | смысл |
|---|---|---|
| size | 220 | размер оверлея, px |
| viewMapPx | 28 | полуокно источника в пикселях карты (зум: меньше = крупнее) |
| toggleKey | F7 | показать/скрыть |
| rotateWithPlayer | true | вращать карту по взгляду героя |
| showNorth | true | буква N (только при rotateWithPlayer=false) |
| ring | false | непрозраное кольцо-граница |
| margin | 16 | отступ от края окна игры |
| refreshHz / mapRefreshHz | 20 / 2 | частота снапшота героя / пересборки карты |
| mapOrient | rot180 | ориентация исходных массивов: rot180 / none / flipX / flipY |
| debugDumpMap | true | писать Mods\map_debug.png при первой сборке карты |

---

## 3. Сборка из исходников

Ничего ставить не нужно: используется `csc.exe` из .NET Framework 4.x (есть в системе) и
runtime-сборки v2.0.50727/GAC как reference-ассамблеи net35. Внешние зависимости лежат в `tools\`.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Modding\build.ps1     # -> Modding\dist\
powershell -NoProfile -ExecutionPolicy Bypass -File Modding\install.ps1   # dist -> игра + патч
```

Структура проекта:
```
Modding/
├── README.md            # этот файл
├── build.ps1            # src -> dist (лоадер, моды, патчер)
├── install.ps1          # dist -> каталог игры + FoNPatcher
├── uninstall.ps1        # откат
├── make_readable.ps1    # дешифр строк -> decompiled\DX11_readable
├── make_named.ps1       # de4dot-clean + именованная декомпиляция -> clean\, decompiled\DX11_named
├── diag_screen.ps1      # скриншот + окна (диагностика UI)
├── src\
│   ├── Loader\          # FoNModLoader: Bootstrapper, Logger, StringDump, GameAccess, GameTokens, ModApi, CorePatches
│   ├── Patcher\         # FoNPatcher (Mono.Cecil)
│   └── Mods\            # SprintMod.cs, MinimapMod.cs
├── tools\               # dnSpyEx, de4dot, nupkg (Cecil/Harmony), ref\SlimDX.dll
├── decompiled\          # DX11 (сырая), DX11_readable (строки расшифрованы), DX11_named, DX9_clean
├── clean\               # de4dot-cleaned/named exe + typemap/membermap TSV
└── dist\                # собранный устанавливаемый пакет
```

Глубокая внутренняя документация (для агентов и разработчиков): `../.agents/docs/`
(`00-overview`, `10-game-internals`, `20-hookmap-dx11` — **карта токенов**, `30-modloader-architecture`,
`40-status-next-steps`).

---

## 4. Как модифицировать чистую игру (полный пайплайн)

Если начинаешь с нуля (чистая установка игры, ничего не снято):

1. **Патч точки входа.** `src\Patcher\Patcher.cs` (Mono.Cecil): добавляет тип
   `FoNModBootstrapProxy` со статическим `Run()` (try/catch вокруг
   `Assembly.Load("FoNModLoader").GetType("FoNModLoader.Bootstrapper").GetMethod("Init").Invoke(null,null)`)
   и вставляет `call Run` первой инструкцией `Main`. Бэкап `.bak`, идемпотентность, `--restore`.
2. **Лоадер.** `Bootstrapper.Init()` (вызывается из прокси в начале Main): логи в `Mods\loader.log`,
   `AssemblyResolve`-унификация (моды из `Mods\` грузятся LoadFrom и должны видеть ТОТ ЖЕ FoNModLoader/0Harmony),
   `GameAccess` (reflection по токенам), `CorePatches` (QoL-транспайлеры кадрового метода),
   фоновый `StringDump`, затем загрузка `Mods\*.dll` (типы с `IMod`, ctor без параметров, `Load(ModApi)`).
3. **Дешифр строк.** Строки игры зашифрованы .NET Reactor (декриптор чувствителен к стеку вызова).
   `StringDump` работает ИЗНУТРИ процесса: ждёт 3 с (игра сама инициализирует декриптор в Main),
   сканирует IL всех методов на `ldc.i4 <key>; call <декриптор>` и вызывает декриптор для каждого ключа →
   `Mods\strings_<сборка>.json`. Далее `make_readable.ps1` подставляет литералы в декомпиляцию →
   `decompiled\DX11_readable` — по нему ведётся весь реверс (grep по словам «Stamina», «MoveSpeed»…).
4. **Поиск точек хука.** Готовая карта токенов DX11: `.agents/docs/20-hookmap-dx11.md`
   (герой/стамина/скорость/ввод/мир/карта/камера/HUD/окно). Методы резолвятся в рантайме:
   `assembly.ManifestModule.ResolveMethod(token)` — имена обфусцированы, токены стабильны для сборки
   (пиннинг по sha256 exe в логе). Для нового кода: grep readable-дерева → `// Token: 0x06xxxxxx`.
5. **Патчи.** Harmony 2.2.2 (lib/net35, standalone): prefix/postfix/transpiler на методы игры.
   Особенности: имена параметров обфусцированы → в патч-методах использовать `__result`, `__instance`,
   `object[] __args`; конструктор `HarmonyMethod(Type,string,BindingFlags)` не существует —
   `new HarmonyMethod(AccessTools.Method(typeof(X), "Name"))`; абстрактные методы патчить нельзя
   (только конкретные override'ы); `SlimDX.DirectInput.KeyboardState` — класс, не struct.
6. **Свой мод.** Класс с `IMod` (см. `src\Mods\SprintMod.cs` как образец): в `Load(ModApi api)` читаешь
   конфиг (`api.Config`), резолвишь методы (`api.Game.GetMethod(token)`), ставишь Harmony-патчи;
   доступ к игре через `api.Game` (Hero/позиция/стамина/ввод/карта/окно). Компиляция: net35, x86-процесс,
   C# 5 (csc 4.0: без async/await и string interpolation), ссылки: mscorlib/System/System.Core/
   WinForms/Drawing v2 + SlimDX + FoNModLoader + 0Harmony. dll кладётся в `Mods\` — подхватится сам.
7. **Рендер своего UI.** Два пути: (а) оверлей-окно (как MinimapMod: color-key TransparencyKey,
   WS_EX_TOPMOST|TRANSPARENT|TOOLWINDOW|NOACTIVATE, ShowWithoutActivation, только непрозрачные цвета,
   показ лишь когда игра in-game и foreground); (б) in-game через HUD-pass 0x060017CA + Forms.fx-квады
   0x06001E3D/0x06001E3E (работает и в exclusive fullscreen; шаблон — map-виджет 0x02000744/0x06003490).
8. **Установка/тест.** `build.ps1` → `install.ps1` → запуск через Steam (DX11) → `Mods\loader.log`.

### Грабли (проверены на себе)
- Прямой запуск exe = DRM-ошибка; только Steam. `steam://rungameid/568570` стартует DX9; DX11 — выбор в диалоге.
- Игра сама сворачивала окно при потере фокуса и гейтила рендер по `form.Focused` — оба обходятся CorePatches
  (транспайлер кадрового метода 0x06002708); килл-свич: файл `Mods\config\no_corepatch.txt`.
- GDI+ Bitmap не потокобезопасен: никаких Save()/Draw с одного Bitmap с двух потоков; дамп PNG — до публикации.
- Win32-счётчик видимости курсора агрегируется по процессу: лишние Cursor.Show() с потоков оверлея «засвечивают»
  курсор; лечится нормализацией счётчика потока + подменой дескриптора курсора на невидимый (CorePatches).
- Пока игра запущена, её процесс держит dll → пересборка невозможна (CS2012): сначала закрыть игру.
- cleaned/named-сборки из `clean\` — ТОЛЬКО для чтения кода: их токены не совпадают с боевыми.

---

## 5. Что НЕ распространяется и почему

- **Декомпилированный код игры / расшифрованные строки** (`decompiled/`, `Mods\strings_*.json`):
  охраняемый контент игры. Воспроизводится локально из своей копии: лоадер сам дампит строки при первом
  запуске, затем `make_readable.ps1` / `make_named.ps1` пересобирают деревья.
- **Cleaned/renamed-бинарники игры** (`clean\`): модифицированные охраняемые exe — не публикуются.
- **Бинарники сторонних инструментов** (`tools/`: dnSpyEx, de4dot) и **SlimDX**: скачиваются
  `fetch-tools.ps1` или копируются из установленной игры; см. `THIRD-PARTY.md`.

Лицензии, атрибуция и заявление об отсутствии обхода DRM: `THIRD-PARTY.md`.
