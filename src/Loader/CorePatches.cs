// CorePatches вЂ” built-in quality-of-life patches applied by the loader itself (not a mod).
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Windows.Forms;
using HarmonyLib;

namespace FoNModLoader
{
    public static class CorePatches
    {
        public static void Apply(GameAccess game)
        {
            if (game == null || !game.Supported) return;
            Harmony harmony = new Harmony("fon.loader.core");
            try
            {
                MethodInfo frame = game.GetMethod(GameTokens.Engine_FrameMethod) as MethodInfo;
                if (frame == null) { Logger.Log("CorePatches: frame method not resolved"); return; }

                bool noCore = File.Exists(Path.Combine(Path.Combine(Bootstrapper.ModsDir, "config"), "no_corepatch.txt"));
                if (!noCore)
                {
                    harmony.Patch(frame, transpiler: new HarmonyMethod(AccessTools.Method(typeof(CorePatches), "NoAutoMinimize")));
                    Logger.Log("CorePatches: auto-minimize transpiler installed");
                }
                else Logger.Log("CorePatches: transpiler DISABLED by config/no_corepatch.txt");

                // --- diagnostics: concrete dispatch overrides (the base one is abstract) ---
                try
                {
                    MethodInfo menu = game.GetMethod(GameTokens.Process_DispatchMenu) as MethodInfo;
                    if (menu != null)
                        harmony.Patch(menu, postfix: new HarmonyMethod(AccessTools.Method(typeof(CorePatches), "DispatchMenuPostfix")));
                }
                catch (Exception ex) { Logger.Log("CorePatches: menu dispatch patch failed: " + (ex.InnerException != null ? ex.InnerException.Message : ex.Message)); }
                try
                {
                    MethodInfo gp = game.GetMethod(GameTokens.Process_DispatchGame) as MethodInfo;
                    if (gp != null)
                        harmony.Patch(gp, postfix: new HarmonyMethod(AccessTools.Method(typeof(CorePatches), "DispatchGamePostfix")));
                }
                catch (Exception ex) { Logger.Log("CorePatches: game dispatch patch failed: " + ex.Message); }
                try
                {
                    harmony.Patch(frame, postfix: new HarmonyMethod(AccessTools.Method(typeof(CorePatches), "FrameStatePostfix")));
                }
                catch (Exception ex) { Logger.Log("CorePatches: frame state patch failed: " + ex.Message); }
            }
            catch (Exception ex) { Logger.Log("CorePatches failed: " + ex); }
        }

        static int dispatchMenuCount;
        static void DispatchMenuPostfix()
        {
            if (dispatchMenuCount < 3) { dispatchMenuCount++; Logger.Log("DIAG: MENU dispatch ran #" + dispatchMenuCount); }
        }
        static int dispatchGameCount;
        static void DispatchGamePostfix()
        {
            if (dispatchGameCount < 3) { dispatchGameCount++; Logger.Log("DIAG: GAME dispatch ran #" + dispatchGameCount); }
        }

        static int lastState = -1;
        static int lastDiagLog;
        static int lastCurLog;
        static int lastDiagCheck;
        static bool diagEnabled;
        static MethodInfo cursorStateGetter;
        static void FrameStatePostfix()
        {
            try
            {
                Form f = Bootstrapper.Game != null ? Bootstrapper.Game.GameForm : null;
                if (f == null) return;
                bool fg = (Bootstrapper.Game.GameWindowHandle == GetForegroundWindow());
                int state = (f.Focused ? 1 : 0) | ((f.WindowState == FormWindowState.Minimized) ? 2 : 0) | (fg ? 4 : 0);
                if (state != lastState)
                {
                    lastState = state;
                    Logger.Log("DIAG: window state change focused=" + f.Focused +
                               " minimized=" + (f.WindowState == FormWindowState.Minimized) +
                               " foreground=" + fg);
                }
                // periodic (1/s) cursor+render diagnostics — only while Mods/config/diag.txt exists
                int now = Environment.TickCount;
                if (now - lastDiagCheck >= 5000)
                {
                    lastDiagCheck = now;
                    try { diagEnabled = File.Exists(Path.Combine(Path.Combine(Bootstrapper.ModsDir, "config"), "diag.txt")); }
                    catch { diagEnabled = false; }
                }
                bool cursorShownFlag = false;
                if (cursorStateGetter == null)
                    cursorStateGetter = Bootstrapper.Game.GetMethod(GameTokens.Cursor_StateGetter) as MethodInfo;
                if (cursorStateGetter != null)
                {
                    try { cursorShownFlag = (bool)cursorStateGetter.Invoke(null, null); } catch { }
                }

                // Force the Win32 cursor display-count to match the game's intended state.
                // Stray Cursor.Show() calls from other threads (WinForms overlay) can leave the
                // count >= 0 while the game believes the cursor is hidden; its own helper is
                // state-guarded and will never re-hide. Probe (net-zero) then correct.
                try
                {
                    int probe = ShowCursor(true);
                    ShowCursor(false);
                    int cur = probe - 1;
                    if (diagEnabled && now - lastCurLog >= 2000)
                    {
                        lastCurLog = now;
                        Logger.Log("DIAG: cursor count=" + cur + " flag=" + cursorShownFlag);
                    }
                    if (!cursorShownFlag && cur >= 0)
                    {
                        for (int i = 0; i <= cur && i < 60; i++) ShowCursor(false);
                    }
                    else if (cursorShownFlag && cur < 0)
                    {
                        for (int i = 0; i < -cur && i < 60; i++) ShowCursor(true);
                    }
                }
                catch { }

                // Belt-and-braces: independent of the display count, swap the actual cursor
                // handle to an invisible one while the game wants the cursor hidden.
                try
                {
                    if (!cursorShownFlag)
                    {
                        SetCursor(GetTransparentCursor().Handle);
                        if (lastCursorFlag != false)
                        {
                            lastCursorFlag = false;
                            f.Cursor = GetTransparentCursor();
                        }
                    }
                    else if (lastCursorFlag != true)
                    {
                        lastCursorFlag = true;
                        f.Cursor = Cursors.Default;
                    }
                }
                catch { }

                if (diagEnabled && now - lastDiagLog >= 1000)
                {
                    lastDiagLog = now;
                    Logger.Log("DIAG: shouldRender=" + ShouldRender(f) + " focused=" + f.Focused +
                               " fg=" + fg + " inGame=" + Bootstrapper.Game.IsInGame +
                               " cursorShownFlag=" + cursorShownFlag);
                }
            }
            catch { }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr GetForegroundWindow();

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern int ShowCursor(bool bShow);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr SetCursor(IntPtr hCursor);

        static bool? lastCursorFlag;
        static Cursor transparentCursor;

        static Cursor GetTransparentCursor()
        {
            if (transparentCursor == null)
            {
                using (System.Drawing.Bitmap b = new System.Drawing.Bitmap(32, 32, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                {
                    IntPtr hicon = b.GetHicon();
                    transparentCursor = new Cursor(hicon);
                }
            }
            return transparentCursor;
        }

        // The game gates update/render on `form.Focused`. When the game starts in the
        // background (Steam launch while another window has input focus) the form can end
        // up foreground-but-not-WM-focused forever, so nothing ever renders (white window).
        // Replace the get_Focused call in the frame method with our own check.
        public static bool ShouldRender(Form f)
        {
            try
            {
                if (f == null) return false;
                if (f.Focused) return true;
                return GetForegroundWindow() == f.Handle && f.Visible &&
                       f.WindowState != FormWindowState.Minimized;
            }
            catch { return false; }
        }

        // Removes the `form.WindowState = FormWindowState.Minimized` sequence from the
        //   if (settings.WindowMode != Windowed)
        //       if (form.WindowState != FormWindowState.Minimized)
        //           form.WindowState = FormWindowState.Minimized;   // <-- self-minimize when unfocused
        // We remove the setter sequence [ldarg.0 | ldfld form | ldc.i4.s 6 | callvirt set_WindowState]
        // so an unfocused borderless window stays open. Stack-neutral removal; the preceding
        // comparison/branch remains and simply jumps over nothing.
        static IEnumerable<CodeInstruction> NoAutoMinimize(IEnumerable<CodeInstruction> instructions)
        {
            List<CodeInstruction> list = new List<CodeInstruction>(instructions);
            List<CodeInstruction> result = new List<CodeInstruction>(list.Count);
            int removed = 0;
            int replacedFocus = 0;
            MethodInfo shouldRender = AccessTools.Method(typeof(CorePatches), "ShouldRender");
            for (int i = 0; i < list.Count; i++)
            {
                CodeInstruction cur = list[i];
                MethodInfo mi = cur.operand as MethodInfo;
                if (mi != null && mi.Name == "get_Focused" && mi.DeclaringType != null && mi.DeclaringType.Name == "Control")
                {
                    // form.Focused  ->  CorePatches.ShouldRender(form)   (stack: [form] -> [bool])
                    result.Add(new CodeInstruction(OpCodes.Call, shouldRender));
                    replacedFocus++;
                    continue;
                }
                bool isSet = mi != null && mi.Name == "set_WindowState" &&
                             mi.DeclaringType != null && mi.DeclaringType.Name == "Form";
                if (isSet && i >= 3)
                {
                    CodeInstruction a = list[i - 3], b = list[i - 2], c = list[i - 1];
                    bool okA = (a.opcode == OpCodes.Ldarg_0 || a.opcode == OpCodes.Ldarg || a.opcode == OpCodes.Ldarg_S);
                    bool okB = (b.opcode == OpCodes.Ldfld);
                    bool okC = (c.opcode == OpCodes.Ldc_I4_S && Convert.ToInt32(c.operand) == 1) || c.opcode == OpCodes.Ldc_I4_1; // FormWindowState.Minimized == 1
                    if (okA && okB && okC)
                    {
                        result.RemoveRange(result.Count - 3, 3); // drop ldarg/ldfld/ldc already buffered
                        removed += 4;
                        continue;                                 // drop the callvirt itself
                    }
                }
                result.Add(cur);
            }
            Logger.Log("CorePatches: NoAutoMinimize removed " + removed + " IL instructions, get_Focused replaced: " + replacedFocus);
            return result;
        }
    }
}

