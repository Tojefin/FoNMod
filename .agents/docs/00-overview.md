# Force of Nature — Mod Loader Project: Overview

Цель: модлоадер + моды (бег, миникарта) для игры **Force of Nature** (Steam AppID **568570**),
установленной в `<game dir>` (корень workspace = каталог игры).
Целевая сборка по выбору пользователя: **ForceOfNatureDX11.exe** (DX11). DX9 не поддерживается модами
(токены не сняты), но обе сборки пропатчены лоадером.

## Текущий статус (2026-11-30)

- ✅ Пайплайн полностью рабочий: IL-патч exe → лоадер стартует внутри игры → моды грузятся → Harmony-патчи ставятся на CLR2/net35 без ошибок.
- ✅ Игра через Steam запускается и рендерит нормально (проблема «белый экран/свёртывание» решена: оверлей больше не крадёт фокус).
- ✅ Строки игры расшифрованы (2084 для DX11, 2093 для DX9) → читаемое дерево декомпиляции.
- ✅ **Вариант C декомпиляции готов**: de4dot (обфускатор — Eazfuscator.NET 3.3–3.4) + якорные переименования
  → `Modding\decompiled\DX11_named\` (GameProcess, Hero, Body, Engine, GetMoveSpeed и т.д., 171/172 якорей).
  DX9 также очищен de4dot → `Modding\decompiled\DX9_clean\`. Пайплайн: `Modding\make_named.ps1`.
- ✅ RE выполнен: найдены все точки хуков для бега и миникарты (см. `20-hookmap-dx11.md`).
- 🔧 Исправлено, **требует ретеста пользователем**: `GameAccess.IsInGame` (флаг игры 0x06001EB2 оказался
  всегда false в сингле → заменён на `GetHero() != null`); баг скрытого оверлея (`Visible2` рассинхрон).
- ⏳ Не проверено вживую: факт ускорения бега и гейтинг `isHeroAggregator`, отрисовка оверлея миникарты.

## Раскладка файлов

```
Force of Nature/                     # корень игры (= workspace root)
├── ForceOfNatureDX11.exe            # ПРОПАТЧЕН (инжект FoNModBootstrapProxy.Run в Main)
├── ForceOfNatureDX11.exe.bak        # оригинал DX11
├── ForceOfNature.exe                # ПРОПАТЧЕН (лоадер есть, но моды отключаются: build unsupported)
├── ForceOfNature.exe.bak            # оригинал DX9
├── FoNModLoader.dll                 # ядро (net35): Bootstrapper, Logger, StringDump, GameAccess, ModApi
├── FoNPatcher.exe                   # утилита patch/restore (Mono.Cecil, net4x)
├── Mono.Cecil.dll, 0Harmony.dll     # рантайм-зависимости (лежат рядом с exe для probing)
├── SlimDX.dll                       # зависимость игры (и наших сборок)
├── Mods/
│   ├── SprintMod.dll                # мод бега
│   ├── MinimapMod.dll               # мод миникарты (оверлей)
│   ├── loader.log                   # лог лоадера/модов (append)
│   ├── strings_ForceOfNatureDX11.json   # дамп расшифрованных строк DX11 (key→string)
│   ├── strings_ForceOfNature.json       # то же для DX9
│   └── config/*.ini                 # конфиги модов (создаются сами при первом Load)
└── Modding/                         # вся разработка
    ├── build.ps1                    # src -> dist\ (устанавливаемый пакет); в каталог игры не пишет
    ├── README.md                    # инструкция: установка на чистую игру, конфиги, сборка, свои моды
    ├── install.ps1 / uninstall.ps1  # dist -> каталог игры + патч exe / откат из .bak (-KeepModData)
    ├── make_readable.ps1            # дешифр строк → читаемое дерево декомпиляции (legacy, до de4dot)
    ├── make_named.ps1               # ВАРИАНТ C: de4dot → карты токенов → якоря → именованное дерево
    ├── diag_screen.ps1              # скриншот + список окон (диагностика UI)
    ├── tools/dnSpy/                 # dnSpyEx 6.6.0 (dnSpy.Console.exe — декомпиляция)
    ├── tools/de4dot/                # de4dot-cex v4.0 (Eazfuscator-чистка + дешифр строк)
    ├── tools/nuget/                 # распакованные nupkg: cecil (net40), harmony (net35)
    ├── build/FoNNamer.exe           # typemap/anchor-renamer (Cecil, исходник src/Namer)
    ├── dist/                        # устанавливаемый пакет: FoNModLoader, 0Harmony, Mono.Cecil, FoNPatcher, Mods\*
    ├── clean/                       # cleaned/named сборки (ТОЛЬКО ДЛЯ ЧТЕНИЯ, токены другие!),
    │                                # typemap_dx11.tsv, membermap_dx11.tsv, naming_log.tsv
    ├── decompiled/DX11/             # сырая декомпиляция DX11 (имена обфусцированы)
    ├── decompiled/DX11_readable/    # строки заменены литералами (исходник для typemap)
    ├── decompiled/DX11_clean/       # de4dot: Class968/method_5, строки расшифрованы
    ├── decompiled/DX11_named/       # ← ОСНОВНОЕ ДЕРЕВО: GameProcess/Hero/GetMoveSpeed...
    ├── decompiled/DX9_clean/        # de4dot-очистка DX9 (без якорей)
    └── src/
        ├── Loader/  (Loader.cs, GameAccess.cs, GameTokens.cs, ModApi.cs, StringDump.cs, CorePatches.cs)
        ├── Patcher/ (Patcher.cs)
        ├── Namer/   (Namer.cs, anchors_dx11.tsv)
        └── Mods/    (SprintMod.cs, MinimapMod.cs)
```

## Быстрые команды

```powershell
# сборка всех артефактов (лоадер + моды в Mods/ + патчер)
powershell -NoProfile -ExecutionPolicy Bypass -File Modding\build.ps1

# патч / откат exe (из корня игры)
.\FoNPatcher.exe                                  # patch ForceOfNatureDX11.exe
.\FoNPatcher.exe --target ForceOfNature.exe       # patch DX9
.\FoNPatcher.exe --restore [--target X.exe]       # откат из .bak

# запуск игры через Steam (DX9 по умолчанию; в диалоге Steam выбрать DirectX 11)
Start-Process 'steam://rungameid/568570'

# декомпиляция типа/метода по токену (из корня)
& Modding\tools\dnSpy\dnSpy.Console.exe --md 0x06002C8D --no-color ForceOfNatureDX11.exe
& Modding\tools\dnSpy\dnSpy.Console.exe -t '<TypeName>' --no-color ForceOfNatureDX11.exe

# регенерация читаемого дерева после нового дампа строк (legacy)
powershell -NoProfile -ExecutionPolicy Bypass -File Modding\make_readable.ps1

# ВАРИАНТ C: de4dot + именованное дерево (DX11_named + DX9_clean); -SkipDe4dot / -SkipDx9
powershell -NoProfile -ExecutionPolicy Bypass -File Modding\make_named.ps1

# скриншот + окна (когда игра запущена и надо увидеть UI)
powershell -NoProfile -ExecutionPolicy Bypass -File Modding\diag_screen.ps1
```

## Ключевые решения и почему

1. **Инжект через Cecil-прокси в Main**, а не статическая ссылка: прокси
   `FoNModBootstrapProxy.Run()` делает `try { Assembly.Load("FoNModLoader")...Init() } catch {}` —
   игра стартует даже без лоадера/при битом лоадере.
2. **Harmony 2.2.2 (lib/net35)** — единственная standalone-сборка без зависимостей, работает на CLR2.
3. **Токены, а не имена**: обфусцированные имена стабильны в рамках сборки, но токены компактнее;
   карта привязана к sha256 exe (логируется при старте). DX11 sha256 = `5e413bd1...9cb4`.
4. **Оверлей миникарты v1** (отдельное click-through окно) вместо in-game HUD: быстрее; v2 (HUD) — позже.
5. **Снапшот данных миникарты на игровом потоке** (Harmony-postfix кадрового метода), оверлей только читает —
   никаких гонок с коллекциями игры.
6. Запуск только через Steam: игра проверяет Encrypted App Ticket (см. `10-game-internals.md` §Steam).

## Как читать остальное

- `10-game-internals.md` — стек игры, обфускация (Eazfuscator)/дешифр строк, boot/loop, сборки DX9/DX11, Steam DRM,
  пайплайн именованного дерева (вариант C).
- `20-hookmap-dx11.md` — ВСЕ токены и обфусцированные имена точек хуков + сниппеты логики.
- `30-modloader-architecture.md` — как устроены патчер/лоадер/моды/сборка, подводные камни.
- `40-status-next-steps.md` — что проверено, что чинится сейчас, план тестов и бэклог.
