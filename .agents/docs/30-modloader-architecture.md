# Mod Loader Architecture

## FoNPatcher (Modding/src/Patcher/Patcher.cs, net4x + Mono.Cecil net40)

- Цели по умолчанию `ForceOfNatureDX11.exe`; `--target X.exe`, `--restore`.
- Первый запуск сохраняет `<exe>.bak` (pristine); далее всегда патчит ИЗ .bak (идемпотентно).
- Инжект: новый тип `FoNModBootstrapProxy` (public static abstract sealed) с методом `Run()`:
  IL = `try { Assembly.Load("FoNModLoader").GetType("FoNModLoader.Bootstrapper").GetMethod("Init").Invoke(null,null); } catch {}`
  (MemberRef'ы на mscorlib строятся вручную: Assembly.Load(string), Assembly.GetType(string),
  Type.GetMethod(string)→MethodInfo, MethodBase.Invoke(object,object[]); ExceptionHandler Catch(object)).
  В начало `Main` вставляется `call Run`. Статическая ссылка на лоадер НЕ добавляется → игра живёт без лоадера.
- Проверка «уже пропатчен»: поиск `call <Run>` в теле entry.
- Cecil перезаписывает PE компактнее оригинала (размер exe меняется) — это НОРМАЛЬНО.

## FoNModLoader (Modding/src/Loader/*.cs, net35, x86-процесс)

Компиляция: `csc v4.0.30319 /nostdlib+` с ref-ами из `C:\Windows\Microsoft.NET\Framework\v2.0.50727`
(mscorlib, System, System.Windows.Forms, System.Drawing) + System.Core 3.5 из GAC_MSIL + `SlimDX.dll` из корня игры.
(Reference Assemblies v3.5 на машине НЕ полные — использовать runtime-сборки v2! System.Core брать из GAC.)

### Bootstrapper.Init() (вызывается прокси в начале Main)
1. `Mods/`, `Mods/config/`; `Logger` → `Mods/loader.log` (append, UTF8, timestamp+PID).
2. sha256 exe → лог (пиннинг версии).
3. `AppDomain.AssemblyResolve` → возвращает УЖЕ загруженные сборки по имени (unification идентичности типов:
   моды из `Mods/` грузятся LoadFrom и иначе могли бы загрузить ВТОРУЮ копию FoNModLoader/0Harmony/SlimDX).
4. `new GameAccess(entryAssembly)`; `Supported` только для имени `ForceOfNatureDX11`.
5. Фоновый поток `StringDump.Run()` (sleep 3000 → scan IL `ldc.i4;call decryptor` → invoke → JSON).
6. `LoadMods()`: `Mods/*.dll` кроме {FoNModLoader,0Harmony,Mono.Cecil,SlimDX} → LoadFrom → типы : IMod,
   ctor() → `Load(new ModApi{Game, Config=ModConfig(Name), ModsDirectory})`. Каждый мод в try/catch.

### GameAccess (reflection по токенам, кэш MethodBase/FieldInfo)
- `M(token)/F(token)` → ResolveMethod/ResolveField + кэш; `Invoke(target,token,args)`.
- Кэши объектов с инвалидацией при смене героя: Hero (static 0x06001EE5) → HeroBody (0x060005D4),
  HeroAggregator (0x060005D6), MapMgr (hero→0x06000602→0x06001ECC).
- `IsInGame` = **Hero != null** (флаг 0x06001EB2 НЕ надёжен в сингле — ставится 1 раз в ctor GameProcess
  как localClientProc!=null; эмпирически всегда false в SP; исправлено 2026-11-30).
- Позиции: body.0x060028BB → boxed game-Vector3 → `.0x0600286C` → SlimDX.Vector3.
- `IsKeyDown(SlimDX Key)`: chain engine(static field 0x04000785)→0x060026FD→0x06000F5D→0x060019C7→KeyboardState.IsPressed.
  KeyboardState в SlimDX — КЛАСС (не struct!), `KeyboardState?` недопустим.
- `ChangeStamina(delta)`: vitals 0x0600312B(delta, 0f, Enum.ToObject(paramType,0)).
- `QueryNearby(radius)`: mapMgr.0x06002989(boxedHeroVec3, radius) → IEnumerable → List<object>.
- `EntityMapColor`: descriptor.0x0600294C; reflection Invoke разворачивает Nullable<T> в boxed struct|null;
  PackColor читает 4 byte-поля struct'а → 0xAARRGGBB.
- `GameWindowHandle/GameForm`: static field 0x04000072 → Form.Handle.

### ModApi / IMod / ModConfig
- `IMod { Name, Version, Load(ModApi), Unload() }`.
- `ModConfig`: INI `[section] key=value` из `Mods/config/<Name>.ini`; GetFloat/GetInt/GetBool/GetString;
  `WriteDefaultsIfMissing(...)` создаёт файл с дефолтами при первом Load.

## SprintMod (Mods/SprintMod.dll)
- Harmony id `fon.mod.sprint`. Patch: frame 0x06002708 **prefix** (`FramePrefix`), MoveSpeed 0x06003184 **postfix**.
- FramePrefix (каждый кадр, до dispatch): dt из TickCount; `want = IsInGame && IsKeyDown(key)`;
  если drain && stamina<=min → want=false; `sprintActive=want`; drain: ChangeStamina(-rate*dt).
- MoveSpeedPostfix(ref float __result, object __instance): если sprintActive && __instance==HeroAggregator →
  `__result = ((1+__result*0.01)*factor - 1)*100` (точный множитель скорости). Гейтинг по агрегатору героя,
  чтобы NPC не ускорялись. Диаг-логи: first tick / IsInGame=true / key down / activated / postfix isHeroAggregator (×3).
- Конфиг: key=LeftShift, factor=1.8, drainStamina=true, drainPerSecond=20, minStamina=5.

## MinimapMod (Mods/MinimapMod.dll) — v1 оверлей
- Harmony id `fon.mod.minimap`. Patch: frame 0x06002708 **postfix** (`FramePostfix`, игровой поток):
  edge-detect toggle-клавиши (F7); throttle 1/refreshHz; снапшот: hero pos/facing + QueryNearby(radius),
  для каждого WorldObject: MapColor (skip -1), position, MapSize → `MapSnapshot` (lock).
- Отдельный STA-поток: `OverlayForm` (WinForms) + `System.Windows.Forms.Timer` 33 мс; `Application.Run()` БЕЗ form
  (видимость рулит таймер, чтобы не активировать окно).
- OverlayForm: Borderless, TopMost, ShowInTaskbar=false, BackColor=TransparencyKey=magenta,
  DoubleBuffered; CreateParams ExStyle |= TOPMOST|TRANSPARENT|TOOLWINDOW|LAYERED|**NOACTIVATE(0x08000000)**;
  `ShowWithoutActivation => true` (иначе fullscreen-игра сворачивалась при показе оверлея — баг 2026-11-28);
  видимость = `visible && IsInGame && Reposition()`; Reposition: GetWindowRect(game hwnd) → правый верхний угол;
  false если окно минимизировано (left<=-30000 / w,h<100) или GetForegroundWindow()!=game hwnd.
- Отрисовка GDI+: круг-радар (clip), точки сущностей (цвет=MapColor, r~MapSize), поворот «вверх=взгляд героя»
  (up = dx*sinF+dy*cosF, right = −dx*cosF+dy*sinF), «N» по краю, стрелка игрока в центре.
- **Известный баг, исправлен 2026-11-30, ждёт ретеста**: поле `visible2` стартовало true при Visible=false →
  сеттер никогда не показывал форму. Теперь `visible2=false` + безусловный assign.
- Конфиг: size=200, radius=40, toggleKey=F7, rotateWithPlayer=true, showNorth=true, dotScale=1.0, margin=16, refreshHz=20.

## Сборка (Modding/build.ps1)
- Loader: csc v4 `/nostdlib+ /target:library` + ref v2/v3.5GAC/SlimDX → `FoNModLoader.dll` в корень.
- Моды: каждый `src/Mods/*.cs` → `Mods/<Name>.dll`; refs: v2-сборки + SlimDX + `FoNModLoader.dll` + `0Harmony.dll`.
- Patcher: csc v4 default (net4x) + Mono.Cecil net40 → `FoNPatcher.exe`; рядом копируется Mono.Cecil.dll;
  0Harmony.dll (lib/net35) копируется в корень.
- ВАЖНО: csc v4 = C# 5, net35-таргет: без async/await, без string interpolation в коде лоадера/модов.

## Подводные камни (выучены кровью)
1. Прямой запуск exe = «Unable to verify Steam user ID» (Encrypted App Ticket) → только Steam.
2. Оверлей-окно без NOACTIVATE/ShowWithoutActivation сворачивает borderless-fullscreen игру (крадёт активацию).
3. `Application.Run(form)` активирует форму — использовать `Application.Run()` + ручную видимость.
4. Reflection Invoke метода с Nullable<T> возвращает boxed T или null (не Nullable).
5. SlimDX KeyboardState — класс.
6. Harmony postfix на метод с ref-параметром возврата: `ref float __result`.
7. HarmonyMethod-ctor (Type,string,BindingFlags) НЕ существует — использовать `AccessTools.Method(type,name)`.
8. LoadFrom-моды: без AssemblyResolve-unification ломается идентичность IMod.
9. Токены/ключи строк разные у DX9 и DX11; карта = только DX11.
10. `GetWindowRect` свёрнутого окна = (-32000,-32000) — детект минимизации.
11. steam://rungameid/568570 стартует DX9 без диалога; DX11 — выбор в диалоге клиента Steam.
12. **GDI+ Bitmap не потокобезопасен**: нельзя Save()/рисовать один Bitmap с двух потоков одновременно
    («Object is currently in use elsewhere», битый image = белый квадрат с красным X). Дамп PNG делать ДО
    публикации bitmap в снапшот; OnPaint целиком в try/catch; Application.ThreadException += delegate{} в loop оверлея.
13. Пока игра запущена, её процесс держит FoNModLoader.dll/Mods/*.dll → пересборка невозможна (CS2012);
    сначала закрыть игру.
