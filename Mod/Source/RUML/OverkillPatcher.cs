using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Verse;

namespace RUML
{
    // MANA ODYSSEY: MARTIAL ARTS UNLIMITED (IsekaiOverkill) draws part of its
    // weapon/body card with hardcoded English string literals in code — those
    // bypass the language system entirely (auditor can't see them, packs can't
    // translate them). This patcher swaps those literals at runtime via a
    // Harmony transpiler, only when the target language is Russian.
    // Invoked reflectively from RUMLMod (Harmony types must not be touched
    // when the Harmony assembly is absent).
    public static class OverkillPatcher
    {
        public static void TryApply()
        {
            try
            {
                Assembly asm = AppDomain.CurrentDomain.GetAssemblies()
                    .FirstOrDefault(a => a.GetName().Name == "IsekaiOverkill");
                if (asm == null) return;

                Harmony harmony = new Harmony("ruml.stringpatch.overkill");
                int patched = 0;

                // The draw methods (Overview/Traits/CombatStats/Refinement) live on
                // BodyTab itself; its nested Artwork class only holds textures.
                // Patch BodyTab and all of its nested types (incl. Harmony patch
                // classes nested inside) — the transpiler only swaps dictionary
                // literals and is a no-op everywhere else.
                Type bodyTab = FindType(asm, "BodyTab");
                if (bodyTab != null)
                {
                    MethodInfo transpiler = typeof(OverkillStringPatcher).GetMethod(nameof(OverkillStringPatcher.SwapTranspiler), BindingFlags.Public | BindingFlags.Static);
                    List<Type> targets = new List<Type> { bodyTab };
                    targets.AddRange(bodyTab.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic));
                    int failures = 0;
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
                    Log.Message("[RUML] Overkill patch: BodyTab+Nested types scanned, " + patched + " methods patched, " + failures + " failures.");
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
                        MethodInfo transpiler = typeof(OverkillStringPatcher).GetMethod(nameof(OverkillStringPatcher.SwapTranspiler), BindingFlags.Public | BindingFlags.Static);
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

        private static Type FindType(Assembly asm, string simpleName)
        {
            // Assembly.GetTypes() only returns top-level types; Artwork is a private
            // nested class (BodyTab.Artwork), so walk nested types recursively.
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
        private static bool IsRussianTarget()
        {
            string lang = RUMLFolderManager.GetTargetLanguageFolder();
            return string.Equals(lang, "Russian", StringComparison.OrdinalIgnoreCase);
        }

        public static string Swap(string s)
        {
            if (s == null || !IsRussianTarget()) return s;
            return OverkillStrings.Dict.TryGetValue(s, out string ru) ? ru : s;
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
