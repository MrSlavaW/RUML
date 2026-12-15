using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Verse;

namespace RUML
{
    // MANA ODYSSEY: MARTIAL ARTS UNLIMITED (IsekaiOverkill) draws much of its UI
    // with hardcoded English string literals in code — those bypass the language
    // system entirely (auditor can't see them, packs can't translate them).
    // This patcher translates them at runtime, only for the Russian target:
    //  - Harmony transpiler over BodyTab / ForgeWindow / StyleArts methods
    //    (swaps dictionary ldstr literals at their source), and
    //  - sink prefixes on ManaText.Label/DisplayLine, Widgets.Label/ButtonText
    //    and TooltipHandler.TipRegion (catches literals from methods the
    //    transpiler couldn't patch, and enum names drawn uppercased).
    // Invoked reflectively from RUMLMod (Harmony types must not be touched
    // when the Harmony assembly is absent).
    public static class OverkillPatcher
    {
        public static void TryApply()
        {
            try
            {
                Harmony harmony = new Harmony("ruml.stringpatch.overkill");
                int patched = 0;

                // --- Generic text sinks (Verse) ---
                patched += PatchSinkOverloads(harmony, typeof(Widgets), "Label", 1);
                patched += PatchSinkOverloads(harmony, typeof(Widgets), "LabelMultiline", 1);
                patched += PatchSinkOverloads(harmony, typeof(Widgets), "ButtonText", 1);
                patched += PatchSinkOverloads(harmony, typeof(TooltipHandler), "TipRegion", 1);

                // ManaOdyssey Affinities.Label: return the pack injection directly
                // (the grimoire draws variant names from a catalog built before
                // language injection, so live LabelCap can stay English).
                Assembly manaAsm = AppDomain.CurrentDomain.GetAssemblies()
                    .FirstOrDefault(a => a.GetName().Name == "AManaOdyssey");
                if (manaAsm != null)
                {
                    Type affinities = FindType(manaAsm, "Affinities");
                    MethodInfo affLabel = affinities?.GetMethod("Label", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static, null, new Type[] { typeof(string) }, null);
                    if (affLabel != null)
                    {
                        harmony.Patch(affLabel, postfix: new HarmonyMethod(typeof(OverkillStringPatcher), nameof(OverkillStringPatcher.AffinityLabelPostfix)));
                        patched++;
                    }
                }

                Assembly asm = AppDomain.CurrentDomain.GetAssemblies()
                    .FirstOrDefault(a => a.GetName().Name == "IsekaiOverkill");
                if (asm == null)
                {
                    if (patched > 0)
                    {
                        Log.Message("[RUML] Hardcoded-string sink patches applied (" + patched + " methods).");
                    }
                    return;
                }

                MethodInfo transpiler = typeof(OverkillStringPatcher).GetMethod(nameof(OverkillStringPatcher.SwapTranspiler), BindingFlags.Public | BindingFlags.Static);

                // --- ManaText sinks (IsekaiOverkill's own draw helpers) ---
                Type manaText = FindType(asm, "ManaText");
                if (manaText != null)
                {
                    MethodInfo prefix = typeof(OverkillStringPatcher).GetMethod(nameof(OverkillStringPatcher.ManaTextPrefix), BindingFlags.Public | BindingFlags.Static);
                    foreach (MethodInfo m in manaText.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly))
                    {
                        if (m.Name != "Label" && m.Name != "DisplayLine") continue;
                        if (m.GetParameters().All(p => p.ParameterType != typeof(string))) continue;
                        try
                        {
                            harmony.Patch(m, prefix: new HarmonyMethod(prefix));
                            patched++;
                        }
                        catch (Exception) { }
                    }
                }

                // --- Transpiler over draw/data types ---
                int failures = 0;
                patched += PatchTypeTree(harmony, FindType(asm, "BodyTab"), transpiler, ref failures);
                patched += PatchTypeTree(harmony, FindType(asm, "ForgeWindow"), transpiler, ref failures);
                patched += PatchTypeTree(harmony, FindType(asm, "StyleArts"), transpiler, ref failures);
                if (failures > 0)
                {
                    Log.Message("[RUML] Overkill string patch: " + failures + " methods could not be patched (sink patches still apply).");
                }

                Type artsBook = FindType(asm, "ArtsBook");
                if (artsBook != null)
                {
                    MethodInfo label = artsBook.GetMethod("Label", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static, null, new Type[] { typeof(int) }, null);
                    if (label != null)
                    {
                        harmony.Patch(label, postfix: new HarmonyMethod(typeof(OverkillStringPatcher), nameof(OverkillStringPatcher.LabelPostfix)));
                        patched++;
                    }
                    MethodInfo requirement = artsBook.GetMethod("Requirement", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                    if (requirement != null)
                    {
                        harmony.Patch(requirement, transpiler: new HarmonyMethod(transpiler));
                        patched++;
                    }
                }

                if (patched > 0)
                {
                    Log.Message("[RUML] Patched IsekaiOverkill hardcoded UI strings (" + patched + " methods).");
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[RUML] IsekaiOverkill string patch failed: " + ex.Message);
            }
        }

        private static int PatchSinkOverloads(Harmony harmony, Type owner, string methodName, int stringParamIndex)
        {
            int patched = 0;
            MethodInfo prefix = typeof(OverkillStringPatcher).GetMethod(nameof(OverkillStringPatcher.ArgsPrefix), BindingFlags.Public | BindingFlags.Static);
            foreach (MethodInfo m in owner.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
            {
                if (m.Name != methodName || m.IsAbstract || m.IsGenericMethodDefinition) continue;
                ParameterInfo[] ps = m.GetParameters();
                if (ps.Length <= stringParamIndex) continue;
                ParameterInfo sp = ps[stringParamIndex];
                if (sp.ParameterType != typeof(string) || sp.IsOut) continue;
                try
                {
                    harmony.Patch(m, prefix: new HarmonyMethod(prefix));
                    patched++;
                }
                catch (Exception) { }
            }
            return patched;
        }

        private static int PatchTypeTree(Harmony harmony, Type root, MethodInfo transpiler, ref int failures)
        {
            if (root == null || transpiler == null) return 0;
            int patched = 0;
            List<Type> targets = new List<Type>();
            CollectTypes(root, targets);
            foreach (Type tt in targets)
            {
                foreach (MethodInfo m in tt.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
                {
                    if (m.IsAbstract || m.IsGenericMethodDefinition) continue;
                    try
                    {
                        harmony.Patch(m, transpiler: new HarmonyMethod(transpiler));
                        patched++;
                    }
                    catch (Exception)
                    {
                        failures++;
                    }
                }
            }
            return patched;
        }

        private static void CollectTypes(Type type, List<Type> acc)
        {
            acc.Add(type);
            Type[] nested;
            try
            {
                nested = type.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic);
            }
            catch
            {
                return;
            }
            foreach (Type n in nested)
            {
                CollectTypes(n, acc);
            }
        }

        private static Type FindType(Assembly asm, string simpleName)
        {
            // Assembly.GetTypes() only returns top-level types; the draw classes
            // are nested (BodyTab.Artwork, ForgeWindow.Shelf, ...), so walk
            // nested types recursively.
            List<Type> roots;
            try
            {
                roots = asm.GetTypes().ToList();
            }
            catch (ReflectionTypeLoadException ex)
            {
                roots = ex.Types.Where(t => t != null).ToList();
            }
            foreach (Type root in roots)
            {
                Type found = FindNested(root, simpleName);
                if (found != null) return found;
            }
            return null;
        }

        private static Type FindNested(Type type, string simpleName)
        {
            if (type.Name == simpleName) return type;
            Type[] nested;
            try
            {
                nested = type.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic);
            }
            catch
            {
                return null;
            }
            foreach (Type n in nested)
            {
                Type found = FindNested(n, simpleName);
                if (found != null) return found;
            }
            return null;
        }
    }

    public static class OverkillStringPatcher
    {
        private static int isRussianCache = -1;

        static OverkillStringPatcher()
        {
            RUMLFolderManager.Changed += delegate { isRussianCache = -1; };
        }

        private static bool IsRussianTarget()
        {
            if (isRussianCache < 0)
            {
                string lang = RUMLFolderManager.GetTargetLanguageFolder();
                isRussianCache = string.Equals(lang, "Russian", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            }
            return isRussianCache == 1;
        }

        public static string Swap(string s)
        {
            if (s == null || !IsRussianTarget()) return s;
            return OverkillStrings.Dict.TryGetValue(s, out string ru) ? ru : s;
        }

        // ManaText.Label/DisplayLine prefix: the text parameter is named "s".
        public static void ManaTextPrefix(ref string s)
        {
            s = Swap(s);
        }

        // Generic sink prefix for Widgets.Label/ButtonText and TooltipHandler.TipRegion
        // string overloads: __args[1] is the text argument.
        public static void ArgsPrefix(object[] __args)
        {
            if (__args != null && __args.Length > 1 && __args[1] is string str)
            {
                __args[1] = Swap(str);
            }
        }

        public static void AffinityLabelPostfix(string key, ref string __result)
        {
            if (!IsRussianTarget() || string.IsNullOrEmpty(key)) return;
            try
            {
                LoadedLanguage lang = LanguageDatabase.activeLanguage;
                if (lang != null && lang.defInjections != null)
                {
                    foreach (DefInjectionPackage pkg in lang.defInjections)
                    {
                        if (pkg == null || pkg.defType == null || pkg.injections == null) continue;
                        if (pkg.defType.Name != "AffinityVariantDef") continue;
                        if (pkg.injections.TryGetValue(key + ".label", out DefInjectionPackage.DefInjection inj)
                            && !string.IsNullOrEmpty(inj.injection))
                        {
                            __result = inj.injection;
                            return;
                        }
                    }
                }
                Type avt = RUMLLanguageSanitizer.ResolveDefType("AffinityVariantDef");
                Def def = avt != null ? GenDefDatabase.GetDefSilentFail(avt, key, false) : null;
                if (def != null && !string.IsNullOrEmpty(def.label))
                {
                    __result = def.label;
                }
            }
            catch (Exception)
            {
            }
        }

        public static void LabelPostfix(ref string __result)
        {
            if (!IsRussianTarget() || string.IsNullOrEmpty(__result)) return;
            if (OverkillStrings.Dict.TryGetValue(__result, out string whole))
            {
                __result = whole;
                return;
            }
            // ArtsBook.Label composes "<Phase> <Band>" (e.g. "Awakening Iron") —
            // translate word by word via the single-word entries.
            string[] parts = __result.Split(' ');
            if (parts.Length == 2
                && OverkillStrings.Dict.TryGetValue(parts[0], out string p1)
                && OverkillStrings.Dict.TryGetValue(parts[1], out string p2))
            {
                __result = p1 + " " + p2;
            }
        }

        public static IEnumerable<CodeInstruction> SwapTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            List<CodeInstruction> list = instructions.ToList();
            MethodInfo swapMethod = AccessTools.Method(typeof(OverkillStringPatcher), nameof(Swap));
            List<CodeInstruction> result = new List<CodeInstruction>(list.Count);
            for (int i = 0; i < list.Count; i++)
            {
                CodeInstruction ci = list[i];
                if (ci.opcode == OpCodes.Ldstr && ci.operand is string str && OverkillStrings.Dict.ContainsKey(str))
                {
                    result.Add(new CodeInstruction(OpCodes.Ldstr, str));
                    result.Add(new CodeInstruction(OpCodes.Call, swapMethod));
                }
                else
                {
                    result.Add(ci);
                }
            }
            return result;
        }
    }
}
