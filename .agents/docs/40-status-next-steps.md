# Status & Next Steps (обновлено 2026-11-30)

## Проверено и работает

- [x] Cecil-инжект прокси в Main обеих exe; игра стартует с лоадером и без него (try/catch).
- [x] Лоадер: лог, sha256, AssemblyResolve-unification, загруз Mods/*.dll, IMod-жизненный цикл.
- [x] StringDump изнутри процесса: 2084 строки DX11 / 2093 DX9, 0 отказов; JSON + readable-дерево.
- [x] Harmony 2.2.2 net35 на CLR2: патчи 0x06002708 (prefix+postfix от разных Harmony-инстансов) и 0x06003184 ставятся без ошибок.
- [x] Кадровый prefix стреляет (`FramePrefix first tick`), input-цепочка резолвится (`inputAvailable=True`),
      `KeyboardState.IsPressed` видит LeftShift (`LeftShift is down`).
- [x] Запуск через Steam: DX11 рендерит мир (скриншот: герой, хотбар, полосы Здоровье/Энергия), окно не свёрнуто.
- [x] Оверлей больше не сворачивает игру (NOACTIVATE + ShowWithoutActivation + показ только in-game/foreground).
- [x] **Вариант C декомпиляции (2026-11-30)**: обфускатор — Eazfuscator.NET 3.3.149–3.4 (de4dot-cex v4.0, не Reactor!).
      de4dot снял имена+строки → `DX11_clean`; FoNNamer сопоставил 12024 пары членов / 1401 тип
      (`DX11_readable` ↔ `DX11_clean`) и применил 171/172 якоря hookmap → **`DX11_named`** (GameProcess,
      Hero, Body, Engine, GetMoveSpeed, MoveUpdate — формула спринта сверена с hookmap). DX9 → `DX9_clean`.
      Воспроизведение: `powershell -File Modding\make_named.ps1`. Токены named/cleaned сборок ДРУГИЕ —
      для хуков использовать только оригинальные токены (20-hookmap-dx11.md).

## Закрытые проблемы (все подтверждены пользователем к 2026-12-01)

0. **«Окно игры не отображается/не фокусится» (РЕШЕНО)**: две причины в кадровом методе 0x06002708:
   (а) само-сворачивание `form.WindowState = Minimized` при !Focused && mode!=Windowed (~строки 379–384);
   (б) гейт рендера `if (form.Focused)` — при фоновом Steam-старте форма может навсегда остаться
   foreground-без-WM-фокуса (`Focused=False` при `GetForegroundWindow()==hwnd`; проверено через
   AttachThreadInput+GetFocus=0) → dispatch не запускался, окно пустое/«прозрачное» (DWM-поверхность пуста).
   Fix: `CorePatches` (Harmony id fon.loader.core, транспайлер 0x06002708): вырезает
   [ldarg.0, ldfld form, ldc.i4.1 (Minimized==1!), callvirt set_WindowState] и заменяет
   `callvirt Control::get_Focused` → `call CorePatches.ShouldRender(Form)` (Focused || foreground+visible+!minimized).
   Лог-маркеры: `NoAutoMinimize removed 4 IL instructions, get_Focused replaced: 1`, `DIAG: MENU/GAME dispatch ran`.
   Килл-свич: файл `Mods/config/no_corepatch.txt`. Диаг-постфиксы: concrete dispatch MenuProcess 0x06002642 /
   GameProcess 0x06001EFA (абстрактный 0x060030CD патчить НЕЛЬЗЯ — InvalidProgramException).
   Посекундные DIAG-логи теперь только при наличии `Mods/config/diag.txt`.
1. **IsInGame был всегда false в сингле** (флаг 0x06001EB2 пишется 1 раз в ctor GameProcess как
   `(localClientProc != null)` = null в SP). Fix: `GameAccess.IsInGame => Hero != null`. Подтверждено.
2. **Оверлей не показывался / сворачивал игру**: (a) без NOACTIVATE/ShowWithoutActivation оверлей крал
   активацию → borderless-игра сворачивалась («белый экран»); (b) рассинхрон `visible2`/`Visible`;
   (c) v1.2 ULW: `CreateCompatibleDC` объявлен в user32 вместо gdi32 (EntryPointNotFoundException).
   Финал v1.3: вернулся к TransparencyKey color-key + строго непрозрачная отрисовка + жёсткий clip круга +
   порог альфы тумана 0/255. Подтверждено: «Карта полностью работает».
3. **Бег «слабое ускорение + огромный расход»**: дефолты factor=1.8/drain=20 c + флэппинг у порога стамины
   (вкл/выкл каждый кадр → ускорение через кадр). Fix: factor=2.2, drain=5, minStamina=3 + гистерезис
   (engage при >=minStamina, disengage при <=0.5). Подтверждено.
4. **Курсор виден в мире**: Win32 display-count агрегируется по процессу; stray Cursor.Show() с потока
   оверлея (WinForms) давал +1 против game-thread −1. Fix (CorePatches): нормализация счётчика потока
   оверлея к 0 + подмена дескриптора курсора на невидимый (прозрачная иконка 32×32: `SetCursor` каждый кадр
   и `form.Cursor` по переходу флага 0x0600254B). Подтверждено: «фикс курсора работает».
5. **FOV-буст (из параллельной сессии, SprintMod v1.1)**: токен исправлен с 0x0600246E (сеттер-пустышка)
   на **0x06002498** (PerspectiveFovLH(0.7853982f,…), константа входит один раз). Гейт: `fovHook`.
   **Подтверждено пользователем 2026-12-01: работает; дефолт включён (fovHook=true).**

## Проект финализирован (2026-12-01)

- Всё моддинговое вынесено в проект `Modding/` (README.md EN + README.ru.md, build→dist, install/uninstall).
- Установка на чистую игру: `build.ps1` → `install.ps1` → Steam (DX11). Откат: `uninstall.ps1` / Steam verify.
- Подтверждено пользователем в игре: бег, миникарта (родная карта, круг, без фона), окно/фокус, курсор, FOV.
- **Публикация**: релиз-пайплайн `package.ps1` → `release\FoNMod-v1.0.0.zip` (908 КБ: рантайм + Install.bat/
  Uninstall.bat + README.txt + Mods\ + ModSDK\). Тест на чистой копии: install→patch→uninstall→exe==pristine.
  Репозиторий: `.gitignore` исключает decompiled/clean/tools/dist/build/release; `fetch-tools.ps1` качает
  dev-инструменты; THIRD-PARTY.md (лицензии + anti-DRM statement); README: путь игрока/разработчика/автора модов.

## Бэклог

- Миникарта v2: in-game отрисовка через HUD-pass 0x060017CA + Forms.fx quad 0x06001E3D/0x06001E3E + scissor 0x06001E3B
  (работает и в exclusive fullscreen); шаблон — map-виджет 0x02000744/0x06003490.
- Точки существ на миникарте: категория через WorldObject.0x06002DA6/0x06002DB4 или отдельные радиус-запросы игроков
  (0x0600298A включает player processes).
- Поддержка DX9: повторный проход RE по `DX9_clean` (имена/строки уже чистые; нужна своя таблица токенов),
  вторая таблица токенов в GameTokens + профиль в GameAccess.Supported. При желании — якоря DX9
  (typemap через DX9-readable дерево, которого пока нет).
- Расширение anchors_dx11.tsv по ходу RE (новые типы/методы) → `make_named.ps1 -SkipDe4dot` (2–4 мин).
- Консоль/команды модов, hot-reload модов, FPS-counter как пример-мод.
- Упаковка дистрибутива: zip (патчер+dll+Mods+README), инструкция restore после Steam Verify (патчер идемпотентен из .bak).

## Журнал сессий (коротко)

- 2026-11-28: разведка (PE/.NET/obfuscation), dnSpy-декомпиляция, дешифр строк runtime-дампом, patcher+loader v0.1,
  RE тремя субагентами (movement/stamina, world/map/camera, input/loop/HUD), loader v0.2 + Sprint + Minimap,
  фикс фокуса оверлея (белый экран/свёртывание).
- 2026-11-30: найдена причина «моды не работают» (IsInGame-флаг в SP), фиксы IsInGame + Visible2, контекст выгружен в `.agents/docs`.
- 2026-11-30 (2): вариант C декомпиляции — de4dot-cex (Eazfuscator.NET, не Reactor!), FoNNamer (typemap/membermap
  по нормализованным хешам блоков + якорные переименования Cecil), DX11_named (171/172 якорей) + DX9_clean,
  скрипт make_named.ps1, доки обновлены.
