using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using RimWorld;
using Verse;

namespace RUML
{
    public class InstalledModItem
    {
        public string ModFolder;
        public List<string> Authors = new List<string>();
        public Dictionary<string, string> AuthorVersions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public string GetVersion(string author)
        {
            string ver;
            if (!string.IsNullOrEmpty(author) && AuthorVersions.TryGetValue(author, out ver))
            {
                return ver;
            }
            return "1.0.0";
        }
    }

    public static class RUMLFolderManager
    {
        private static List<string> originalFolders = null;
        private static bool missingFoldersFieldLogged = false;

        private static void LogMissingFoldersFieldOnce()
        {
            if (missingFoldersFieldLogged) return;
            missingFoldersFieldLogged = true;
            Log.Error("[RUML] ModContentPack.foldersToLoadDescendingOrder not found - translation folder filter is DISABLED. The game may have renamed this private field.");
        }
        public static bool hasPendingChanges = false;

        /// <summary>Settings of the running RUML mod, registered by the RUMLMod ctor.
        /// Replaces per-call LoadedModManager.GetMod lookups (refactoring phase 3).</summary>
        public static RUMLSettings CurrentSettings;

        /// <summary>Raised when installed-translation or catalog state changes; UI caches
        /// subscribe instead of managers calling RUMLMod directly (cycle broken, phase 3).</summary>
        public static event Action Changed;

        public static void RaiseChanged()
        {
            Action handler = Changed;
            if (handler != null) handler();
        }
        private static List<InstalledModItem> cachedInstalledMods = null;

        public static void InvalidateCache()
        {
            cachedInstalledMods = null;
            RaiseChanged();
        }

        public static string NormalizeLanguageName(string lang)
        {
            if (string.IsNullOrEmpty(lang)) return "";
            string s = lang.Trim();
            int pIdx = s.IndexOf('(');
            if (pIdx > 0)
            {
                s = s.Substring(0, pIdx).Trim();
            }
            return s;
        }

        public static bool LanguagesMatch(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            if (string.Equals(a, "all", StringComparison.OrdinalIgnoreCase) || string.Equals(b, "all", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return true;
            return string.Equals(NormalizeLanguageName(a), NormalizeLanguageName(b), StringComparison.OrdinalIgnoreCase);
        }

        public static string GetLanguageFriendlyName(string langFolder)
        {
            if (string.IsNullOrEmpty(langFolder)) return "";
            string norm = NormalizeLanguageName(langFolder);

            try
            {
                if (LanguageDatabase.AllLoadedLanguages != null)
                {
                    foreach (LoadedLanguage l in LanguageDatabase.AllLoadedLanguages)
                    {
                        if (l != null && !string.IsNullOrEmpty(l.folderName))
                        {
                            if (LanguagesMatch(l.folderName, norm))
                            {
                                if (!string.IsNullOrEmpty(l.FriendlyNameNative))
                                {
                                    return l.FriendlyNameNative;
                                }
                                if (!string.IsNullOrEmpty(l.FriendlyNameEnglish))
                                {
                                    return l.FriendlyNameEnglish;
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[RUML] Failed to resolve friendly language name: " + ex.Message);
            }

            return norm;
        }

        public static string GetTargetLanguageFolder()
        {
            try
            {
                if (CurrentSettings != null && !string.IsNullOrEmpty(CurrentSettings.targetLanguage) && !CurrentSettings.targetLanguage.Equals("auto", StringComparison.OrdinalIgnoreCase))
                {
                    return NormalizeLanguageName(CurrentSettings.targetLanguage);
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[RUML] Failed to read RUML target language setting: " + ex.Message);
            }

            if (LanguageDatabase.activeLanguage != null && !string.IsNullOrEmpty(LanguageDatabase.activeLanguage.folderName))
            {
                return NormalizeLanguageName(LanguageDatabase.activeLanguage.folderName);
            }

            return "Russian";
        }

        public static string GetExternalTranslationsDir()
        {
            string raw = Path.Combine(GenFilePaths.SaveDataFolderPath, "RUML_Translations");
            string path = Path.GetFullPath(raw);
            if (!Directory.Exists(path))
            {
                try
                {
                    Directory.CreateDirectory(path);
                }
                catch (Exception ex)
                {
                    Log.Warning("[RUML] Failed to create translations directory " + path + ": " + ex.Message);
                }
            }
            return path;
        }

        public static string GetInstalledVersion(string modFolder, string author)
        {
            if (string.IsNullOrEmpty(modFolder) || string.IsNullOrEmpty(author)) return "1.0.0";
            List<InstalledModItem> list = GetAllInstalledMods();
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i].ModFolder, modFolder, StringComparison.OrdinalIgnoreCase))
                {
                    return list[i].GetVersion(author);
                }
            }
            return "1.0.0";
        }

        public static bool IsExternalModFolder(string modFolder)
        {
            if (string.IsNullOrEmpty(modFolder)) return false;
            try
            {
                string extDir = GetExternalTranslationsDir();
                string target = Path.Combine(extDir, modFolder);
                return Directory.Exists(target);
            }
            catch
            {
                return false;
            }
        }

        // Vanilla LoadedLanguage.LoadData deduplicates language files by path RELATIVE
        // to each load folder, scoped per ModContentPack. All downloaded author folders
        // belong to RUML's single pack, so packs whose files share a relative path
        // (e.g. Languages/Russian/Keyed/lurw_Keyed.xml in two LFS mods) lose all but
        // the first file — the losing pack never loads in vanilla (auditor shows 0%)
        // even though RUML's sanitizer still injects it into live defs. Rename
        // colliding files with a per-mod slug suffix so every relative path is unique.
        public static void EnsureUniquePackFileNames()
        {
            try
            {
                string extDir = GetExternalTranslationsDir();
                if (!Directory.Exists(extDir)) return;

                Dictionary<string, string> seen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                int renamed = 0;

                string[] modDirs = Directory.GetDirectories(extDir);
                Array.Sort(modDirs, StringComparer.OrdinalIgnoreCase);
                for (int m = 0; m < modDirs.Length; m++)
                {
                    string[] authorDirs = Directory.GetDirectories(modDirs[m]);
                    Array.Sort(authorDirs, StringComparer.OrdinalIgnoreCase);
                    for (int a = 0; a < authorDirs.Length; a++)
                    {
                        string authorDir = authorDirs[a];
                        string[] files = Directory.GetFiles(authorDir, "*", SearchOption.AllDirectories);
                        Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                        for (int i = 0; i < files.Length; i++)
                        {
                            string file = files[i];
                            if (string.Equals(Path.GetFileName(file), "info.json", StringComparison.OrdinalIgnoreCase)) continue;
                            string rel = Path.GetRelativePath(authorDir, file).Replace('\\', '/');
                            if (!rel.StartsWith("Languages/", StringComparison.OrdinalIgnoreCase)) continue;

                            string owner;
                            if (seen.TryGetValue(rel, out owner) && !string.Equals(owner, authorDir, StringComparison.OrdinalIgnoreCase))
                            {
                                string slug = Path.GetFileName(modDirs[m]);
                                StringBuilder sb = new StringBuilder();
                                for (int c = 0; c < slug.Length && sb.Length < 48; c++)
                                {
                                    char ch = slug[c];
                                    if (char.IsLetterOrDigit(ch) || ch == '_' || ch == '-') sb.Append(ch); else sb.Append('_');
                                }
                                string dir = Path.GetDirectoryName(file);
                                string stem = Path.GetFileNameWithoutExtension(file);
                                string ext = Path.GetExtension(file);
                                string dest = Path.Combine(dir, stem + "__" + sb + ext);
                                int n = 2;
                                while (File.Exists(dest))
                                {
                                    dest = Path.Combine(dir, stem + "__" + sb + "_" + n + ext);
                                    n++;
                                }
                                File.Move(file, dest);
                                renamed++;
                                string newRel = Path.GetRelativePath(authorDir, dest).Replace('\\', '/');
                                seen[newRel] = authorDir;
                            }
                            else
                            {
                                seen[rel] = authorDir;
                            }
                        }
                    }
                }

                if (renamed > 0)
                {
                    Log.Message("[RUML] Renamed " + renamed + " colliding translation pack files to unique names (vanilla language dedup fix).");
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[RUML] Failed to ensure unique pack file names: " + ex.Message);
            }
        }

        public static void Initialize(ModContentPack content, RUMLSettings settings)
        {
            if (content == null) return;
            EnsureUniquePackFileNames();

            FieldInfo field = typeof(ModContentPack).GetField("foldersToLoadDescendingOrder", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (field == null) { LogMissingFoldersFieldOnce(); return; }

            List<string> currentFolders = field.GetValue(content) as List<string>;
            if (currentFolders == null) return;

            if (originalFolders == null)
            {
                originalFolders = new List<string>(currentFolders);
            }

            ApplyFilter(content, settings);
        }

        public static List<InstalledModItem> GetAllInstalledMods()
        {
            if (cachedInstalledMods != null)
            {
                return cachedInstalledMods;
            }

            List<InstalledModItem> list = new List<InstalledModItem>();
            try
            {
                string extDir = GetExternalTranslationsDir();
                if (!Directory.Exists(extDir))
                {
                    cachedInstalledMods = list;
                    return list;
                }

                string[] modDirs = Directory.GetDirectories(extDir);
                for (int i = 0; i < modDirs.Length; i++)
                {
                    string modPath = modDirs[i];
                    string modName = Path.GetFileName(modPath);

                    // Auto-migration: if old flat structure (modPath/Languages exists)
                    string oldLang = Path.Combine(modPath, "Languages");
                    if (Directory.Exists(oldLang))
                    {
                        string author = "MrSlavaV";
                        string infoFile = Path.Combine(modPath, "info.json");
                        if (File.Exists(infoFile))
                        {
                            try
                            {
                                string text = File.ReadAllText(infoFile);
                                int aIdx = text.IndexOf("\"author\"", StringComparison.OrdinalIgnoreCase);
                                if (aIdx >= 0)
                                {
                                    int colon = text.IndexOf(':', aIdx);
                                    int q1 = text.IndexOf('"', colon + 1);
                                    int q2 = text.IndexOf('"', q1 + 1);
                                    if (q1 >= 0 && q2 > q1)
                                    {
                                        author = text.Substring(q1 + 1, q2 - q1 - 1).Trim();
                                    }
                                }
                            }
                            catch (Exception ex)
                            {
                                Log.Warning("[RUML] Failed to read info.json during migration scan of " + modName + ": " + ex.Message);
                            }
                        }
                        try
                        {
                            string targetAuthorDir = Path.Combine(modPath, author);
                            Directory.CreateDirectory(targetAuthorDir);
                            string newLang = Path.Combine(targetAuthorDir, "Languages");
                            if (Directory.Exists(newLang)) Directory.Delete(newLang, true);
                            Directory.Move(oldLang, newLang);
                            if (File.Exists(infoFile))
                            {
                                string newInfo = Path.Combine(targetAuthorDir, "info.json");
                                if (File.Exists(newInfo)) File.Delete(newInfo);
                                File.Move(infoFile, newInfo);
                            }
                        }
                        catch (Exception mex)
                        {
                            Log.Warning("[RUML] Failed to auto-migrate flat folder " + modName + ": " + mex);
                        }
                    }

                    // Scan author directories inside modPath
                    InstalledModItem item = new InstalledModItem();
                    item.ModFolder = modName;
                    string[] authorDirs = Directory.GetDirectories(modPath);
                    for (int a = 0; a < authorDirs.Length; a++)
                    {
                        string aDir = authorDirs[a];
                        string aName = Path.GetFileName(aDir);
                        string langDir = Path.Combine(aDir, "Languages");

                        // Auto-heal flat folder structure (e.g. if Keyed/DefInjected were placed directly inside author dir)
                        if (!Directory.Exists(langDir))
                        {
                            if (Directory.Exists(Path.Combine(aDir, "Keyed")) || Directory.Exists(Path.Combine(aDir, "DefInjected")))
                            {
                                try
                                {
                                    string targetLang = GetTargetLanguageFolder();
                                    string targetLangDir = Path.Combine(langDir, targetLang);
                                    Directory.CreateDirectory(targetLangDir);
                                    string[] subDirsToWrap = new string[] { "Keyed", "DefInjected", "Strings" };
                                    for (int w = 0; w < subDirsToWrap.Length; w++)
                                    {
                                        string src = Path.Combine(aDir, subDirsToWrap[w]);
                                        if (Directory.Exists(src))
                                        {
                                            string dst = Path.Combine(targetLangDir, subDirsToWrap[w]);
                                            if (Directory.Exists(dst)) Directory.Delete(dst, true);
                                            Directory.Move(src, dst);
                                        }
                                    }
                                }
                                catch (Exception wrapEx)
                                {
                                    Log.Warning("[RUML] Failed to auto-wrap flat author folder " + aDir + ": " + wrapEx);
                                }
                            }
                        }

                        if (Directory.Exists(Path.Combine(aDir, "Languages")))
                        {
                            item.Authors.Add(aName);
                            string infoFile = Path.Combine(aDir, "info.json");
                            string ver = "1.0.0";
                            if (File.Exists(infoFile))
                            {
                                try
                                {
                                    string text = File.ReadAllText(infoFile);
                                    string v = RUMLCloudManager.ExtractJsonField(text, "version");
                                    if (!string.IsNullOrEmpty(v)) ver = v;
                                }
                                catch (Exception ex)
                                {
                                    Log.Warning("[RUML] Failed to read version from " + infoFile + ": " + ex.Message);
                                }
                            }
                            item.AuthorVersions[aName] = ver;
                        }
                    }

                    if (item.Authors.Count > 0)
                    {
                        item.Authors.Sort(StringComparer.OrdinalIgnoreCase);
                        list.Add(item);
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Error("[RUML] Failed to scan installed translations: " + ex);
            }

            list.Sort(delegate(InstalledModItem a, InstalledModItem b)
            {
                return string.Compare(a.ModFolder, b.ModFolder, StringComparison.OrdinalIgnoreCase);
            });
            cachedInstalledMods = list;
            return list;
        }

        public static List<string> GetAllDiscoveredModFolders(ModContentPack content)
        {
            List<InstalledModItem> installed = GetAllInstalledMods();
            List<string> result = new List<string>();
            for (int i = 0; i < installed.Count; i++)
            {
                result.Add(installed[i].ModFolder);
            }
            return result;
        }

        public static void ApplyFilter(ModContentPack content, RUMLSettings settings)
        {
            if (content == null) return;

            FieldInfo field = typeof(ModContentPack).GetField("foldersToLoadDescendingOrder", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (field == null) { LogMissingFoldersFieldOnce(); return; }

            List<string> currentFolders = field.GetValue(content) as List<string>;
            if (currentFolders == null) return;

            if (originalFolders == null)
            {
                originalFolders = new List<string>(currentFolders);
            }

            // Always keep core mod root folder (e.g. RUML root and the 1.7 version subfolder)
            List<string> filtered = new List<string>();
            string rootNorm = (content.RootDir ?? "").Replace('\\', '/').TrimEnd('/');
            foreach (string folder in originalFolders)
            {
                string norm = folder.Replace('\\', '/').TrimEnd('/');
                if (norm.Equals(rootNorm, StringComparison.OrdinalIgnoreCase) ||
                    norm.StartsWith(rootNorm + "/", StringComparison.OrdinalIgnoreCase))
                {
                    if (norm.IndexOf(rootNorm + "/Mods/", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        filtered.Add(Path.GetFullPath(folder));
                    }
                }
            }

            // Add active author folder for each enabled mod
            List<InstalledModItem> installed = GetAllInstalledMods();
            string extDir = GetExternalTranslationsDir();
            for (int i = 0; i < installed.Count; i++)
            {
                InstalledModItem item = installed[i];
                if (settings.IsModEnabled(item.ModFolder))
                {
                    string author = settings.GetSelectedAuthor(item.ModFolder);
                    if (string.IsNullOrEmpty(author) || !item.Authors.Contains(author))
                    {
                        if (item.Authors.Count > 0)
                        {
                            author = item.Authors[0];
                            settings.SetSelectedAuthor(item.ModFolder, author);
                        }
                    }

                    if (!string.IsNullOrEmpty(author))
                    {
                        string targetPath = Path.GetFullPath(Path.Combine(Path.Combine(extDir, item.ModFolder), author));
                        if (Directory.Exists(targetPath))
                        {
                            filtered.Add(targetPath);
                        }
                    }
                }
            }

            field.SetValue(content, filtered);
            Log.Message("[RUML] Applied active translation filter: " + filtered.Count + " folders active.");
        }

        /// <summary>Applies the folder filter, then either marks changes pending (manual-apply mode)
        /// or hot-reloads the language. Returns true when changes were left pending, so callers
        /// can show their own "press Apply" message.</summary>
        public static bool ApplyAndMarkPending(ModContentPack content, RUMLSettings settings)
        {
            ApplyFilter(content, settings);
            if (settings != null && settings.manualApplyMode)
            {
                hasPendingChanges = true;
                return true;
            }
            ReloadLanguage();
            return false;
        }

        public static string GetSubfolderName(string path)
        {
            string norm = path.Replace('\\', '/');

            // Check external AppData path: /RUML_Translations/<ModFolder>/<Author>
            int extIdx = norm.LastIndexOf("/RUML_Translations/", StringComparison.OrdinalIgnoreCase);
            if (extIdx >= 0)
            {
                string rel = norm.Substring(extIdx + 19);
                int slash = rel.IndexOf('/');
                return slash > 0 ? rel.Substring(0, slash) : rel;
            }

            // Check built-in Mods/ path
            int idx = norm.LastIndexOf("/Mods/", StringComparison.OrdinalIgnoreCase);
            if (idx >= 0)
            {
                string rel = norm.Substring(idx + 6);
                int slash = rel.IndexOf('/');
                string name = slash > 0 ? rel.Substring(0, slash) : rel;
                if (name.Equals("RUML_RimworldUniversalModsLocalization", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("RUML", StringComparison.OrdinalIgnoreCase))
                {
                    return null;
                }
                return name;
            }
            return null;
        }

        public static bool DeleteAuthorTranslation(string modFolder, string author, ModContentPack content, RUMLSettings settings)
        {
            if (string.IsNullOrEmpty(modFolder) || string.IsNullOrEmpty(author)) return false;
            bool deleted = false;
            try
            {
                string extDir = GetExternalTranslationsDir();
                string authorDir = Path.Combine(Path.Combine(extDir, modFolder), author);
                if (Directory.Exists(authorDir))
                {
                    Directory.Delete(authorDir, true);
                    deleted = true;
                }

                // Check remaining authors in modFolder
                string modDir = Path.Combine(extDir, modFolder);
                if (Directory.Exists(modDir))
                {
                    string[] remaining = Directory.GetDirectories(modDir);
                    if (remaining.Length > 0)
                    {
                        string nextAuthor = Path.GetFileName(remaining[0]);
                        settings.SetSelectedAuthor(modFolder, nextAuthor);
                    }
                    else
                    {
                        try { Directory.Delete(modDir, true); } catch { /* best-effort cleanup of empty mod folder */ }
                        settings.SetModEnabled(modFolder, false);
                    }
                }

                bool pendingDelete = ApplyAndMarkPending(content, settings);
                Messages.Message(pendingDelete
                    ? (string)"RUML_MsgAuthorDeletedPending".Translate(modFolder, author)
                    : (string)"RUML_MsgAuthorDeleted".Translate(modFolder, author),
                    pendingDelete ? MessageTypeDefOf.NeutralEvent : MessageTypeDefOf.PositiveEvent, false);
            }
            catch (Exception ex)
            {
                Log.Error("[RUML] Failed to delete author translation: " + ex);
                Messages.Message((string)"RUML_MsgDeleteError".Translate(ex.Message), MessageTypeDefOf.RejectInput, false);
            }
            return deleted;
        }

        public static bool DeleteTranslationFolder(string modFolder, ModContentPack content, RUMLSettings settings)
        {
            if (string.IsNullOrEmpty(modFolder)) return false;
            bool deleted = false;
            try
            {
                string extDir = Path.Combine(GetExternalTranslationsDir(), modFolder);
                if (Directory.Exists(extDir))
                {
                    Directory.Delete(extDir, true);
                    deleted = true;
                }

                settings.SetModEnabled(modFolder, false);
                bool pendingDeleteAll = ApplyAndMarkPending(content, settings);
                Messages.Message(pendingDeleteAll
                    ? (string)"RUML_MsgModDeletedPending".Translate(modFolder)
                    : (string)"RUML_MsgModDeleted".Translate(modFolder),
                    pendingDeleteAll ? MessageTypeDefOf.NeutralEvent : MessageTypeDefOf.PositiveEvent, false);
            }
            catch (Exception ex)
            {
                Log.Error("[RUML] Failed to delete translation folder: " + ex);
                Messages.Message((string)"RUML_MsgDeleteError".Translate(ex.Message), MessageTypeDefOf.RejectInput, false);
            }
            return deleted;
        }

        public static void ReloadLanguage()
        {
            try
            {
                LoadedLanguage lang = LanguageDatabase.activeLanguage;
                if (lang != null)
                {
                    // 1. Reset LoadedLanguage internal state so LoadData actually re-scans active folders
                    FieldInfo dataLoadedField = typeof(LoadedLanguage).GetField("dataIsLoaded", BindingFlags.Instance | BindingFlags.NonPublic);
                    if (dataLoadedField != null)
                    {
                        dataLoadedField.SetValue(lang, false);
                    }

                    FieldInfo keyedField = typeof(LoadedLanguage).GetField("keyedReplacements", BindingFlags.Instance | BindingFlags.NonPublic);
                    if (keyedField != null)
                    {
                        IDictionary keyed = keyedField.GetValue(lang) as IDictionary;
                        if (keyed != null) keyed.Clear();
                    }

                    FieldInfo defInjField = typeof(LoadedLanguage).GetField("defInjections", BindingFlags.Instance | BindingFlags.NonPublic);
                    if (defInjField != null)
                    {
                        IList defInj = defInjField.GetValue(lang) as IList;
                        if (defInj != null) defInj.Clear();
                    }

                    FieldInfo strFilesField = typeof(LoadedLanguage).GetField("stringFiles", BindingFlags.Instance | BindingFlags.NonPublic);
                    if (strFilesField != null)
                    {
                        IDictionary strFiles = strFilesField.GetValue(lang) as IDictionary;
                        if (strFiles != null) strFiles.Clear();
                    }

                    FieldInfo tmpFilesField = typeof(LoadedLanguage).GetField("tmpAlreadyLoadedFiles", BindingFlags.Instance | BindingFlags.NonPublic);
                    if (tmpFilesField != null)
                    {
                        IDictionary tmpFiles = tmpFilesField.GetValue(lang) as IDictionary;
                        if (tmpFiles != null) tmpFiles.Clear();
                    }

                    // 2. Reload translation strings and def-injections from all active mod folders
                    lang.LoadData();

                    // 2.1. Sanitize Hediff stages and alias numeric indices to canonical named keys
                    try
                    {
                        RUMLLanguageSanitizer.SanitizeAndAlias(lang);
                        RUMLLanguageSanitizer.ApplyDirectInjections(lang);
                    }
                    catch (Exception sex)
                    {
                        Log.Warning("[RUML] Language sanitizer failed during reload: " + sex.Message);
                    }

                    // 3. Inject updated translations into all Def instances in DefDatabase
                    lang.InjectIntoData_AfterImpliedDefs();

                    // 4. Update legacy backstories if present
                    try
                    {
                        BackstoryTranslationUtility.LoadAndInjectBackstoryData(lang.AllDirectories, new List<string>());
                    }
                    catch (Exception bex)
                    {
                        Log.Warning("[RUML] Backstory translation reload failed: " + bex.Message);
                    }

                    // 5. Clear label cache for UI elements, items, and pawns
                    GenLabel.ClearCache();

                    hasPendingChanges = false;
                    Messages.Message((string)"RUML_MsgTranslationsApplied".Translate(), MessageTypeDefOf.PositiveEvent, false);
                }
            }
            catch (Exception ex)
            {
                Log.Error("[RUML] Failed to reload language: " + ex);
            }
        }
    }
}
