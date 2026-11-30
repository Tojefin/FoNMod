# Game Internals (Force of Nature)

## Стек

- **C# / .NET Framework 3.5** (CLR2, mscorwks), **x86**. References: mscorlib 2.0, System 2.0,
  System.Core 3.5, System.Windows.Forms 2.0, System.Drawing 2.0, System.Data 2.0, **SlimDX 2.0.13.43**.
- Рендер: SlimDX **Direct3D11** (DX11-сборка) / D3D9 (DX9-сборка); ввод **DirectInput**; звук XAudio2;
  UI: WinForms-окно (`SlimDX.Windows.RenderForm`) + собственный 2D-рендер на Forms.fx-шейдерах.
- Обфускация: **Eazfuscator.NET 3.3.149–3.4** (точно определён de4dot; ранее ошибочно принимался за
  .NET Reactor из-за имён `#=q<base64ish>=`) — переименование + **шифрование строк**.
  Некробита/виртуализация/анти-тампер/пакер ОТСУТСТВУЮТ → IL полностью читается dnSpy.
- Пространства имён у классов стёрты (global namespace), но у ~30 enum/settings сохранены
  (`ForceOfNature.Main.Settings.*`, `ForceOfNature.Main.Processes.GameProcess.*.Descriptions` и т.д.) — якоря.
- Встроенные ресурсы с ЧИТАЕМЫМИ именами раскрывают исходную архитектуру:
  `ForceOfNature.Descriptions.Characters.Hero.txt`, `...Items.Weapons.txt`, `...Actions.Attacks.txt`,
  `MapGeneration.GenerationData.WorldDataTable.*.txt`, `ForceOfNature.Main.Processes.GameProcess.Renderer.Shaders.*.fx`,
  `ForceOfNature.Main.Processes.UI.Renderer.Shaders.Forms.fx`.

## Шифрование строк (Eazfuscator.NET) и как мы его сняли

- **Сейчас основной способ — de4dot** (см. «Именованное дерево» ниже): дешифрует ВСЕ строки статически,
  0 остаточных вызовов декриптора. Runtime-дамп (StringDump) больше не нужен, но остаётся как контрольный.

- Декриптор DX11: static-класс `#=qKXjJehHtIxkzaHwbdi$HA9Tsmq8meuKHCBAOV7eRNyI=`, метод
  `#=qDz2H7zS3DeTse80Jxxugwg==(int key) -> string`. DX9: тип `#=q$df1PAhCAGSIVN9bfIrvPw7QvciCOgIqHpDDxO7nT9g=`,
  метод `#=qVw8gsXBctx$gjK01y0M80g==`. Ключи у сборок РАЗНЫЕ.
- Данные: embedded-ресурс с именем из 10 unicode-space символов (U+2000,U+2001,U+2009,...), ~47 КБ;
  схема: XOR-ключ из cctor + LZ-подобное распаковка (`#=qpitTu4ph...=`).
- **cctor декриптора чувствителен к стеку вызова** (StackTrace-проверки, флаги «кто первый позвал»):
  внешний вызов (PowerShell/reflection из чужой сборки) до инициализации игрой → NRE/мусор.
- **Рабочий метод**: дамп ИЗНУТРИ игрового процесса. Наш `StringDump` (фоновый поток лоадера) ждёт 3 с
  (игра сама успевает позвать декриптор в Main при построении пути лога → сид корректный), затем
  сканирует IL всех методов на паттерн `ldc.i4 <key>; call <decryptorToken>` и вызывает декриптор для каждого
  ключа. Результат: `Mods/strings_<AssemblyName>.json` (`{exe, exe_sha256, strings:{key:str}}`).
  Повторный запуск пропускается, если sha256 совпал.
- Читаемое дерево: `Modding/make_readable.ps1` заменяет в декомпиляции
  `#=qKXj...=#.#=qDz2...(KEY)` на C#-литералы → `Modding/decompiled/DX11_readable/` (1476 файлов).
  **Весь дальнейший RE вести по readable-дереву** (grep по словам "Stamina", "MoveSpeed", "Camera"...).

## Boot-флоу (Main, DX11 token 0x060010CF; DX9 0x06002AFF)

1. (наш инжект) `FoNModBootstrapProxy.Run()` → `FoNModLoader.Bootstrapper.Init()`.
2. UnhandledException-хендлер; InvariantCulture; single-instance check (убивает дубли процесса).
3. **Steam-обёртка** (`#=qBDjmvPdQs9x8Njg$...=`): если `SteamAPI-инициализация` не прошла ИЛИ
   **Encrypted App Ticket** колбэк не пришёл за 3 с (`#=qhZjSvUtVu...=` ждёт) → флаг false →
   `MessageBox("Unable to verify Steam user ID")` (ключ DX11 1439569129) → return.
   ⇒ **Прямой запуск exe всегда падает**; запуск только через Steam. `steam_appid.txt` НЕ помогает.
4. Лог в `%ProgramData%\<...>`; настройки (`#=qs2HnijGDrmxM48qoGbp0h0xPMCpaooGzkPUjrkRmxHXZfqpl82xvSafPmAG9_htn`);
   если WindowMode.Windowed → модалка настроек разрешения.
5. Form `#=qbwUeTlaxwy6OczJpmNLpGCX55D3YTOfx1iY64_CGZxw=` (RenderForm; Windowed→Fixed3D+Normal,
   иначе **None+Maximized = borderless-fullscreen**); MessagePump.Run(form, mainLoop).
6. mainLoop (0x060010D3) → engine.`#=qnc3wIxZnhMwCrM0Mm8VXzQ==()` (**0x06002708**) — кадр: dt, фокус,
   диспетчеризация на активный «процесс» (`#=qOZUQ19TG3q5F12APIwE96Kel4a9WYJxfLLacCMtKtXI=`, база 0x020006BC,
   метод-dispatch `#=qjUaagQkJy5643fLz64LyrA==(bool)` 0x060030CD): MenuProcess (0x0200054C) / GameProcess (0x0200042F).

## GameProcess-кадр (0x06001EFA) — порядок

script-update → sync/time → input poll (0x060020CC) → world/level update → UI hover (0x060017D5) →
render (0x06002486): 3D-пассы → **HUD-draw `#=qGf5oT5SDk0HHdPZGw$jScw==(float)` 0x060017CA** → messages → Present (0x06001808).

## Время/dt

Глобального поля dt НЕТ. Таймер 0x02000489: static-инстанс GameProcess.`#=qhsOayli2qoHAHE8NZTwdyg==` (0x04000F0F),
геттер секунд 0x0600215E, static-аксессор `#=qih84$krwdLDXb4roeQU_EA==()` **0x06001EF2** (pausable in-game clock);
wall-clock engine static `#=qK25ulhIIJEulQyljtFTIgkmKZ$7R63PWpd5ejPBW3vE=()` 0x060026FE. Моды считают dt сами (TickCount/Stopwatch).

## Координаты

Мир: **X/Y — земля, Z — вверх** (camera LookAtLH up=(0,0,1)). Game-Vector3 struct 0x02000592
(X 0x040014C2, Y 0x040014C3, Z 0x040014C4), конвертер в SlimDX.Vector3 `ToVector3()` **0x0600286C**;
game-Vector2 0x02000400 (X 0x0400187A-подобные, см. hookmap). Север = **+Y**. Facing героя в радианах:
forward = (sin f, cos f), right = (−cos f, sin f) (см. сниппет движения в hookmap).

## Сборки DX9 vs DX11

Одна кодовая база (1941 типов, те же namespaces/ресурсы), разные metadata-токены и имена обфускатора,
разные ключи строк. Entry: DX9 0x06002AFF, DX11 0x060010CF. Steam-запуск: appinfo.vdf содержит два launch-entry:
`ForceOfNature.exe` «DirectX 9» type=default и `ForceOfNatureDX11.exe` «(DirectX 11)»; `steam://rungameid/568570`
стартует DX9 без диалога; диалог выбора появляется при клике «Играть» в клиенте (пользователь выбирает руками).
Поддержка DX9 = повторный проход RE (токены) — в бэклоге.

## Данные мира

- `.pck`-контейнеры в `Data/`: формат `[u32 count]{ name\0, u64 offset, u64 size }` (без сжатия). Тексты/таблицы —
  также во встроенных `.txt`/`.sdb`-ресурсах.
- Объекты мира лежат в пространственном хеше чанков (нет плоского списка!) → радиус-запросы (см. hookmap 0x06002989).
- Туман войны/исследованность: 0x020000AB, байт-грид + A8-текстура; там же world→map transform.

## Прочие факты

- Логи игры: `%ProgramData%\<путь из строк>`; наш лог: `Mods/loader.log`.
- Настройки/бинды: `%ProgramData%\ForceOfNature\config.txt`, строки `bind <Action> <Key>`;
  действия: MoveForward/MoveBackward/StrafeLeft/StrafeRight/Use/Inventory/Build/Craft/Interact/Map/Quests/
  PickAll/HarvestAll/Chat/FastAccess1..8. **LeftShift/RightShift игрой НЕ заняты** (единственное использование —
  caps в текстовом контроле 0x06000D62) → безопасны для спринта.
- Стамина в оригинале тратится на АТАКИ (не на бег); бег дефолтный, ходьба при усталости/ScriptFlags.SlowMoving.
- Краш-дампы игры: `forceofnature_<pid>_crash_<ts>.mdmp` в корне (нативные, D3D-драйвер).

## Именованное дерево декомпиляции (вариант C, 2026-11-30)

Пайплайн `Modding\make_named.ps1` (de4dot → dnSpy → typemap → якорные переименования → dnSpy):

1. **de4dot-cex v4.0** (`Modding\tools\de4dot\`) чистит оригинальные `.bak`: переименовывает `#=q...` в
   `Class968/GClass12/method_5/...`, статически дешифрует ВСЕ строки, восстанавливает `Main`, удаляет мусор
   (1942→1927 типов). Выход: `Modding\clean\ForceOfNatureDX11-cleaned.exe` (+ `ForceOfNature-cleaned.exe` для DX9).
2. **FoNNamer** (`Modding\src\Namer\Namer.cs`, Cecil):
   - `map`: сопоставляет декомпиляции `DX11_readable` (оригинал) и `DX11_clean` (cleaned) ПО-БЛОЧНО
     (нормализованные хеши членов между `// Token:`-комментариями) → `typemap_dx11.tsv` (голоса по типам,
     1401/1476) и `membermap_dx11.tsv` (12k+ точных пар токенов).
   - `rename`: применяет `anchors_dx11.tsv` (оригинальные токены из 20-hookmap-dx11.md → осмысленные имена:
     GameProcess, Hero, Body, Engine, GetMoveSpeed, ...) через membermap, fallback — сопоставление по
     форме сигнатуры. Выход: `Modding\clean\ForceOfNatureDX11-named.exe` + `naming_log.tsv`.
3. Финальная декомпиляция → **`Modding\decompiled\DX11_named\ForceOfNatureDX11` — основное дерево для RE**.
   `DX11_clean` (без якорей) и `DX9_clean` — промежуточное/справочное.

ВАЖНО:
- **Токены в cleaned/named сборках ДРУГИЕ** (entry DX11 0x060010CF → 0x060010B8). Моды/патчер обязаны
  использовать токены ОРИГИНАЛЬНОГО exe (20-hookmap-dx11.md); named-дерево — только для чтения/навигации.
  В named-дереве `// Token:`-комментарии — это токены cleaned-сборки.
- Соответствие «оригинальный токен → имя» лежит в `Modding\clean\naming_log.tsv`.
- GetHero-«сессия» и GameProcess — один тип: hero.GetSession() возвращает GameProcess (якорь Session пропущен).
- Расширение имён: добавить строки в `anchors_dx11.tsv` → `powershell -File Modding\make_named.ps1 -SkipDe4dot`.
- Новые типы из Main: Program (Class313), SteamWrapper (Class290), Logger (Class780), AppPaths (Class992),
  GameSettings (Class403). RunSpeed/WalkSpeed — выжившие настоящие имена свойств.
