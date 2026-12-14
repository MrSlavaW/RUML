// RimWorld Version: 1.7 | Target Framework: net10.0 (WaylithClr)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using RimWorld;
using Verse;

namespace RUML
{
    public class ModAuditReport
    {
        public string ModName;
        public string PackageId;
        public bool IsRUMLMod;

        // Def breakdown
        public int TotalDefLabels;
        public int TranslatedDefLabels;

        public int TotalDefDescriptions;
        public int TranslatedDefDescriptions;

        public int TotalDefOther;
        public int TranslatedDefOther;

        // Def summary
        public int TotalDefs;
        public int TranslatedDefs;
        public int MissingDefs;

        // Keyed breakdown
        public int TotalKeyed;
        public int TranslatedKeyed;
        public int MissingKeyed;

        // Overall summary
        public int TotalItems;
        public int TranslatedItems;
        public int MissingItems;
        public float Percent;

        // Categorized missing lists
        public List<string> MissingDefLabels = new List<string>();
        public List<string> MissingDefDescriptions = new List<string>();
        public List<string> MissingDefOther = new List<string>();
        public List<string> MissingKeyedList = new List<string>();

        // Unified list for backward-compatibility and export
        public List<string> MissingList = new List<string>();

        // Structured missing items for XML template export
        public List<MissingDefItem> DetailedMissingDefs = new List<MissingDefItem>();
        public List<MissingKeyedItem> DetailedMissingKeyed = new List<MissingKeyedItem>();
    }

    public class MissingDefItem
    {
        public string DefType;
        public string SuggestedPath;
        public string EnglishValue;
    }

    public class MissingKeyedItem
    {
        public string Key;
        public string EnglishValue;
        public string FileSource;
    }

    public static class RUMLAuditor
    {
        // Def types skipped by the auditor: no player-facing translatable fields.
        // (Exact type names; previously substring matching on type names, phase 4.
        // Anything missed here is still gated by translationAllowed in the callback.)
        private static readonly HashSet<string> ExcludedDefTypeNames = new HashSet<string>
        {
            "FleckDef", "EffecterDef", "SubEffecterDef", "ModDef", "TMMSettingDef",
            "SettingsMenuDef", "ModOptionCategoryDef", "ToolCapacityDef", "WorkGiverDef",
            "ThinkTreeDef", "DutyDef", "ShaderTypeDef", "SoundDef",
            "PawnRenderTreeDef", "PawnRenderNode"
        };

        private static readonly Regex StageNumericRegex = new Regex(@"^([^.]+)\.stages\.([0-9]+)\.(.+)$", RegexOptions.Compiled);
        private static readonly Regex StageNamedRegex = new Regex(@"^([^.]+)\.stages\.([a-zA-Z_][a-zA-Z0-9_]*)\.(.+)$", RegexOptions.Compiled);

        private static bool CheckDefInjectionTranslated(Type defType, Def currentDef, string suggestedPath, string normalizedPath)
        {
            if (LanguageDatabase.activeLanguage == null || LanguageDatabase.activeLanguage.defInjections == null)
            {
                return false;
            }

            for (int pIdx = 0; pIdx < LanguageDatabase.activeLanguage.defInjections.Count; pIdx++)
            {
                var pkg = LanguageDatabase.activeLanguage.defInjections[pIdx];
                if (pkg == null || pkg.defType == null || !string.Equals(pkg.defType.Name, defType.Name, StringComparison.OrdinalIgnoreCase) || pkg.injections == null)
                {
                    continue;
                }

                DefInjectionPackage.DefInjection inj;
                if ((suggestedPath != null && pkg.injections.TryGetValue(suggestedPath, out inj)) ||
                    (!string.IsNullOrEmpty(normalizedPath) && pkg.injections.TryGetValue(normalizedPath, out inj)))
                {
                    if (inj != null && !inj.isPlaceholder && !string.Equals(inj.injection, "TODO", StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }

                if (suggestedPath != null && suggestedPath.Contains(".stages."))
                {
                    Match mNum = StageNumericRegex.Match(suggestedPath);
                    if (mNum.Success)
                    {
                        string dName = mNum.Groups[1].Value;
                        int sIdx;
                        if (int.TryParse(mNum.Groups[2].Value, out sIdx))
                        {
                            string fName = mNum.Groups[3].Value;
                            HediffDef hd = currentDef as HediffDef;
                            if (hd != null && hd.stages != null && sIdx >= 0 && sIdx < hd.stages.Count)
                            {
                                var st = hd.stages[sIdx];
                                if (st != null)
                                {
                                    string raw = !string.IsNullOrEmpty(st.untranslatedLabel) ? st.untranslatedLabel : st.label;
                                    string sLabel = RUMLLanguageSanitizer.SanitizeLabel(raw);
                                    if (!string.IsNullOrEmpty(sLabel))
                                    {
                                        string altKey = dName + ".stages." + sLabel + "." + fName;
                                        if (pkg.injections.TryGetValue(altKey, out inj))
                                        {
                                            if (inj != null && !inj.isPlaceholder && !string.Equals(inj.injection, "TODO", StringComparison.OrdinalIgnoreCase))
                                            {
                                                return true;
                                            }
                                        }
                                    }
                                }
                            }
                            ThoughtDef td = currentDef as ThoughtDef;
                            if (td != null && td.stages != null && sIdx >= 0 && sIdx < td.stages.Count)
                            {
                                var st = td.stages[sIdx];
                                if (st != null)
                                {
                                    string raw = !string.IsNullOrEmpty(st.untranslatedLabel) ? st.untranslatedLabel : st.label;
                                    string sLabel = RUMLLanguageSanitizer.SanitizeLabel(raw);
                                    if (!string.IsNullOrEmpty(sLabel))
                                    {
                                        string altKey = dName + ".stages." + sLabel + "." + fName;
                                        if (pkg.injections.TryGetValue(altKey, out inj))
                                        {
                                            if (inj != null && !inj.isPlaceholder && !string.Equals(inj.injection, "TODO", StringComparison.OrdinalIgnoreCase))
                                            {
                                                return true;
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                    else
                    {
                        Match mNamed = StageNamedRegex.Match(suggestedPath);
                        if (mNamed.Success)
                        {
                            string dName = mNamed.Groups[1].Value;
                            string sLabel = mNamed.Groups[2].Value;
                            string fName = mNamed.Groups[3].Value;

                            HediffDef hd = currentDef as HediffDef;
                            if (hd != null && hd.stages != null)
                            {
                                for (int i = 0; i < hd.stages.Count; i++)
                                {
                                    var st = hd.stages[i];
                                    if (st != null)
                                    {
                                        bool labelMatches = (!string.IsNullOrEmpty(st.untranslatedLabel) && RUMLLanguageSanitizer.SanitizeLabel(st.untranslatedLabel).Equals(sLabel, StringComparison.OrdinalIgnoreCase)) ||
                                                            (!string.IsNullOrEmpty(st.label) && RUMLLanguageSanitizer.SanitizeLabel(st.label).Equals(sLabel, StringComparison.OrdinalIgnoreCase));
                                        if (labelMatches)
                                        {
                                            string altKey = dName + ".stages." + i + "." + fName;
                                            if (pkg.injections.TryGetValue(altKey, out inj))
                                            {
                                                if (inj != null && !inj.isPlaceholder && !string.Equals(inj.injection, "TODO", StringComparison.OrdinalIgnoreCase))
                                                {
                                                    return true;
                                                }
                                            }
                                            break;
                                        }
                                    }
                                }
                            }
                            ThoughtDef td = currentDef as ThoughtDef;
                            if (td != null && td.stages != null)
                            {
                                for (int i = 0; i < td.stages.Count; i++)
                                {
                                    var st = td.stages[i];
                                    if (st != null)
                                    {
                                        bool labelMatches = (!string.IsNullOrEmpty(st.untranslatedLabel) && RUMLLanguageSanitizer.SanitizeLabel(st.untranslatedLabel).Equals(sLabel, StringComparison.OrdinalIgnoreCase)) ||
                                                            (!string.IsNullOrEmpty(st.label) && RUMLLanguageSanitizer.SanitizeLabel(st.label).Equals(sLabel, StringComparison.OrdinalIgnoreCase));
                                        if (labelMatches)
                                        {
                                            string altKey = dName + ".stages." + i + "." + fName;
                                            if (pkg.injections.TryGetValue(altKey, out inj))
                                            {
                                                if (inj != null && !inj.isPlaceholder && !string.Equals(inj.injection, "TODO", StringComparison.OrdinalIgnoreCase))
                                                {
                                                    return true;
                                                }
                                            }
                                            break;
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }

            return false;
        }

        public static List<ModAuditReport> RunAudit(HashSet<string> targetPackageIds = null, HashSet<string> rumlKnownPackageIds = null)
        {
            List<ModAuditReport> reports = new List<ModAuditReport>();

            // NOTE (phase 4): the audit is read-only. It must not force sanitizer injections
            // into live defs (that happens at startup / on language reload via RUMLStartup);
            // measuring must not mutate the measured state.

            // Ensure English default language data is loaded so all mods' English keyed strings exist in memory
            if (LanguageDatabase.defaultLanguage != null)
            {
                try
                {
                    LanguageDatabase.defaultLanguage.LoadData();
                }
                catch (Exception ex)
                {
                    Log.Warning("[RUML] Failed to load default language data for audit: " + ex.Message);
                }
            }

            string targetLang = RUMLFolderManager.GetTargetLanguageFolder();
            bool isRussianTarget = targetLang.Equals("Russian", StringComparison.OrdinalIgnoreCase);

            // Reports keyed by owning pack, created upfront for targeted mods only.
            // Phase 4: defs are audited in ONE pass over def types (previously
            // all def types were re-scanned for every single mod).
            Dictionary<ModContentPack, ModAuditReport> reportsByPack = new Dictionary<ModContentPack, ModAuditReport>();
            Dictionary<ModContentPack, List<string>> keyedFolderPrefixes = new Dictionary<ModContentPack, List<string>>();
            foreach (ModContentPack mod in LoadedModManager.RunningMods)
            {
                string pid = mod.PackageIdPlayerFacing;
                if (string.IsNullOrEmpty(pid)) continue;
                if (targetPackageIds != null && targetPackageIds.Count > 0 && !targetPackageIds.Contains(pid)) continue;

                ModAuditReport rep = new ModAuditReport();
                rep.ModName = RUMLMod.GetModDisplayName(mod);
                rep.PackageId = pid;
                rep.IsRUMLMod = rumlKnownPackageIds != null && rumlKnownPackageIds.Contains(pid);
                reportsByPack[mod] = rep;
                reports.Add(rep);
                keyedFolderPrefixes[mod] = BuildFolderPrefixes(mod);
            }

            // -------------------------------------------------------------
            // 1. AUDIT DEFS (Labels, Descriptions, and Nested Fields)
            // -------------------------------------------------------------
            foreach (Type defType in GenDefDatabase.AllDefTypesWithDatabases())
            {
                if (ExcludedDefTypeNames.Contains(defType.Name)) continue;
                try
                {
                    DefInjectionUtility.ForEachPossibleDefInjection(defType, delegate(
                            string suggestedPath,
                            string normalizedPath,
                            bool isCollection,
                            string currentValue,
                            IEnumerable<string> currentValueCollection,
                            bool translationAllowed,
                            bool fullListTranslationAllowed,
                            System.Reflection.FieldInfo fieldInfo,
                            Def currentDef)
                        {
                            if (!translationAllowed || currentDef == null) return;
                            ModAuditReport rep;
                            if (!reportsByPack.TryGetValue(currentDef.modContentPack, out rep)) return;
                            if (fieldInfo != null && fieldInfo.Name == "debugLabel") return;
                            if (suggestedPath != null && suggestedPath.EndsWith(".debugLabel")) return;

                            ThingDef td = currentDef as ThingDef;
                            if (td != null)
                            {
                                if (td.mote != null || td.projectile != null ||
                                    td.category == ThingCategory.Mote || td.category == ThingCategory.Projectile ||
                                    td.category == ThingCategory.Ethereal)
                                {
                                    return;
                                }
                            }

                            if (!isCollection)
                            {
                                if (!DefInjectionUtility.ShouldCheckMissingInjection(currentValue, fieldInfo, currentDef)) return;

                                string cleanVal = currentValue != null ? currentValue.Trim() : "";
                                if (string.IsNullOrEmpty(cleanVal) || cleanVal.Length <= 1) return;
                                if (cleanVal.Equals("Mote", StringComparison.OrdinalIgnoreCase) ||
                                    cleanVal.Equals("bullet", StringComparison.OrdinalIgnoreCase))
                                {
                                    return;
                                }

                                // Single criterion (phase 4): a live injection in the active
                                // language. Cyrillic in the value is only a fallback for the
                                // Russian target (values authored in Russian inside Defs).
                                bool isTranslated = CheckDefInjectionTranslated(defType, currentDef, suggestedPath, normalizedPath);
                                if (!isTranslated && isRussianTarget)
                                {
                                    isTranslated = ContainsCyrillic(cleanVal);
                                }

                                bool isRootLabel = (fieldInfo != null && fieldInfo.Name == "label" && suggestedPath == currentDef.defName + ".label");
                                bool isRootDesc = (fieldInfo != null && fieldInfo.Name == "description" && suggestedPath == currentDef.defName + ".description");

                                if (isRootLabel)
                                {
                                    rep.TotalDefLabels++;
                                    if (isTranslated) rep.TranslatedDefLabels++;
                                    else
                                    {
                                        string entry = "[Def.Label] " + defType.Name + "." + currentDef.defName + ": \"" + cleanVal + "\"";
                                        rep.MissingDefLabels.Add(entry);
                                        rep.MissingList.Add(entry);
                                        rep.DetailedMissingDefs.Add(new MissingDefItem { DefType = defType.Name, SuggestedPath = currentDef.defName + ".label", EnglishValue = cleanVal });
                                    }
                                }
                                else if (isRootDesc)
                                {
                                    rep.TotalDefDescriptions++;
                                    if (isTranslated) rep.TranslatedDefDescriptions++;
                                    else
                                    {
                                        string entry = "[Def.Desc] " + defType.Name + "." + currentDef.defName + ": \"" + cleanVal + "\"";
                                        rep.MissingDefDescriptions.Add(entry);
                                        rep.MissingList.Add(entry);
                                        rep.DetailedMissingDefs.Add(new MissingDefItem { DefType = defType.Name, SuggestedPath = currentDef.defName + ".description", EnglishValue = cleanVal });
                                    }
                                }
                                else
                                {
                                    rep.TotalDefOther++;
                                    if (isTranslated) rep.TranslatedDefOther++;
                                    else
                                    {
                                        string entry = "[Def.Field] " + defType.Name + "." + suggestedPath + ": \"" + cleanVal + "\"";
                                        rep.MissingDefOther.Add(entry);
                                        rep.MissingList.Add(entry);
                                        rep.DetailedMissingDefs.Add(new MissingDefItem { DefType = defType.Name, SuggestedPath = suggestedPath, EnglishValue = cleanVal });
                                    }
                                }
                            }
                            else if (currentValueCollection != null)
                            {
                                foreach (string itemVal in currentValueCollection)
                                {
                                    if (!DefInjectionUtility.ShouldCheckMissingInjection(itemVal, fieldInfo, currentDef)) continue;

                                    string cleanItem = itemVal != null ? itemVal.Trim() : "";
                                    if (string.IsNullOrEmpty(cleanItem) || cleanItem.Length <= 1) continue;

                                    bool isTranslatedItem = CheckDefInjectionTranslated(defType, currentDef, suggestedPath, normalizedPath);
                                    if (!isTranslatedItem && isRussianTarget)
                                    {
                                        isTranslatedItem = ContainsCyrillic(cleanItem);
                                    }

                                    rep.TotalDefOther++;
                                    if (isTranslatedItem) rep.TranslatedDefOther++;
                                    else
                                    {
                                        string entry = "[Def.List] " + defType.Name + "." + suggestedPath + ": \"" + cleanItem + "\"";
                                        rep.MissingDefOther.Add(entry);
                                        rep.MissingList.Add(entry);
                                        rep.DetailedMissingDefs.Add(new MissingDefItem { DefType = defType.Name, SuggestedPath = suggestedPath, EnglishValue = cleanItem });
                                    }
                                }
                            }
                        }, null);
                    }
                    catch (Exception ex)
                    {
                        Log.Warning("[RUML] Audit failed for def type " + defType.Name + ": " + ex.Message);
                    }
                }

            // -------------------------------------------------------------
            // 2. AUDIT KEYED STRINGS (Mod Settings, UI, Menus, Dialogs)
            // -------------------------------------------------------------
            if (LanguageDatabase.defaultLanguage != null && LanguageDatabase.defaultLanguage.keyedReplacements != null)
            {
                foreach (KeyValuePair<ModContentPack, ModAuditReport> packEntry in reportsByPack)
                {
                    ModAuditReport rep = packEntry.Value;
                    List<string> folderPrefixes = keyedFolderPrefixes[packEntry.Key];
                    foreach (KeyValuePair<string, LoadedLanguage.KeyedReplacement> kv in LanguageDatabase.defaultLanguage.keyedReplacements)
                    {
                        LoadedLanguage.KeyedReplacement kr = kv.Value;
                        if (kr == null || string.IsNullOrEmpty(kr.key)) continue;

                        if (!BelongsToMod(kr.fileSourceFullPath, folderPrefixes)) continue;

                        string engVal = kr.value != null ? kr.value.Trim() : "";
                        if (string.IsNullOrEmpty(engVal) || engVal.Length <= 1) continue;

                        rep.TotalKeyed++;

                        bool isTranslated = false;
                        if (LanguageDatabase.activeLanguage != null)
                        {
                            TaggedString ts;
                            if (LanguageDatabase.activeLanguage.TryGetTextFromKey(kr.key, out ts))
                            {
                                string transStr = ts.RawText != null ? ts.RawText.Trim() : "";

                                if (isRussianTarget && ContainsCyrillic(transStr))
                                {
                                    isTranslated = true;
                                }
                                else if (!string.IsNullOrEmpty(transStr) && !string.Equals(transStr, engVal, StringComparison.Ordinal))
                                {
                                    isTranslated = true;
                                }
                                else
                                {
                                    LoadedLanguage.KeyedReplacement activeRep;
                                    if (LanguageDatabase.activeLanguage.keyedReplacements != null &&
                                        LanguageDatabase.activeLanguage.keyedReplacements.TryGetValue(kr.key, out activeRep))
                                    {
                                        if (activeRep != null && !activeRep.isPlaceholder &&
                                            !string.Equals(activeRep.value, "TODO", StringComparison.OrdinalIgnoreCase))
                                        {
                                            string fPath = activeRep.fileSourceFullPath;
                                            if (!string.IsNullOrEmpty(fPath) &&
                                                (fPath.IndexOf(targetLang, StringComparison.OrdinalIgnoreCase) >= 0 ||
                                                 fPath.IndexOf("RUML", StringComparison.OrdinalIgnoreCase) >= 0))
                                            {
                                                isTranslated = true;
                                            }
                                        }
                                    }
                                }
                            }
                        }

                        if (isTranslated)
                        {
                            rep.TranslatedKeyed++;
                        }
                        else
                        {
                            string fName = !string.IsNullOrEmpty(kr.fileSource) ? kr.fileSource : Path.GetFileName(kr.fileSourceFullPath);
                            string entry = "[Keyed] " + fName + " -> " + kr.key + ": \"" + engVal + "\"";
                            rep.MissingKeyedList.Add(entry);
                            rep.MissingList.Add(entry);
                            rep.DetailedMissingKeyed.Add(new MissingKeyedItem { Key = kr.key, EnglishValue = engVal, FileSource = fName });
                        }
                    }
                }
            }

            // Calculate aggregates per report
            foreach (ModAuditReport rep in reports)
            {
                rep.TotalDefs = rep.TotalDefLabels + rep.TotalDefDescriptions + rep.TotalDefOther;
                rep.TranslatedDefs = rep.TranslatedDefLabels + rep.TranslatedDefDescriptions + rep.TranslatedDefOther;
                rep.MissingDefs = rep.TotalDefs - rep.TranslatedDefs;

                rep.MissingKeyed = rep.TotalKeyed - rep.TranslatedKeyed;

                rep.TotalItems = rep.TotalDefs + rep.TotalKeyed;
                rep.TranslatedItems = rep.TranslatedDefs + rep.TranslatedKeyed;
                rep.MissingItems = rep.TotalItems - rep.TranslatedItems;

                rep.Percent = rep.TotalItems > 0 ? ((float)rep.TranslatedItems / rep.TotalItems * 100f) : 100f;
            }

            // Sort: mods with missing items first (lowest percent first), then fully translated by name
            reports.Sort(delegate(ModAuditReport a, ModAuditReport b)
            {
                if (a.MissingItems > 0 && b.MissingItems == 0) return -1;
                if (a.MissingItems == 0 && b.MissingItems > 0) return 1;
                if (a.MissingItems > 0 && b.MissingItems > 0)
                {
                    return a.Percent.CompareTo(b.Percent);
                }
                return string.Compare(a.ModName, b.ModName, StringComparison.OrdinalIgnoreCase);
            });

            return reports;
        }

        // Normalized folder prefixes of a mod, built once per audit (phase 4) instead of
        // Path.GetFullPath-per-key inside BelongsToMod's old per-call implementation.
        private static List<string> BuildFolderPrefixes(ModContentPack mod)
        {
            List<string> prefixes = new List<string>();
            if (mod == null) return prefixes;
            Action<string> addPrefix = delegate(string folder)
            {
                if (string.IsNullOrEmpty(folder)) return;
                try
                {
                    string p = Path.GetFullPath(folder);
                    if (!p.EndsWith(Path.DirectorySeparatorChar.ToString()) && !p.EndsWith(Path.AltDirectorySeparatorChar.ToString()))
                    {
                        p += Path.DirectorySeparatorChar;
                    }
                    prefixes.Add(p);
                }
                catch { /* skip malformed folder paths */ }
            };
            addPrefix(mod.RootDir);
            if (mod.foldersToLoadDescendingOrder != null)
            {
                foreach (string folder in mod.foldersToLoadDescendingOrder) addPrefix(folder);
            }
            return prefixes;
        }

        private static bool BelongsToMod(string filePath, List<string> folderPrefixes)
        {
            if (string.IsNullOrEmpty(filePath) || folderPrefixes == null) return false;
            try
            {
                string normPath = Path.GetFullPath(filePath);
                foreach (string prefix in folderPrefixes)
                {
                    if (normPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return true;
                }
            }
            catch { /* per-key guard: malformed paths simply do not belong to the mod */ }
            return false;
        }

        public static bool ContainsCyrillic(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c >= 0x0400 && c <= 0x04FF) return true;
            }
            return false;
        }

        public static string ExportReportToFile(List<ModAuditReport> reports)
        {
            string desk = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string file = Path.Combine(desk, "RUML_Translation_Audit_Report.txt");

            StringBuilder sb = new StringBuilder();
            string targetLang = RUMLFolderManager.GetTargetLanguageFolder();
            sb.AppendLine("================================================================================");
            sb.AppendLine((string)"RUML_ReportTitle".Translate());
            sb.AppendLine((string)"RUML_ReportTargetLang".Translate(targetLang));
            sb.AppendLine((string)"RUML_ReportGenerated".Translate(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")));
            sb.AppendLine((string)"RUML_ReportModsChecked".Translate(reports.Count));
            sb.AppendLine("================================================================================");
            sb.AppendLine();

            foreach (var r in reports)
            {
                string tag = r.IsRUMLMod ? " [RUML]" : "";
                sb.AppendLine("[" + r.ModName + " (" + r.PackageId + ")" + tag + "]");
                sb.AppendLine((string)"RUML_ReportCoverage".Translate(r.Percent.ToString("F1"), r.TranslatedItems, r.TotalItems));
                sb.AppendLine((string)"RUML_ReportDefs".Translate(r.TotalDefs, r.TranslatedDefLabels, r.TotalDefLabels, r.TranslatedDefDescriptions, r.TotalDefDescriptions, r.TranslatedDefOther, r.TotalDefOther));
                sb.AppendLine((string)"RUML_ReportKeyed".Translate(r.TranslatedKeyed, r.TotalKeyed, r.MissingKeyed));
                sb.AppendLine((string)"RUML_ReportMissingTotal".Translate(r.MissingItems));

                if (r.MissingList.Count > 0)
                {
                    sb.AppendLine((string)"RUML_ReportMissingList".Translate(r.MissingList.Count));
                    for (int i = 0; i < r.MissingList.Count; i++)
                    {
                        sb.AppendLine("    * " + r.MissingList[i]);
                    }
                }
                sb.AppendLine();
            }

            File.WriteAllText(file, sb.ToString(), Encoding.UTF8);
            return file;
        }

        public static string ExportMissingTemplates(List<ModAuditReport> reports)
        {
            if (reports == null || reports.Count == 0) return null;

            string desk = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string baseDir = Path.Combine(desk, "RUML_Translation_Templates");
            if (!Directory.Exists(baseDir))
            {
                Directory.CreateDirectory(baseDir);
            }

            string targetLang = RUMLFolderManager.GetTargetLanguageFolder();
            int exportedModsCount = 0;

            for (int rIdx = 0; rIdx < reports.Count; rIdx++)
            {
                ModAuditReport r = reports[rIdx];
                if (r == null || r.MissingItems == 0) continue;

                string safeModName = System.Text.RegularExpressions.Regex.Replace(r.ModName ?? "UnknownMod", @"[^a-zA-Z0-9_\-]", "_");
                string modFolder = Path.Combine(baseDir, Path.Combine(safeModName, Path.Combine("Languages", targetLang)));

                // 1. Export DefInjected templates
                if (r.DetailedMissingDefs != null && r.DetailedMissingDefs.Count > 0)
                {
                    Dictionary<string, List<MissingDefItem>> byType = new Dictionary<string, List<MissingDefItem>>();
                    for (int i = 0; i < r.DetailedMissingDefs.Count; i++)
                    {
                        var item = r.DetailedMissingDefs[i];
                        if (item == null || string.IsNullOrEmpty(item.DefType)) continue;

                        List<MissingDefItem> list;
                        if (!byType.TryGetValue(item.DefType, out list))
                        {
                            list = new List<MissingDefItem>();
                            byType[item.DefType] = list;
                        }
                        list.Add(item);
                    }

                    foreach (var kv in byType)
                    {
                        string defTypeDir = Path.Combine(modFolder, Path.Combine("DefInjected", kv.Key));
                        if (!Directory.Exists(defTypeDir))
                        {
                            Directory.CreateDirectory(defTypeDir);
                        }

                        string xmlFile = Path.Combine(defTypeDir, kv.Key + "_Missing.xml");
                        StringBuilder sb = new StringBuilder();
                        sb.AppendLine("<?xml version=\"1.0\" encoding=\"utf-8\"?>");
                        sb.AppendLine("<LanguageData>");

                        HashSet<string> writtenKeys = new HashSet<string>();
                        for (int j = 0; j < kv.Value.Count; j++)
                        {
                            var item = kv.Value[j];
                            if (string.IsNullOrEmpty(item.SuggestedPath) || writtenKeys.Contains(item.SuggestedPath)) continue;
                            writtenKeys.Add(item.SuggestedPath);

                            string escEng = (item.EnglishValue ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\r", "").Replace("\n", " ");
                            sb.AppendLine("  <!-- EN: " + escEng + " -->");
                            sb.AppendLine("  <" + item.SuggestedPath + ">TODO</" + item.SuggestedPath + ">");
                            sb.AppendLine();
                        }

                        sb.AppendLine("</LanguageData>");
                        File.WriteAllText(xmlFile, sb.ToString(), Encoding.UTF8);
                    }
                }

                // 2. Export Keyed templates
                if (r.DetailedMissingKeyed != null && r.DetailedMissingKeyed.Count > 0)
                {
                    string keyedDir = Path.Combine(modFolder, "Keyed");
                    if (!Directory.Exists(keyedDir))
                    {
                        Directory.CreateDirectory(keyedDir);
                    }

                    string xmlFile = Path.Combine(keyedDir, safeModName + "_Keyed_Missing.xml");
                    StringBuilder sb = new StringBuilder();
                    sb.AppendLine("<?xml version=\"1.0\" encoding=\"utf-8\"?>");
                    sb.AppendLine("<LanguageData>");

                    HashSet<string> writtenKeyed = new HashSet<string>();
                    for (int j = 0; j < r.DetailedMissingKeyed.Count; j++)
                    {
                        var item = r.DetailedMissingKeyed[j];
                        if (string.IsNullOrEmpty(item.Key) || writtenKeyed.Contains(item.Key)) continue;
                        writtenKeyed.Add(item.Key);

                        string escEng = (item.EnglishValue ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\r", "").Replace("\n", " ");
                        sb.AppendLine("  <!-- Source: " + (item.FileSource ?? "Keyed") + " | EN: " + escEng + " -->");
                        sb.AppendLine("  <" + item.Key + ">TODO</" + item.Key + ">");
                        sb.AppendLine();
                    }

                    sb.AppendLine("</LanguageData>");
                    File.WriteAllText(xmlFile, sb.ToString(), Encoding.UTF8);
                }

                exportedModsCount++;
            }

            return baseDir;
        }
    }
}
