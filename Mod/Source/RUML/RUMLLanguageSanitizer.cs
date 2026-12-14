// RimWorld Version: 1.7 | Target Framework: net10.0 (WaylithClr)
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml;
using RimWorld;
using Verse;

namespace RUML
{
    public static class RUMLLanguageSanitizer
    {
        private static readonly Regex StageIndexRegex = new Regex(@"^([^.]+)\.stages\.([0-9]+)\.(.+)$", RegexOptions.Compiled);

        /// <summary>
        /// Scans active language DefInjections, locates numeric stage keys (e.g., .stages.0.label),
        /// resolves canonical stage labels from DefDatabase<HediffDef>, and injects canonical named keys.
        /// </summary>
        public static int SanitizeAndAlias(LoadedLanguage lang)
        {
            if (lang == null || lang.defInjections == null) return 0;

            int totalAliased = 0;

            try
            {
                for (int pIdx = 0; pIdx < lang.defInjections.Count; pIdx++)
                {
                    DefInjectionPackage pkg = lang.defInjections[pIdx];
                    if (pkg == null || pkg.injections == null) continue;
                    bool isHediff = pkg.defType == typeof(HediffDef);
                    bool isThought = pkg.defType == typeof(ThoughtDef);
                    if (!isHediff && !isThought) continue;

                    List<KeyValuePair<string, DefInjectionPackage.DefInjection>> numericEntries = 
                        new List<KeyValuePair<string, DefInjectionPackage.DefInjection>>();

                    foreach (var kv in pkg.injections)
                    {
                        if (kv.Key != null && kv.Key.Contains(".stages.") && StageIndexRegex.IsMatch(kv.Key))
                        {
                            numericEntries.Add(kv);
                        }
                    }

                    for (int i = 0; i < numericEntries.Count; i++)
                    {
                        var entry = numericEntries[i];
                        Match match = StageIndexRegex.Match(entry.Key);
                        if (!match.Success) continue;

                        string defName = match.Groups[1].Value;
                        int stageIndex;
                        if (!int.TryParse(match.Groups[2].Value, out stageIndex)) continue;
                        string fieldName = match.Groups[3].Value;

                        string stageLabel = null;
                        Def stageDef = isHediff
                            ? (Def)DefDatabase<HediffDef>.GetNamedSilentFail(defName)
                            : (Def)DefDatabase<ThoughtDef>.GetNamedSilentFail(defName);
                        System.Collections.IList stageList = stageDef != null ? GetStagesList(stageDef) : null;
                        if (stageList != null && stageIndex >= 0 && stageIndex < stageList.Count)
                        {
                            object stage = stageList[stageIndex];
                            if (stage != null) stageLabel = GetStringFieldValue(stage, "label");
                        }

                        if (string.IsNullOrEmpty(stageLabel)) continue;

                        string sanitizedLabel = SanitizeLabel(stageLabel);
                        if (string.IsNullOrEmpty(sanitizedLabel)) continue;

                        string canonicalKey = defName + ".stages." + sanitizedLabel + "." + fieldName;

                        DefInjectionPackage.DefInjection existing;
                        bool needsInjection = false;

                        if (!pkg.injections.TryGetValue(canonicalKey, out existing))
                        {
                            needsInjection = true;
                        }
                        else if (existing == null || existing.isPlaceholder || string.IsNullOrEmpty(existing.injection) || existing.injection == "TODO")
                        {
                            needsInjection = true;
                        }

                        if (needsInjection)
                        {
                            DefInjectionPackage.DefInjection srcInj = entry.Value;
                            if (srcInj != null && !srcInj.isPlaceholder && !string.IsNullOrEmpty(srcInj.injection))
                            {
                                DefInjectionPackage.DefInjection newInj = new DefInjectionPackage.DefInjection();
                                newInj.path = canonicalKey;
                                newInj.normalizedPath = canonicalKey;
                                newInj.suggestedPath = canonicalKey;
                                newInj.injection = srcInj.injection;
                                newInj.fileSource = srcInj.fileSource;
                                newInj.isPlaceholder = false;
                                newInj.injected = false;

                                pkg.injections[canonicalKey] = newInj;
                                totalAliased++;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[RUML] Error during runtime stage aliasing: " + ex);
            }

            if (totalAliased > 0)
            {
                Log.Message("[RUML] Automatically mapped and injected " + totalAliased + " canonical Hediff stage keys from numeric indices.");
            }

            return totalAliased;
        }

        /// <summary>
        /// Directly injects Def field values (labels, descriptions, stages, custom fields) into in-memory Def instances.
        /// Resolves issues where RimWorld's internal SetDefFieldAtPath fails on custom stage keys or modded def types.
        /// </summary>
        public static int ApplyDirectInjections(LoadedLanguage lang)
        {
            int totalInjected = 0;

            // 1. Process all in-memory DefInjectionPackages in active language
            if (lang != null && lang.defInjections != null)
            {
                for (int pIdx = 0; pIdx < lang.defInjections.Count; pIdx++)
                {
                    try
                    {
                        DefInjectionPackage pkg = lang.defInjections[pIdx];
                        if (pkg == null || pkg.defType == null || pkg.injections == null) continue;

                        // Snapshot entries to avoid InvalidOperationException if collections are modified
                        List<KeyValuePair<string, DefInjectionPackage.DefInjection>> entries =
                            new List<KeyValuePair<string, DefInjectionPackage.DefInjection>>(pkg.injections);

                        for (int e = 0; e < entries.Count; e++)
                        {
                            string key = entries[e].Key;
                            DefInjectionPackage.DefInjection inj = entries[e].Value;
                            if (string.IsNullOrEmpty(key) || inj == null || inj.isPlaceholder || string.IsNullOrEmpty(inj.injection) || string.Equals(inj.injection, "TODO", StringComparison.OrdinalIgnoreCase))
                            {
                                continue;
                            }

                            if (ApplySingleInjection(pkg.defType, key, inj.injection, lang, false))
                            {
                                totalInjected++;
                            }
                        }
                    }
                    catch (Exception pex)
                    {
                        Log.Warning("[RUML] Error processing defInjection package: " + pex);
                    }
                }
            }

            // 2. Scan active external RUML translation XML files on disk as an authoritative fallback
            try
            {
                string extDir = RUMLFolderManager.GetExternalTranslationsDir();
                if (Directory.Exists(extDir))
                {
                    List<InstalledModItem> installed = RUMLFolderManager.GetAllInstalledMods();
                    RUMLSettings settings = RUMLFolderManager.CurrentSettings;

                    for (int i = 0; i < installed.Count; i++)
                    {
                        InstalledModItem item = installed[i];
                        if (settings != null && !settings.IsModEnabled(item.ModFolder)) continue;

                        string author = settings != null ? settings.GetSelectedAuthor(item.ModFolder) : null;
                        if (string.IsNullOrEmpty(author) && item.Authors != null && item.Authors.Count > 0)
                        {
                            author = item.Authors[0];
                        }
                        if (string.IsNullOrEmpty(author)) continue;

                        string targetLang = RUMLFolderManager.GetTargetLanguageFolder();
                        string langDir = Path.Combine(Path.Combine(Path.Combine(Path.Combine(extDir, item.ModFolder), author), "Languages"), targetLang);
                        if (!Directory.Exists(langDir)) continue;

                        // 2a. Process DefInjected
                        string defInjPath = Path.Combine(langDir, "DefInjected");
                        if (Directory.Exists(defInjPath))
                        {
                            string[] typeDirs = Directory.GetDirectories(defInjPath);
                            for (int t = 0; t < typeDirs.Length; t++)
                            {
                                string typeDir = typeDirs[t];
                                string typeName = Path.GetFileName(typeDir);
                                Type defType = ResolveDefType(typeName);
                                if (defType == null) continue;

                                string[] xmlFiles = Directory.GetFiles(typeDir, "*.xml", SearchOption.AllDirectories);
                                for (int f = 0; f < xmlFiles.Length; f++)
                                {
                                    try
                                    {
                                        XmlDocument doc = new XmlDocument();
                                        doc.Load(xmlFiles[f]);
                                        if (doc.DocumentElement == null) continue;

                                        foreach (XmlNode node in doc.DocumentElement.ChildNodes)
                                        {
                                            if (node.NodeType != XmlNodeType.Element) continue;
                                            string key = node.Name;
                                            string val = node.InnerText;
                                            if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(val) || val.Trim() == "TODO") continue;

                                            val = val.Trim();
                                            if (ApplySingleInjection(defType, key, val, lang, true))
                                            {
                                                totalInjected++;
                                            }
                                        }
                                    }
                                    catch (Exception fex)
                                    {
                                        Log.Warning("[RUML] Error parsing translation XML " + xmlFiles[f] + ": " + fex.Message);
                                    }
                                }
                            }
                        }

                        // 2b. Process Keyed strings
                        string keyedDir = Path.Combine(langDir, "Keyed");
                        if (Directory.Exists(keyedDir) && lang != null && lang.keyedReplacements != null)
                        {
                            string[] keyedFiles = Directory.GetFiles(keyedDir, "*.xml", SearchOption.AllDirectories);
                            for (int f = 0; f < keyedFiles.Length; f++)
                            {
                                try
                                {
                                    XmlDocument kDoc = new XmlDocument();
                                    kDoc.Load(keyedFiles[f]);
                                    if (kDoc.DocumentElement == null) continue;

                                    foreach (XmlNode node in kDoc.DocumentElement.ChildNodes)
                                    {
                                        if (node.NodeType != XmlNodeType.Element) continue;
                                        string kKey = node.Name;
                                        string kVal = node.InnerText;
                                        if (string.IsNullOrEmpty(kKey) || string.IsNullOrEmpty(kVal) || kVal.Trim() == "TODO") continue;

                                        LoadedLanguage.KeyedReplacement kr = new LoadedLanguage.KeyedReplacement();
                                        kr.key = kKey;
                                        kr.value = kVal.Trim();
                                        kr.fileSource = Path.GetFileName(keyedFiles[f]);
                                        kr.fileSourceFullPath = keyedFiles[f];
                                        kr.isPlaceholder = false;
                                        lang.keyedReplacements[kKey] = kr;
                                    }
                                }
                                catch (Exception kex)
                                {
                                    Log.Warning("[RUML] Error parsing Keyed translation XML " + keyedFiles[f] + ": " + kex.Message);
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception dex)
            {
                Log.Warning("[RUML] Error scanning external translation files: " + dex);
            }

            if (totalInjected > 0)
            {
                Log.Message("[RUML] Directly applied " + totalInjected + " translation injections into live Defs.");
            }

            return totalInjected;
        }

        public static Type ResolveDefType(string typeName)
        {
            if (string.IsNullOrEmpty(typeName)) return null;

            try
            {
                Type t = typeof(Def).Assembly.GetType("Verse." + typeName);
                if (t != null && typeof(Def).IsAssignableFrom(t)) return t;

                t = typeof(Def).Assembly.GetType("RimWorld." + typeName);
                if (t != null && typeof(Def).IsAssignableFrom(t)) return t;

                t = GenTypes.GetTypeInAnyAssembly(typeName);
                if (t != null && typeof(Def).IsAssignableFrom(t)) return t;

                foreach (Type sub in typeof(Def).AllSubclassesNonAbstract())
                {
                    if (string.Equals(sub.Name, typeName, StringComparison.OrdinalIgnoreCase))
                    {
                        return sub;
                    }
                }
            }
            catch (Exception rex)
            {
                Log.Warning("[RUML] Failed to resolve def type '" + typeName + "': " + rex.Message);
            }

            return null;
        }

        public static bool ApplySingleInjection(Type defType, string key, string val, LoadedLanguage lang, bool registerInPackage)
        {
            if (defType == null || string.IsNullOrEmpty(key) || string.IsNullOrEmpty(val)) return false;

            int dotIdx = key.IndexOf('.');
            if (dotIdx <= 0) return false;

            string defName = key.Substring(0, dotIdx);
            string fieldPath = key.Substring(dotIdx + 1);

            Def targetDef = GenDefDatabase.GetDefSilentFail(defType, defName, false);
            if (targetDef == null) return false;

            bool applied = false;

            // 1. Handle stages (HediffDef, ThoughtDef)
            if (fieldPath.StartsWith("stages."))
            {
                string stageSub = fieldPath.Substring(7);
                int lastDot = stageSub.LastIndexOf('.');
                if (lastDot > 0)
                {
                    string stageIdent = stageSub.Substring(0, lastDot);
                    string stageField = stageSub.Substring(lastDot + 1);

                    // Unified stage handling for HediffDef/ThoughtDef (phase 6). Differences
                    // vs the old duplicated blocks: ThoughtStage.description now goes through
                    // the same reflection path (equivalent), and cachedLabelCap is reset for
                    // both stage types (previously only ThoughtStage was reset).
                    System.Collections.IList stagesList = GetStagesList(targetDef);
                    if (stagesList != null)
                    {
                        object matchedStage = null;
                        int matchedIndex = -1;
                        int sIdx;
                        if (int.TryParse(stageIdent, out sIdx) && sIdx >= 0 && sIdx < stagesList.Count)
                        {
                            matchedStage = stagesList[sIdx];
                            matchedIndex = sIdx;
                        }
                        else
                        {
                            for (int i = 0; i < stagesList.Count; i++)
                            {
                                object st = stagesList[i];
                                if (st == null) continue;
                                string stLabel = GetStringFieldValue(st, "label");
                                string stUntrans = GetStringFieldValue(st, "untranslatedLabel");
                                string raw = !string.IsNullOrEmpty(stUntrans) ? stUntrans : stLabel;
                                string sLabel = SanitizeLabel(raw);
                                if (string.Equals(sLabel, stageIdent, StringComparison.OrdinalIgnoreCase) ||
                                    string.Equals(stLabel, stageIdent, StringComparison.OrdinalIgnoreCase) ||
                                    string.Equals(stUntrans, stageIdent, StringComparison.OrdinalIgnoreCase))
                                {
                                    matchedStage = st;
                                    matchedIndex = i;
                                    break;
                                }
                            }
                        }

                        if (matchedStage != null)
                        {
                            if (stageField == "label")
                            {
                                if (string.IsNullOrEmpty(GetStringFieldValue(matchedStage, "untranslatedLabel")))
                                {
                                    SetStringFieldValue(matchedStage, "untranslatedLabel", GetStringFieldValue(matchedStage, "label"));
                                }
                                SetStringFieldValue(matchedStage, "label", val);
                                ResetCachedLabelCap(matchedStage);
                                applied = true;
                            }
                            else
                            {
                                FieldInfo fi = GetFieldRecursive(matchedStage.GetType(), stageField);
                                if (fi != null && fi.FieldType == typeof(string))
                                {
                                    fi.SetValue(matchedStage, val);
                                    applied = true;
                                }
                            }

                            if (registerInPackage)
                            {
                                string stageLabelForKey = GetStringFieldValue(matchedStage, "untranslatedLabel") ?? GetStringFieldValue(matchedStage, "label");
                                EnsurePackageRegistration(lang, defType, defName, matchedIndex, stageLabelForKey, stageField, val);
                            }
                        }
                    }
                }
            }
            else
            {
                // 2. Direct field on Def (label, description, endMessage, letterText, etc.)
                FieldInfo fi = GetFieldRecursive(targetDef.GetType(), fieldPath);
                if (fi != null && fi.FieldType == typeof(string))
                {
                    fi.SetValue(targetDef, val);
                    if (fieldPath == "label")
                    {
                        ResetCachedLabelCap(targetDef);
                    }
                    applied = true;
                }
                else if (fieldPath.Contains("."))
                {
                    applied = SetNestedValue(targetDef, fieldPath.Split('.'), 0, val);
                }

                if (registerInPackage)
                {
                    EnsurePackageRegistrationDirect(lang, defType, key, val);
                }
            }

            return applied;
        }

        private static bool SetNestedValue(object obj, string[] parts, int index, string val)
        {
            if (obj == null || index >= parts.Length) return false;
            string part = parts[index];
            if (index == parts.Length - 1)
            {
                FieldInfo fi = GetFieldRecursive(obj.GetType(), part);
                if (fi != null && fi.FieldType == typeof(string))
                {
                    fi.SetValue(obj, val);
                    Tool t = obj as Tool;
                    if (t != null)
                    {
                        if (string.IsNullOrEmpty(t.untranslatedLabel))
                        {
                            t.untranslatedLabel = t.label;
                        }
                        ResetCachedLabelCap(t);
                    }
                    return true;
                }
                return false;
            }

            // 1. If obj is IList (e.g. List<HediffCompProperties>, List<Tool>, List<VerbProperties>)
            System.Collections.IList list = obj as System.Collections.IList;
            if (list != null)
            {
                int listIdx;
                if (int.TryParse(part, out listIdx))
                {
                    if (listIdx >= 0 && listIdx < list.Count)
                    {
                        return SetNestedValue(list[listIdx], parts, index + 1, val);
                    }
                    return false;
                }

                for (int i = 0; i < list.Count; i++)
                {
                    object elem = list[i];
                    if (elem == null) continue;
                    Type eType = elem.GetType();
                    if (string.Equals(eType.Name, part, StringComparison.OrdinalIgnoreCase))
                    {
                        if (SetNestedValue(elem, parts, index + 1, val)) return true;
                    }

                    FieldInfo compClassFi = GetFieldRecursive(eType, "compClass");
                    if (compClassFi != null)
                    {
                        Type cClass = compClassFi.GetValue(elem) as Type;
                        if (cClass != null && string.Equals(cClass.Name, part, StringComparison.OrdinalIgnoreCase))
                        {
                            if (SetNestedValue(elem, parts, index + 1, val)) return true;
                        }
                    }

                    Tool tool = elem as Tool;
                    if (tool != null)
                    {
                        if (string.Equals(tool.id, part, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(tool.label, part, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(tool.untranslatedLabel, part, StringComparison.OrdinalIgnoreCase))
                        {
                            if (SetNestedValue(tool, parts, index + 1, val)) return true;
                        }
                    }
                }
                return false;
            }

            // 2. Direct field on object
            FieldInfo nextFi = GetFieldRecursive(obj.GetType(), part);
            if (nextFi != null)
            {
                object nextObj = nextFi.GetValue(obj);
                return SetNestedValue(nextObj, parts, index + 1, val);
            }
            return false;
        }

        private static void EnsurePackageRegistration(LoadedLanguage lang, Type defType, string defName, int stageIndex, string stageLabel, string fieldName, string val)
        {
            if (lang == null || lang.defInjections == null || defType == null) return;

            DefInjectionPackage pkg = null;
            for (int i = 0; i < lang.defInjections.Count; i++)
            {
                if (lang.defInjections[i] != null && lang.defInjections[i].defType == defType)
                {
                    pkg = lang.defInjections[i];
                    break;
                }
            }
            if (pkg == null)
            {
                pkg = new DefInjectionPackage(defType);
                lang.defInjections.Add(pkg);
            }

            if (pkg.injections == null) return;

            // Numeric key
            if (stageIndex >= 0)
            {
                string numKey = defName + ".stages." + stageIndex + "." + fieldName;
                DefInjectionPackage.DefInjection inj;
                if (!pkg.injections.TryGetValue(numKey, out inj) || inj == null || string.IsNullOrEmpty(inj.injection))
                {
                    inj = new DefInjectionPackage.DefInjection();
                    inj.path = numKey;
                    inj.normalizedPath = numKey;
                    inj.suggestedPath = numKey;
                    inj.injection = val;
                    inj.isPlaceholder = false;
                    inj.injected = true;
                    pkg.injections[numKey] = inj;
                }
            }

            // Named key
            if (!string.IsNullOrEmpty(stageLabel))
            {
                string sanitized = SanitizeLabel(stageLabel);
                if (!string.IsNullOrEmpty(sanitized))
                {
                    string nameKey = defName + ".stages." + sanitized + "." + fieldName;
                    DefInjectionPackage.DefInjection inj;
                    if (!pkg.injections.TryGetValue(nameKey, out inj) || inj == null || string.IsNullOrEmpty(inj.injection))
                    {
                        inj = new DefInjectionPackage.DefInjection();
                        inj.path = nameKey;
                        inj.normalizedPath = nameKey;
                        inj.suggestedPath = nameKey;
                        inj.injection = val;
                        inj.isPlaceholder = false;
                        inj.injected = true;
                        pkg.injections[nameKey] = inj;
                    }
                }
            }
        }

        private static void EnsurePackageRegistrationDirect(LoadedLanguage lang, Type defType, string key, string val)
        {
            if (lang == null || lang.defInjections == null || defType == null || string.IsNullOrEmpty(key)) return;

            DefInjectionPackage pkg = null;
            for (int i = 0; i < lang.defInjections.Count; i++)
            {
                if (lang.defInjections[i] != null && lang.defInjections[i].defType == defType)
                {
                    pkg = lang.defInjections[i];
                    break;
                }
            }
            if (pkg == null)
            {
                pkg = new DefInjectionPackage(defType);
                lang.defInjections.Add(pkg);
            }

            if (pkg.injections == null) return;

            DefInjectionPackage.DefInjection inj;
            if (!pkg.injections.TryGetValue(key, out inj) || inj == null || string.IsNullOrEmpty(inj.injection))
            {
                inj = new DefInjectionPackage.DefInjection();
                inj.path = key;
                inj.normalizedPath = key;
                inj.suggestedPath = key;
                inj.injection = val;
                inj.isPlaceholder = false;
                inj.injected = true;
                pkg.injections[key] = inj;
            }
        }

        // Phase 6: shared stage helpers. HediffDef/ThoughtDef stage lists both behave as
        // IList of objects with label/untranslatedLabel string fields.
        private static System.Collections.IList GetStagesList(Def def)
        {
            HediffDef hd = def as HediffDef;
            if (hd != null) return hd.stages;
            ThoughtDef td = def as ThoughtDef;
            if (td != null) return td.stages;
            return null;
        }

        private static string GetStringFieldValue(object obj, string fieldName)
        {
            if (obj == null) return null;
            FieldInfo fi = GetFieldRecursive(obj.GetType(), fieldName);
            return fi != null && fi.FieldType == typeof(string) ? (string)fi.GetValue(obj) : null;
        }

        private static void SetStringFieldValue(object obj, string fieldName, string val)
        {
            if (obj == null) return;
            FieldInfo fi = GetFieldRecursive(obj.GetType(), fieldName);
            if (fi != null && fi.FieldType == typeof(string)) fi.SetValue(obj, val);
        }

        private static void ResetCachedLabelCap(object obj)
        {
            if (obj == null) return;
            FieldInfo capFi = GetFieldRecursive(obj.GetType(), "cachedLabelCap");
            if (capFi == null) return;
            object defaultValue = capFi.FieldType.IsValueType ? Activator.CreateInstance(capFi.FieldType) : null;
            capFi.SetValue(obj, defaultValue);
        }

        public static FieldInfo GetFieldRecursive(Type t, string name)
        {
            Type curr = t;
            while (curr != null && curr != typeof(object))
            {
                FieldInfo fi = curr.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                if (fi != null) return fi;
                curr = curr.BaseType;
            }
            return null;
        }

        public static string SanitizeLabel(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string s = Regex.Replace(raw.Trim(), @"[^a-zA-Z0-9_]", "_");
            return s.Trim('_');
        }
    }

    [StaticConstructorOnStartup]
    public static class RUMLStartup
    {
        static RUMLStartup()
        {
            try
            {
                if (LanguageDatabase.activeLanguage != null)
                {
                    RUMLLanguageSanitizer.SanitizeAndAlias(LanguageDatabase.activeLanguage);
                    RUMLLanguageSanitizer.ApplyDirectInjections(LanguageDatabase.activeLanguage);
                    LanguageDatabase.activeLanguage.InjectIntoData_AfterImpliedDefs();
                    GenLabel.ClearCache();
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[RUML] Startup sanitizer encountered an issue: " + ex);
            }
        }
    }
}
