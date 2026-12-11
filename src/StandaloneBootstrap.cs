using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;

namespace LorStandaloneBootstrap
{
    // This assembly deliberately has no Harmony or runtime-module reference.
    public sealed class Initializer : ModInitializer
    {
        public override void OnInitializeMod()
        {
            try
            {
                string root = Directory.GetParent(Assembly.GetExecutingAssembly().Location).Parent.FullName;
                Bootstrap.Run(root, delegate(string text) { UnityEngine.Debug.Log("[LoRStandalone] " + text); });
            }
            catch (Exception ex)
            {
                string message = "[LoRStandalone] " + (ex is DependencyCompatibilityException
                    ? "公共补丁库不兼容，汉化尚未初始化。请保留 Player.log 中的库版本与路径；这不是旧文件残留提示。\n"
                    : "初始化失败，请查看下方具体原因并保留 Player.log。\n") + ex;
                UnityEngine.Debug.LogError(message);
                Singleton<Mod.ModContentManager>.Instance.AddErrorLog(message);
            }
        }
    }

    internal static class Bootstrap
    {
        internal const string Version = "2026.11.23-standalone2";
        private const string StateKey = "codex.lor_text_override_test.bootstrap.state";
        internal static readonly string[] Modules = {
            "LorCreatureDialogPrefabCompatibility", "LorLanguageLayerRefreshCompatibility",
            "LorNativeFallbackMaterialBridge", "LorOptionBattleUnlockCompatibility",
            "LorOriginalFontFallbackBridge", "LorStoryLanguageComparison", "LorTextOverrideTest"
        };
        // Private files retain exact identities. Shared libraries are checked by API
        // and actual backend type bindings, without replacing another mod's library.
        internal static readonly string[] Libraries = {
            "Mono.Cecil", "MonoMod.Utils", "MonoMod.RuntimeDetour", "0Harmony"
        };
        private static readonly string[] Identities = {
            "Mono.Cecil, Version=0.10.4.0, Culture=neutral, PublicKeyToken=50cebf1cceb9d05e",
            "MonoMod.Utils, Version=22.1.29.1, Culture=neutral, PublicKeyToken=null",
            "MonoMod.RuntimeDetour, Version=22.1.29.1, Culture=neutral, PublicKeyToken=null",
            "0Harmony, Version=2.9.0.0, Culture=neutral, PublicKeyToken=null"
        };

        internal static void Run(string root, Action<string> log)
        {
            lock (AppDomain.CurrentDomain)
            {
                string state = AppDomain.CurrentDomain.GetData(StateKey) as string;
                if (state == "complete") { log("Already initialized; duplicate call ignored."); return; }
                if (state != null)
                    throw new InvalidOperationException("Previous initialization is " + state + "; restart the game before retrying.");
                AppDomain.CurrentDomain.SetData(StateKey, "starting");
            }
            var timer = Stopwatch.StartNew();
            try
            {
                root = Path.GetFullPath(root);
                ValidateLayout(root);
                var libraries = PrepareLibraries(root, log);
                ValidateHarmony(libraries[3]);
                var assemblies = new Assembly[Modules.Length];
                // Load the complete set before touching any initializer/static fields.
                for (int i = 0; i < Modules.Length; i++)
                    assemblies[i] = Assembly.LoadFrom(Path.Combine(root, "Runtime", Modules[i] + ".dll"));
                var initializers = new Type[Modules.Length];
                for (int i = 0; i < Modules.Length; i++)
                {
                    assemblies[i].GetTypes(); // fail before applying patches if a dependency is missing
                    initializers[i] = assemblies[i].GetType(Modules[i] + ".Initializer", true);
                    if (!typeof(ModInitializer).IsAssignableFrom(initializers[i]) || initializers[i].IsAbstract)
                        throw new TypeLoadException("Invalid initializer: " + initializers[i].FullName);
                }
                for (int i = 0; i < initializers.Length; i++)
                {
                    var part = Stopwatch.StartNew();
                    ((ModInitializer)Activator.CreateInstance(initializers[i])).OnInitializeMod();
                    log(Modules[i] + " initialized in " + part.ElapsedMilliseconds + " ms");
                }
                AppDomain.CurrentDomain.SetData(StateKey, "complete");
                log(Version + " ready in " + timer.ElapsedMilliseconds + " ms; root=" + root);
            }
            catch
            {
                // A partially patched Unity process cannot be rolled back by unloading
                // DLLs. Never retry and duplicate patches in the same process.
                AppDomain.CurrentDomain.SetData(StateKey, "failed");
                throw;
            }
        }

        internal static void ValidateLayout(string root)
        {
            string entryDir = Path.Combine(root, "Assemblies");
            foreach (string path in Directory.GetFiles(entryDir, "*.dll", SearchOption.TopDirectoryOnly))
                if (!string.Equals(Path.GetFileName(path), "LorStandaloneBootstrap.dll", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("旧文件或未知 DLL 残留在 Assemblies：" + path + ". Move the old mod folder outside Mods and install a clean copy.");
            for (int i = 0; i < Modules.Length; i++)
            {
                string name = Modules[i];
                if (FindLoaded(name) != null)
                    throw new InvalidOperationException("功能组件已被另一加载器或旧副本加载：" + name + ". Restart with a clean installation; initialization was not repeated.");
                var identity = AssemblyName.GetAssemblyName(Path.Combine(root, "Runtime", name + ".dll"));
                if (identity.Name != name) throw new InvalidDataException("Wrong runtime module: " + name);
            }
        }

        internal static Assembly[] PrepareLibraries(string root, Action<string> log)
        {
            try
            {
                var result = new Assembly[Libraries.Length];
                bool needPrivate = false;
                // Unsigned Harmony/MonoMod libraries must have one shared identity.
                // Cecil is strong-named: different versions may legitimately coexist.
                for (int i = 1; i < result.Length; i++)
                {
                    result[i] = FindLoaded(Libraries[i]);
                    if (result[i] == null)
                    {
                        CheckPrivateFile(root, i);
                        needPrivate = true;
                    }
                }
                if (needPrivate)
                {
                    result[0] = FindLoadedExact(Identities[0]);
                    if (result[0] == null) CheckPrivateFile(root, 0);
                }
                // All private identities are checked before loading any of them.
                if (needPrivate && result[0] == null)
                    result[0] = Assembly.LoadFrom(Path.Combine(root, "Dependencies", Libraries[0] + ".dll"));
                for (int i = 1; i < result.Length; i++)
                    if (result[i] == null)
                        result[i] = Assembly.LoadFrom(Path.Combine(root, "Dependencies", Libraries[i] + ".dll"));

                ValidateHarmony(result[3]);
                result[0] = ValidateBackendBindings(result[3], result[1], result[2]);
                for (int i = 0; i < result.Length; i++) log("Using " + Describe(result[i]));
                // Resolve no foreign paths and install no AssemblyResolve handler.
                return result;
            }
            catch (DependencyCompatibilityException) { throw; }
            catch (Exception ex)
            {
                throw new DependencyCompatibilityException("无法解析兼容的公共补丁库。未替换其它 Mod 的 DLL。\n" + LoadedLibraryDetails(), ex);
            }
        }

        private static void CheckPrivateFile(string root, int index)
        {
            var name = AssemblyName.GetAssemblyName(Path.Combine(root, "Dependencies", Libraries[index] + ".dll"));
            if (name.FullName != Identities[index])
                throw new InvalidDataException("包内依赖缺失或被替换：" + Libraries[index] + "; actual " + name.FullName);
        }

        private static Assembly FindLoadedExact(string identity)
        {
            Assembly found = null;
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.FullName != identity) continue;
                if (found != null && !object.ReferenceEquals(found, assembly))
                    throw new InvalidOperationException("同一依赖身份有多个实例：" + identity);
                found = assembly;
            }
            return found;
        }

        private static Assembly ValidateBackendBindings(Assembly harmony, Assembly utils, Assembly detour)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
            Type patcher = harmony.GetType("HarmonyLib.Public.Patching.ManagedMethodPatcher", true);
            FieldInfo body = patcher.GetField("hookBody", flags), hook = patcher.GetField("ilHook", flags);
            Type dynamicMethod = utils.GetType("MonoMod.Utils.DynamicMethodDefinition", true);
            PropertyInfo definition = dynamicMethod.GetProperty("Definition", flags);
            FieldInfo manipulator = detour.GetType("MonoMod.RuntimeDetour.ILHook", true).GetField("Manipulator", flags);
            if (body == null || hook == null || definition == null || manipulator == null)
                throw new NotSupportedException("HarmonyX/MonoMod 后端结构尚未适配。");
            Assembly cecil = definition.PropertyType.Assembly;
            if (body.FieldType.FullName != "Mono.Cecil.Cil.MethodBody" ||
                definition.PropertyType.FullName != "Mono.Cecil.MethodDefinition" ||
                cecil.GetName().Name != "Mono.Cecil" || body.FieldType.Assembly != cecil ||
                hook.FieldType.Assembly != detour || manipulator.FieldType.Assembly != utils)
                throw new NotSupportedException("公共库实际绑定不一致；继续打补丁会出现类型或方法缺失。\n" +
                    "Harmony -> " + Describe(body.FieldType.Assembly) + "\nMonoMod -> " + Describe(cecil));
            return cecil;
        }

        private static string Describe(Assembly assembly)
        {
            string location;
            try { location = assembly.Location; } catch { location = "<memory>"; }
            return assembly.FullName + " :: " + location;
        }

        private static string LoadedLibraryDetails()
        {
            var lines = new List<string>();
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
                if (Array.IndexOf(Libraries, assembly.GetName().Name) >= 0) lines.Add(Describe(assembly));
            return string.Join("\n", lines.ToArray());
        }

        internal static Assembly FindLoaded(string name)
        {
            Assembly found = null;
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (!string.Equals(assembly.GetName().Name, name, StringComparison.OrdinalIgnoreCase)) continue;
                if (found != null && !object.ReferenceEquals(found, assembly))
                    throw new InvalidOperationException("Multiple loaded copies of " + name + "; dependency identity is ambiguous. Restart without duplicate loaders.");
                found = assembly;
            }
            return found;
        }

        internal static void ValidateHarmony(Assembly assembly)
        {
            bool detour = false, utils = false;
            foreach (var reference in assembly.GetReferencedAssemblies())
            {
                if (reference.Name == "MonoMod.RuntimeDetour") detour = true;
                if (reference.Name == "MonoMod.Utils") utils = true;
            }
            if (!detour || !utils || assembly.GetName().Name != "0Harmony")
                throw new NotSupportedException("Loaded 0Harmony is not a compatible HarmonyX backend.");
            Type h = assembly.GetType("HarmonyLib.Harmony", true);
            Type hm = assembly.GetType("HarmonyLib.HarmonyMethod", true);
            Type ci = assembly.GetType("HarmonyLib.CodeInstruction", true);
            Type patch = assembly.GetType("HarmonyLib.Patch", true);
            Type patches = assembly.GetType("HarmonyLib.Patches", true);
            Type access = assembly.GetType("HarmonyLib.AccessTools", true);
            if (h.GetConstructor(new[] { typeof(string) }) == null ||
                hm.GetConstructor(new[] { typeof(MethodInfo) }) == null ||
                hm.GetConstructor(new[] { typeof(Type), typeof(string), typeof(Type[]) }) == null)
                throw new MissingMethodException("Required Harmony constructors are missing.");
            RequireMethod(h, "Patch", typeof(MethodInfo), typeof(MethodBase), hm, hm, hm, hm, hm);
            RequireMethod(h, "Unpatch", typeof(void), typeof(MethodBase), typeof(MethodInfo));
            RequireMethod(h, "GetPatchInfo", patches, typeof(MethodBase));
            RequireMethod(h, "GetAllPatchedMethods", typeof(IEnumerable<MethodBase>));
            RequireMethod(access, "Field", typeof(FieldInfo), typeof(Type), typeof(string));
            RequireMethod(access, "Method", typeof(MethodInfo), typeof(Type), typeof(string), typeof(Type[]), typeof(Type[]));
            RequireMethod(access, "PropertySetter", typeof(MethodInfo), typeof(Type), typeof(string));
            RequireMethod(access, "GetDeclaredMethods", typeof(List<MethodInfo>), typeof(Type));
            RequireMethod(patch, "get_PatchMethod", typeof(MethodInfo));
            RequireMethod(assembly.GetType("HarmonyLib.CodeInstructionExtensions", true), "LoadsConstant", typeof(bool), ci, typeof(long));
            RequireField(ci, "opcode", typeof(System.Reflection.Emit.OpCode));
            RequireField(ci, "operand", typeof(object));
            RequireField(ci, "labels", typeof(List<System.Reflection.Emit.Label>));
            RequireField(ci, "blocks", typeof(List<>).MakeGenericType(assembly.GetType("HarmonyLib.ExceptionBlock", true)));
            RequireField(hm, "priority", typeof(int));
            Type collection = typeof(System.Collections.ObjectModel.ReadOnlyCollection<>).MakeGenericType(patch);
            foreach (string name in new[] { "Prefixes", "Postfixes", "Transpilers", "Finalizers" }) RequireField(patches, name, collection);
        }

        private static void RequireMethod(Type type, string name, Type result, params Type[] args)
        {
            MethodInfo method = type.GetMethod(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static, null, args, null);
            if (method == null || method.ReturnType != result) throw new MissingMethodException(type.FullName, name);
        }

        private static void RequireField(Type type, string name, Type fieldType)
        {
            FieldInfo field = type.GetField(name);
            if (field == null || field.FieldType != fieldType) throw new MissingFieldException(type.FullName, name);
        }
    }

    internal sealed class DependencyCompatibilityException : NotSupportedException
    {
        internal DependencyCompatibilityException(string message, Exception inner) : base(message, inner) { }
    }
}
