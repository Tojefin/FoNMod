// FoNPatcher — one-shot IL patcher for Force of Nature.
// Injects a fail-safe bootstrap call at the start of Main():
//   try { Assembly.Load("FoNModLoader").GetType("FoNModLoader.Bootstrapper").GetMethod("Init").Invoke(null, null); } catch { }
// Usage:
//   FoNPatcher.exe                        patch ForceOfNatureDX11.exe (default target)
//   FoNPatcher.exe --target Name.exe      patch specific exe
//   FoNPatcher.exe --restore [--target N] restore original exe from .bak
using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

static class FoNPatcher
{
    const string ProxyTypeName = "FoNModBootstrapProxy";
    const string LoaderAssemblyName = "FoNModLoader";
    const string BootstrapperTypeName = "FoNModLoader.Bootstrapper";

    static int Main(string[] args)
    {
        try
        {
            string dir = AppDomain.CurrentDomain.BaseDirectory;
            bool restore = args.Contains("--restore");
            string target = "ForceOfNatureDX11.exe";
            int ti = Array.IndexOf(args, "--target");
            if (ti >= 0 && ti + 1 < args.Length) target = args[ti + 1];

            string exe = Path.Combine(dir, target);
            string bak = exe + ".bak";

            if (restore)
            {
                if (!File.Exists(bak)) { Console.WriteLine("[FoNPatcher] No backup found: " + bak); return 1; }
                File.Copy(bak, exe, true);
                Console.WriteLine("[FoNPatcher] Restored original " + target);
                return 0;
            }

            if (!File.Exists(exe)) { Console.WriteLine("[FoNPatcher] Target not found: " + exe); return 1; }

            if (!File.Exists(bak))
                File.Copy(exe, bak);        // first run: preserve pristine original
            else
                File.Copy(bak, exe, true);  // always patch from pristine original (idempotent)

            bool patched = Patch(exe);
            Console.WriteLine(patched
                ? "[FoNPatcher] Patched " + target + "  (backup: " + Path.GetFileName(bak) + ")"
                : "[FoNPatcher] " + target + " already patched");
            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine("[FoNPatcher] FAILED: " + ex);
            return 2;
        }
    }

    static bool Patch(string exePath)
    {
        ModuleDefinition module = ModuleDefinition.ReadModule(exePath, new ReaderParameters { ReadWrite = true });
        try
        {
            MethodDefinition entry = module.EntryPoint;
            if (entry == null) throw new InvalidOperationException("Module has no entry point");
            if (entry.Body == null) throw new InvalidOperationException("Entry point has no IL body");

            TypeDefinition proxy = module.Types.FirstOrDefault(t => t.Name == ProxyTypeName);
            MethodDefinition run;
            if (proxy == null)
            {
                proxy = new TypeDefinition(string.Empty, ProxyTypeName,
                    TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed | TypeAttributes.Class,
                    module.TypeSystem.Object);
                run = BuildRunMethod(module, proxy);
                module.Types.Add(proxy);
            }
            else
            {
                run = proxy.Methods.FirstOrDefault(m => m.Name == "Run");
                if (run == null) throw new InvalidOperationException("Proxy type exists but has no Run method");
            }

            // already injected?
            foreach (Instruction ins in entry.Body.Instructions)
                if (ins.OpCode == OpCodes.Call && ReferenceEquals(ins.Operand, run))
                    return false;

            entry.Body.GetILProcessor().InsertBefore(entry.Body.Instructions[0],
                Instruction.Create(OpCodes.Call, run));
            module.Write();
            return true;
        }
        finally
        {
            module.Dispose();
        }
    }

    static MethodDefinition BuildRunMethod(ModuleDefinition module, TypeDefinition proxy)
    {
        AssemblyNameReference mscorlib = (AssemblyNameReference)module.TypeSystem.CoreLibrary;

        MethodDefinition run = new MethodDefinition("Run",
            MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig,
            module.TypeSystem.Void);
        proxy.Methods.Add(run);

        TypeReference tAssembly = new TypeReference("System.Reflection", "Assembly", module, mscorlib);
        TypeReference tType = new TypeReference("System", "Type", module, mscorlib);
        TypeReference tMethodBase = new TypeReference("System.Reflection", "MethodBase", module, mscorlib);
        TypeReference tMethodInfo = new TypeReference("System.Reflection", "MethodInfo", module, mscorlib);
        TypeReference tObject = module.TypeSystem.Object;
        TypeReference tString = module.TypeSystem.String;
        TypeReference tObjectArray = new ArrayType(tObject);

        MethodReference mAsmLoad = new MethodReference("Load", tAssembly, tAssembly);
        mAsmLoad.Parameters.Add(new ParameterDefinition(tString));

        MethodReference mAsmGetType = new MethodReference("GetType", tType, tAssembly);
        mAsmGetType.Parameters.Add(new ParameterDefinition(tString));
        mAsmGetType.HasThis = true;

        MethodReference mTypeGetMethod = new MethodReference("GetMethod", tMethodInfo, tType);
        mTypeGetMethod.Parameters.Add(new ParameterDefinition(tString));
        mTypeGetMethod.HasThis = true;

        MethodReference mInvoke = new MethodReference("Invoke", tObject, tMethodBase);
        mInvoke.Parameters.Add(new ParameterDefinition(tObject));
        mInvoke.Parameters.Add(new ParameterDefinition(tObjectArray));
        mInvoke.HasThis = true;

        ILProcessor il = run.Body.GetILProcessor();
        Instruction first = il.Create(OpCodes.Ldstr, LoaderAssemblyName);
        il.Append(first);
        il.Append(il.Create(OpCodes.Call, mAsmLoad));
        il.Append(il.Create(OpCodes.Ldstr, BootstrapperTypeName));
        il.Append(il.Create(OpCodes.Callvirt, mAsmGetType));
        il.Append(il.Create(OpCodes.Ldstr, "Init"));
        il.Append(il.Create(OpCodes.Callvirt, mTypeGetMethod));
        il.Append(il.Create(OpCodes.Ldnull));
        il.Append(il.Create(OpCodes.Ldnull));
        il.Append(il.Create(OpCodes.Callvirt, mInvoke));
        il.Append(il.Create(OpCodes.Pop));
        Instruction retInstr = il.Create(OpCodes.Ret);
        il.Append(il.Create(OpCodes.Leave, retInstr));
        Instruction catchStart = il.Create(OpCodes.Pop);
        il.Append(catchStart);
        il.Append(il.Create(OpCodes.Leave, retInstr));
        il.Append(retInstr);

        run.Body.ExceptionHandlers.Add(new ExceptionHandler(ExceptionHandlerType.Catch)
        {
            CatchType = tObject,
            TryStart = first,
            TryEnd = catchStart,
            HandlerStart = catchStart,
            HandlerEnd = retInstr
        });
        run.Body.InitLocals = true;
        return run;
    }
}
