# Hook Map — ForceOfNatureDX11 (v1.1.21, exe sha256 5e413bd1d7a9a742bf091f8...9cfec9cb4)

Все токены проверены по `// Token:`-комментариям в `Modding/decompiled/DX11_readable/`.
Использовать через `gameAssembly.ManifestModule.ResolveMethod(token)` / `ResolveField(token)`.
Полные обфусцированные имена приведены там, где нужны для grep; в коде мода — только токены
(`Modding/src/Loader/GameTokens.cs`).

> **Читаемая версия кода**: `Modding/decompiled/DX11_named/ForceOfNatureDX11/` — там этим токенам
> соответствуют осмысленные имена (см. `Modding/clean/naming_log.tsv`: оригинальный токен → имя).
> ВНИМАНИЕ: `// Token:`-комментарии в named/cleaned деревьях — токены ДРУГИХ сборок; для хуков
> использовать только токены из этой таблицы (оригинальный exe).
> Ключевые имена типов: GameProcess 0x0200042F, Hero 0x0200005B, Body 0x0200059C, Vitals 0x020006CD,
> StatAggregator 0x020006D7, Engine (тип поля 0x04000785), Program 0x0200020C, MovementController 0x02000619,
> MapManager 0x020005AA, WorldObject 0x0200063E, WorldInfo 0x0200011E, FogOfWar 0x020000AB,
> Camera 0x0200046B, Renderer 0x02000504, UiManager 0x02000318, FormsQuadRenderer 0x02000425,
> GameVector3 0x02000592, GameVector2 0x02000400. GetHero-«сессия» = GameProcess.

## Глобальный доступ

| Что | Токен | Вид | Примечание |
|---|---|---|---|
| GameProcess static-класс | type `0x0200042F` | — | файл `#=qKitkFiD$XViVDaz3IwQg6SOs8W7FgJ7zwZyqoz1W9xpxzE5Lz78IqI5uc.cs` |
| In-game флаг (НЕ НАДЕЖНЫЙ в сингле!) | `0x06001EB2` | static bool | ставится 1 раз в ctor GameProcess = (localClientProc != null); в SP остаётся false |
| GetHero (Level/local player) | `0x06001EE5` | static → obj `0x0200005B` | **надёжный признак «в игре»: != null** |
| GetScene | `0x06001EE7` | static | |
| Engine instance | field `0x04000785` на type `0x0200020C` | static field | entry-класс Main |
| Engine → UI context | `0x060026FD` | instance | → `0x020001CD` |
| UI context → input wrapper | `0x06000F5D` | instance | → `0x02000374` |
| Engine → graphics wrapper | GameProcess `0x06001EA2` | instance | → `0x020005CC` |

## Hero / Level (`0x0200005B`, файл `#=q0xFJCewTSlM2OdGv$WWorcZsdtoLQoR7T_g7cSXv5QGIAEvZEXcsVOKFu.cs`)

| Что | Токен |
|---|---|
| → body/motion component (интерфейс) | `0x060005D4` |
| → body (конкретный тип `0x0200059C`) | `0x060005D5` |
| → aggregated stats (агрегатор MoveSpeed) | `0x060005D6` |
| → engine session | `0x06000602` |
| per-frame update героя | `0x0600061F` (`#=quWbkq_iTXtktIeE3_$yLjw==(float)`) |
| поле: movement controller (`0x02000619`) | field `0x0400013C` (public readonly `#=qalH9Zzl6dtBGkF$tqzpeSA==`) |
| поле: body | field `0x0400013E` |

## Body / motion (`0x0200059C`, файл `#=qrINOQDJGYEGjVvxhpa$...2.cs`)

| Что | Токен | Тип |
|---|---|---|
| position (world) | `0x060028BB` | game-Vector3 `0x02000592` |
| position setter (XY) | `0x060028C0` | (game-Vector2) |
| velocity (derived) | `0x060028BD` | game-Vector3 |
| facing (rad) | `0x060028C1` | float |
| render yaw | `0x060028CD` | float |
| pitch | `0x060028D1` | float |
| stamina vitals | `0x060028C9` | → `0x020006CD` |
| health vitals | `0x060028C7` | → `0x020006CD` |
| body update (regen vitals и т.д.) | `0x060028D8` | (float now, float prev) |
| game-Vector3 → SlimDX.Vector3 | `0x0600286C` | instance-конвертер |
| game-Vector3 → game-Vector2 | `0x06002846` | |

## Стамина / Vitals (`0x020006CD`, файл `#=qx21fBpAjQ8TeoBLeUrEgiRWrGhASK15z8p8$1T$Hi25CcUMffybkFyh22.cs`)

| Что | Токен | Сигнатура |
|---|---|---|
| max | `0x0600311A` | () → float |
| current | `0x0600311C` | () → float |
| regen | `0x0600311E` | () → float |
| ratio cur/max | `0x06003120` | () → float |
| **change** | `0x0600312B` | (float delta, float duration, enum mode): duration=0,mode=0 → current=min(current+delta,max) немедленно |
| per-frame regen | `0x0600312C` | (float dt) |

## Скорость / СПРИНТ

| Что | Токен | Примечание |
|---|---|---|
| **Aggregated MoveSpeed getter** | `0x06003184` | на агрегаторе `0x020006D7`; **основной хук спринта (postfix, ref float)**; setter priv `0x06003185` |
| Движение-интегратор | `0x06002C8D` | (ScriptFlags, bool slow) на контроллере `0x02000619`; альтернатива (transpiler) |
| walk/slow decision | `0x06002C8A` | slow = staminaRatio<thresh \|\| SlowMoving |
| RunSpeed / WalkSpeed descr | getters `0x06002EE4` / `0x06002EE2` | на descr `0x02000677` |
| атака+трата стамины, «NoStamina» | `0x06002C90` | |

Ключевой сниппет (`0x06002C8D`, строки ~149–159 readable):
```csharp
float num4 = Sin(body.facing), num5 = Cos(body.facing);
Vector2 fwd = (num4, num5), right = (-num5, num4);
Vector2 dir = (fwd*input.Y + right*input.X).Normalize();
float num6 = slow ? descr.WalkSpeed : descr.RunSpeed;
num6 *= (1f + ((Aggregator)hero.0x060005D6()).0x06003184() * 0.01f) * terrainMult;   // ← MoveSpeed
num6 *= (now - prev);                                                                // × dt
body.SetPositionXY(netMode ? pos + dir*num6 : sweptResolve(dir, num6));
```
Формула спринта (postfix 0x06003184, гейтинг `__instance == hero.0x060005D6()`):
`__result = ((1 + __result*0.01) * factor - 1) * 100` → точный множитель скорости независимо от шмота.

## Ввод

| Что | Токен | Примечание |
|---|---|---|
| input wrapper (DirectInput) | type `0x02000374` | kb field `0x04000C70`, mouse `0x04000C71`; coop Nonexclusive\|Background |
| KeyboardState poll | `0x060019C7` | () → SlimDX.DirectInput.KeyboardState → `.IsPressed(Key)` |
| buffered keys | `0x060019C8` | |
| MouseState poll | `0x060019C9` | |
| input processor (оси WASD) | type `0x02000480`; poll `0x060020CC`, held-read `0x060020CE`, buffered-dispatch `0x060020CF` | оси: X `0x0400187D`, Y `0x0400187E` (state `0x020006AD`, getter `0x060020CB`) |
| keybinds | type `0x020001B6`; defaults `0x06000ECE`; get/set `0x06000ED3/0x06000ED4`; storage field `0x04001865` | |

## Мир / миникарта-данные

| Что | Токен | Примечание |
|---|---|---|
| session → map manager | `0x06001ECC` | на session (hero.`0x06000602`) → type `0x020005AA` |
| **radius-запрос объектов** | `0x06002989` | (game-Vector3 center, float radius) → WorldObject[] |
| radius-запрос + игроки | `0x0600298A` | (game-Vector2, float) → IEnumerable |
| WorldObject type | `0x0200063E` | |
| WorldObject position | `0x06002DB2` | → game-Vector3 |
| WorldObject → type descriptor | `0x06002DA8` | → `0x020005A9` |
| WorldObject state enum | `0x06002DB4` | 0 = alive/active |
| descriptor MapColor | `0x0600294C` | → Nullable<byte4 RGBA>; reflection Invoke возвращает boxed struct или null |
| descriptor MapSize | `0x0600294E` | → int |
| session → WorldInfo | `0x06001EA8` | `0x0200011E`: units-per-map-pixel X `0x040003FF`, Y `0x04000400`; map px W/H `0x04000403/0x04000404`; origin `0x040003EE` |
| fog-of-war / world→map | type `0x020000AB`, update `0x060007DB`, scale getter `0x060007D5` | mapPixel = (worldXY − origin)/unitsPerPixel |
| Signs (игрок-маркеры) | type `0x020000EC`: pos `0x0600099C`, CheckShowOnMap `0x060009A2`, ShowOnMap setter `0x060009A5`; manager session.`0x06001EBE` → `#=qe1mj5aFVzB...=` → all `#=qXa0g_Qaf75pCYNW9x1KQCg==()` | |
| chunk list | `#=qPwYkUwQ5gOl5UcARV8vNkQ==()` `0x06001E0A` | List<WorldObject> чанка |

## Камера

| Что | Токен |
|---|---|
| camera iface / concrete | `0x020003CC` / `0x0200046B` |
| Scene → camera | `0x06001A1E` (scene field `0x04000C95`) |
| target (= hero pos) | iface `0x06001BE5` / concr `0x06002058` |
| eye position | iface `0x06001BE6` / concr `0x06002059` (field `0x0400103C`) |
| view matrix | iface `0x06001BE7` / concr `0x0600205B` |
| yaw / pitch поля | `0x0400103D` / `0x0400103E` |
Камера 3rd-person: yaw следит за facing героя. Для миникарты камеру можно не трогать (hero pos + facing достаточно).

## Рендер / HUD (для миникарты v2 in-game)

| Что | Токен |
|---|---|
| renderer (DX11) | type `0x02000504`; render `0x06002486` |
| **HUD draw pass** (после 3D, до Present) | `0x060017CA` на UI-менеджере `0x02000318` (GameProcess getter `0x06001EDC`) |
| UI context | `0x020001CD`: forms-renderer `0x06000F57`, scale `0x06000F60`, client size `0x06000F70`, rt size `0x06000F71`, px→NDC `0x06000F76` |
| Forms.fx quad renderer | type `0x02000425`: quad(tex,color,pos,size,scale,colorShader,sharp) `0x06001E3D`; simple `0x06001E41/0x06001E42/0x06001E43`; rotated `0x06001E3F/0x06001E40`; **MapShader quad `0x06001E3E`**; rasterizer state `0x06001E3A`; scissor `0x06001E3B`; px→NDC `0x06001E3C`; health/stamina bars `0x06001E39` |
| готовый шаблон map-виджета | type `0x02000744`, draw `0x06003490` |
| D3D11 Device / DeviceContext | `0x0200031E`: `0x060017F7` / `0x060017F9`; Present `0x06001808` |
| graphics wrapper размеры | `0x020005CC`: W `0x06002A8B`, H `0x06002A8C`, client `0x06002A8D/E`, device `0x06002A8F` |

## Кадр / тики для модов

| Что | Токен | Примечание |
|---|---|---|
| engine frame method | `0x06002708` | **hook-точка «каждый кадр»** (prefix у Sprint, postfix у Minimap) |
| GameProcess frame | `0x06001EFA` | (bool renderThisFrame) |
| game clock | `0x06001EF2` | static float sec |

## Окно игры

| Что | Токен |
|---|---|
| static Form holder | type `0x02000025`, field `0x04000072` (ставится из Main 0x06000450) |
| Form type | `0x02000216` (RenderForm) |
HWND для оверлея: `((Form)field.GetValue(null)).Handle`; позиция — `GetWindowRect` (не читать Form.Bounds с чужого потока!).

## Данные карты мира (CPU, без GPU-readback) — для миникарты v1.1

| Что | Токен | Примечание |
|---|---|---|
| session → fog object | `0x06001ED8` | type `0x020000AB` |
| fog mask byte[] (alpha: 0=не иссл., 255=иссл.) | field `0x0400026F` | private; row-major `mask[px+py*maskW]` |
| maskW / maskH | fields `0x04000270` / `0x04000271` | = WorldInfo[0x04000403]*[0x040003EC] / [0x04000404]*[0x040003ED] |
| fog → List<chunk> | `0x060007CF` | chunk type `0x02000044` (сектор карты) |
| chunk → (sectorX,sectorY) | `0x06000520` | game-Vector2 (X `0x04000E32`, Y `0x04000E33`) |
| chunk tileW/tileH | fields `0x040000D7`/`0x040000D8` | = mask px на сектор |
| chunk base Color[] / obj Color[] | fields `0x040000D9`/`0x040000DA` | Color struct `0x020004A5` Pack=1: R`0x04001146` G`0x04001147` B`0x04001148` A`0x04001149`; пиннится GCHandle→Marshal.Copy |
| blend цвета | `0x06000E56` | t=obj.A/255; final=lerp(base,obj,t) |
| world→mask px | — | px=(int)(worldX/WorldInfo[0x040003FF]); py=(int)(worldY/WorldInfo[0x04000400]); **origin НЕ вычитается** |
| ориентация дисплея | — | игра показывает raw-массив повёрнутым на 180° (quad R180 + matrix −s,−s): display=(W−1−px, H−1−py); конфиг `mapOrient` = rot180(дефолт)/none/flipX/flipY; проверять по `Mods/map_debug.png` против карты в игре |
| reveal brush | `0x060007DF`/`0x060007E0` | 15×15 радиальный штамп, Math.Max (туман не темнеет) |
| save/load маски+цветов | `0x060007E1/E2`, chunk `0x06000528` | «mdata» в сейве (шифрованный поток) |

Композит (реализован в `GameAccess.BuildMapBitmap`): для каждого chunk по пикселям: color=lerp(base,obj,obj.A/255),
alpha=mask[px+py*maskW], запись в BGRA-буфер с поворотом ориентации → Bitmap 32bppArgb (LockBits+Marshal.Copy).
Миникарта: круглый clip, DrawImage(src-окно вокруг героя → dest-круг), NearestNeighbor, без фона;
поворот «взгляд вверх» через RotateTransform(−90°−angle(displayForward)).

## Строки-якоря (ключи DX11) для grep по readable-дереву

`Stamina`=1439604194, `StaminaRegen`=1439604180, `Base:\Message.NoStamina`=1439604300,
`Items:\Stat.MoveSpeed`=1439628316, `Items:\Stat.AttackSpeed`=1439618886, `Camera`=1439622420,
`CameraPosition`=1439616873, `GetCamera`=1439573229, `MapSize`=1439622452, `MapColor`=1439624945,
`ShowOnMap`=1439624497, `CheckShowOnMap`=1439624481, `Hero`=1439600655, `FillFromHero`=1439620183,
`Unable to verify Steam user ID`=1439569129.
