using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using RimWorld;
using UnityEngine;
using Verse;

namespace RUML
{
    public class CloudTranslationItem
    {
        public string Id = "";
        public string ModName = "";
        public string PackageId = "";
        public string Author = "";
        public string Version = "1.0";
        public string Hash = "";
        public string LocalVersion = "";
        public string LocalHash = "";
        public bool HasUpdate = false;
        public string DownloadUrl = "";
        public string Description = "";
        public string TargetFolder = "";
        public string ModFolder = "";
        public string AuthorFolder = "";
        public string Language = "Russian";
        public bool IsInstalled = false;
        public bool IsTargetModActive = false;
    }

    public class CloudModGroup
    {
        public string ModName = "";
        public string PackageId = "";
        public List<CloudTranslationItem> Versions = new List<CloudTranslationItem>();
    }

    public static class RUMLCloudManager
    {
        // Phase 8: shared cloud state is written from ThreadPool threads and read from the
        // UI thread. All accesses go through lock-guarded properties; Items list swaps are
        // atomic by reference, readers take a shallow snapshot via SnapshotItems().
        private static readonly object stateLock = new object();
        private static List<CloudTranslationItem> items = new List<CloudTranslationItem>();
        private static bool isBusy = false;
        private static string statusMessage = "";
        private static float downloadPercent = 0f;
        private static string currentActionItem = "";

        public static List<CloudTranslationItem> Items
        {
            get { lock (stateLock) return items; }
            set { lock (stateLock) items = value; }
        }

        public static bool IsBusy
        {
            get { lock (stateLock) return isBusy; }
            set { lock (stateLock) isBusy = value; }
        }

        public static string StatusMessage
        {
            get { lock (stateLock) return statusMessage; }
            set { lock (stateLock) statusMessage = value; }
        }

        public static float DownloadPercent
        {
            get { lock (stateLock) return downloadPercent; }
            set { lock (stateLock) downloadPercent = value; }
        }

        public static string CurrentActionItem
        {
            get { lock (stateLock) return currentActionItem; }
            set { lock (stateLock) currentActionItem = value; }
        }

        private static List<CloudTranslationItem> SnapshotItems()
        {
            lock (stateLock) return new List<CloudTranslationItem>(items);
        }

        private static List<string> cachedAvailableLanguages = null;
        private static Dictionary<string, int> cachedAuthorCounts = null;

        public static void InvalidateCache()
        {
            cachedAvailableLanguages = null;
            cachedAuthorCounts = null;
            RUMLFolderManager.RaiseChanged();
        }

        // net10: the legacy web download APIs are obsolete (SYSLIB0014). Every call site runs on a
        // ThreadPool thread (no SynchronizationContext), so blocking on HttpClient here is safe.
        private static string DownloadStringNoCache(string uri)
        {
            using (HttpClient client = new HttpClient())
            {
                client.DefaultRequestHeaders.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue { NoCache = true };
                client.DefaultRequestHeaders.Pragma.ParseAdd("no-cache");
                return client.GetStringAsync(uri).GetAwaiter().GetResult();
            }
        }

        private static void DownloadFileWithProgress(string uri, string destPath, bool reportProgress)
        {
            using (HttpClient client = new HttpClient())
            using (HttpResponseMessage resp = client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult())
            {
                resp.EnsureSuccessStatusCode();
                long? totalLength = resp.Content.Headers.ContentLength;
                using (Stream src = resp.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
                using (FileStream dst = new FileStream(destPath, FileMode.Create, FileAccess.Write))
                {
                    byte[] buffer = new byte[81920];
                    long totalRead = 0;
                    int read;
                    while ((read = src.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        dst.Write(buffer, 0, read);
                        totalRead += read;
                        if (reportProgress && totalLength.HasValue && totalLength.Value > 0)
                        {
                            DownloadPercent = (float)totalRead * 100f / totalLength.Value;
                        }
                    }
                }
            }
        }

        // Shared manifest fetch for FetchManifestAsync / CheckUpdatesAsync:
        // cache-buster query + no-cache download + parse. Returns false on empty/invalid manifest.
        private static bool TryFetchManifest(string url, out List<CloudTranslationItem> parsed)
        {
            parsed = null;
            string fetchUrl = url;
            if (!string.IsNullOrEmpty(fetchUrl))
            {
                string sep = fetchUrl.Contains("?") ? "&" : "?";
                fetchUrl += sep + "_t=" + DateTime.UtcNow.Ticks;
            }
            string json = DownloadStringNoCache(fetchUrl);
            parsed = ParseManifestJson(json);
            return parsed != null && parsed.Count > 0;
        }

        public static List<string> GetAvailableLanguages()
        {
            if (cachedAvailableLanguages != null) return cachedAvailableLanguages;
            HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<CloudTranslationItem> snapshot = SnapshotItems();
            for (int i = 0; i < snapshot.Count; i++)
            {
                string lang = RUMLFolderManager.NormalizeLanguageName(snapshot[i].Language);
                if (!string.IsNullOrEmpty(lang))
                {
                    set.Add(lang);
                }
            }
            List<string> list = new List<string>(set);
            list.Sort(StringComparer.OrdinalIgnoreCase);
            cachedAvailableLanguages = list;
            return cachedAvailableLanguages;
        }

        public static Dictionary<string, int> GetAuthorCounts()
        {
            if (cachedAuthorCounts != null) return cachedAuthorCounts;
            Dictionary<string, int> counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            List<CloudTranslationItem> snapshot = SnapshotItems();
            for (int i = 0; i < snapshot.Count; i++)
            {
                string a = snapshot[i].Author;
                if (string.IsNullOrEmpty(a)) a = (string)"RUML_AuthorUnknown".Translate();
                if (!counts.ContainsKey(a))
                {
                    counts[a] = 0;
                }
                counts[a]++;
            }
            cachedAuthorCounts = counts;
            return cachedAuthorCounts;
        }

        public static List<CloudModGroup> GetGroupedItems(string authorFilter = "", string searchFilter = "", string languageFilter = "", int statusFilter = 0)
        {
            Dictionary<string, CloudModGroup> map = new Dictionary<string, CloudModGroup>(StringComparer.OrdinalIgnoreCase);
            List<CloudModGroup> result = new List<CloudModGroup>();

            List<CloudTranslationItem> snapshot = SnapshotItems();
            for (int i = 0; i < snapshot.Count; i++)
            {
                CloudTranslationItem item = snapshot[i];

                if (!string.IsNullOrEmpty(languageFilter) && !string.Equals(languageFilter, "all", StringComparison.OrdinalIgnoreCase))
                {
                    if (!RUMLFolderManager.LanguagesMatch(item.Language, languageFilter))
                    {
                        continue;
                    }
                }

                if (!string.IsNullOrEmpty(authorFilter) && !string.Equals(item.Author, authorFilter, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(searchFilter))
                {
                    string cleanSearch = searchFilter.Replace("_", " ").Trim();
                    string modNameClean = (item.ModName ?? "").Replace("_", " ");
                    string modFolderClean = (item.ModFolder ?? "").Replace("_", " ");

                    bool match = (item.ModName != null && item.ModName.IndexOf(searchFilter, StringComparison.OrdinalIgnoreCase) >= 0) ||
                                 (modNameClean.IndexOf(cleanSearch, StringComparison.OrdinalIgnoreCase) >= 0) ||
                                 (modFolderClean.IndexOf(cleanSearch, StringComparison.OrdinalIgnoreCase) >= 0) ||
                                 (item.Author != null && item.Author.IndexOf(searchFilter, StringComparison.OrdinalIgnoreCase) >= 0) ||
                                 (item.PackageId != null && item.PackageId.IndexOf(searchFilter, StringComparison.OrdinalIgnoreCase) >= 0);
                    if (!match) continue;
                }

                string key = string.IsNullOrEmpty(item.PackageId) ? item.ModName : item.PackageId;
                if (string.IsNullOrEmpty(key)) key = item.Id;

                CloudModGroup grp;
                if (!map.TryGetValue(key, out grp))
                {
                    grp = new CloudModGroup();
                    grp.ModName = item.ModName;
                    grp.PackageId = item.PackageId;
                    map[key] = grp;
                    result.Add(grp);
                }
                grp.Versions.Add(item);
            }

            if (statusFilter > 0)
            {
                List<CloudModGroup> filtered = new List<CloudModGroup>();
                for (int g = 0; g < result.Count; g++)
                {
                    CloudModGroup grp = result[g];
                    bool hasInstalled = false;
                    bool hasUpdate = false;
                    for (int v = 0; v < grp.Versions.Count; v++)
                    {
                        if (grp.Versions[v].IsInstalled)
                        {
                            hasInstalled = true;
                            if (grp.Versions[v].HasUpdate)
                            {
                                hasUpdate = true;
                            }
                        }
                    }

                    if (statusFilter == 1 && hasInstalled)
                    {
                        filtered.Add(grp);
                    }
                    else if (statusFilter == 2 && !hasInstalled)
                    {
                        filtered.Add(grp);
                    }
                    else if (statusFilter == 3 && hasUpdate)
                    {
                        filtered.Add(grp);
                    }
                }
                return filtered;
            }

            return result;
        }

        public static void GetStatusCounts(string authorFilter, string searchFilter, string languageFilter, out int countAll, out int countInstalled, out int countNotInstalled, out int countUpdates)
        {
            List<CloudModGroup> all = GetGroupedItems(authorFilter, searchFilter, languageFilter, 0);
            countAll = all.Count;
            countInstalled = 0;
            countNotInstalled = 0;
            countUpdates = 0;

            for (int i = 0; i < all.Count; i++)
            {
                CloudModGroup grp = all[i];
                bool hasInst = false;
                bool hasUpd = false;
                for (int v = 0; v < grp.Versions.Count; v++)
                {
                    if (grp.Versions[v].IsInstalled)
                    {
                        hasInst = true;
                        if (grp.Versions[v].HasUpdate) hasUpd = true;
                    }
                }
                if (hasInst) countInstalled++;
                else countNotInstalled++;
                if (hasUpd) countUpdates++;
            }
        }

        public static void OpenTranslationsFolderInExplorer()
        {
            try
            {
                string dir = RUMLFolderManager.GetExternalTranslationsDir();
                if (Directory.Exists(dir))
                {
                    Application.OpenURL("file://" + dir.Replace('\\', '/'));
                }
            }
            catch (Exception ex)
            {
                Log.Error("[RUML] Failed to open translations folder: " + ex);
            }
        }

        public static void RefreshLocalState(ModContentPack content)
        {
            lock (stateLock)
            {
                RefreshLocalStateLocked(content);
            }
        }

        private static void RefreshLocalStateLocked(ModContentPack content)
        {
            string extDir = RUMLFolderManager.GetExternalTranslationsDir();

            for (int i = 0; i < Items.Count; i++)
            {
                CloudTranslationItem item = Items[i];
                string targetDir = Path.Combine(Path.Combine(extDir, item.ModFolder), item.AuthorFolder);
                item.IsInstalled = Directory.Exists(targetDir);
                item.HasUpdate = false;
                item.LocalVersion = "";
                item.LocalHash = "";

                if (item.IsInstalled)
                {
                    string infoPath = Path.Combine(targetDir, "info.json");
                    if (File.Exists(infoPath))
                    {
                        try
                        {
                            using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(infoPath)))
                            {
                                JsonElement root = doc.RootElement;
                                item.LocalVersion = GetJsonString(root, "version");
                                item.LocalHash = GetJsonString(root, "hash");
                                string locLang = GetJsonString(root, "language");
                                if (!string.IsNullOrEmpty(locLang)) item.Language = locLang;
                            }
                        }
                        catch (Exception jex)
                        {
                            Log.Warning("[RUML] Failed to parse installed pack meta " + infoPath + ": " + jex.Message);
                        }
                    }

                    if (!string.IsNullOrEmpty(item.Hash) && !string.IsNullOrEmpty(item.LocalHash))
                    {
                        item.HasUpdate = !string.Equals(item.Hash, item.LocalHash, StringComparison.OrdinalIgnoreCase);
                    }
                    else if (!string.IsNullOrEmpty(item.Version) && !string.IsNullOrEmpty(item.LocalVersion))
                    {
                        item.HasUpdate = CompareVersions(item.Version, item.LocalVersion) > 0;
                    }
                }

                item.IsTargetModActive = false;
                foreach (ModContentPack running in LoadedModManager.RunningMods)
                {
                    if (string.Equals(running.PackageIdPlayerFacing, item.PackageId, StringComparison.OrdinalIgnoreCase))
                    {
                        item.IsTargetModActive = true;
                        break;
                    }
                }
            }
        }

        public static void SaveInstalledMeta(string targetDir, CloudTranslationItem item)
        {
            if (string.IsNullOrEmpty(targetDir) || item == null) return;
            try
            {
                string infoPath = Path.Combine(targetDir, "info.json");
                var meta = new Dictionary<string, string>
                {
                    { "packageId", item.PackageId ?? "" },
                    { "version", item.Version ?? "1.0.0" },
                    { "hash", item.Hash ?? "" },
                    { "author", item.Author ?? "" },
                    { "language", item.Language ?? "Russian" },
                    { "description", item.Description ?? "" }
                };
                string json = JsonSerializer.Serialize(meta, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
                File.WriteAllText(infoPath, json, Encoding.UTF8);
            }
            catch (Exception ex)
            {
                Log.Warning("[RUML] Failed to save info.json meta: " + ex);
            }
        }

        public static void FetchManifestAsync(string url, ModContentPack content, Action onComplete = null)
        {
            if (IsBusy) return;
            IsBusy = true;
            StatusMessage = (string)"RUML_StatusLoadingCatalog".Translate();

            ThreadPool.QueueUserWorkItem(delegate(object state)
            {
                try
                {
                    List<CloudTranslationItem> parsed;
                    if (TryFetchManifest(url, out parsed))
                    {
                        Items = parsed;
                        InvalidateCache();
                        StatusMessage = (string)"RUML_StatusCatalogLoaded".Translate(Items.Count);
                    }
                    else
                    {
                        StatusMessage = (string)"RUML_StatusManifestEmpty".Translate();
                    }
                }
                catch (Exception ex)
                {
                    StatusMessage = (string)"RUML_StatusGitHubError".Translate(ex.Message);
                    Log.Warning("[RUML] Failed to fetch manifest from " + url + ": " + ex);

                    if (Items.Count == 0)
                    {
                        InvalidateCache();
                    }
                }
                finally
                {
                    IsBusy = false;
                    RefreshLocalState(content);
                    if (onComplete != null)
                    {
                        Action cb = onComplete;
                        LongEventHandler.ExecuteWhenFinished(delegate() { cb(); });
                    }
                }
            });
        }

        private static readonly string[] RiskyPackExtensions = new string[]
        {
            ".dll", ".exe", ".bat", ".cmd", ".ps1", ".vbs", ".so", ".dylib", ".msi", ".com", ".scr", ".jar", ".sh", ".py"
        };

        // Single extraction path for single install and batch update: Zip Slip guard,
        // risky-extension blocklist, Windows MAX_PATH filename guard, and auto-flatten
        // of a redundant root folder. (Phase 1 dedup: the batch copy previously lacked
        // the MAX_PATH guard and the .jar/.sh/.py blocklist entries.)
        private static void ExtractPackZip(string tempZip, string targetDir)
        {
            Directory.CreateDirectory(targetDir);
            string canonicalTarget = Path.GetFullPath(targetDir);
            if (!canonicalTarget.EndsWith(Path.DirectorySeparatorChar.ToString()))
            {
                canonicalTarget += Path.DirectorySeparatorChar;
            }

            using (ZipArchive archive = ZipFile.OpenRead(tempZip))
            {
                for (int e = 0; e < archive.Entries.Count; e++)
                {
                    ZipArchiveEntry entry = archive.Entries[e];
                    string entryRelPath = entry.FullName.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
                    string fullDestPath = Path.GetFullPath(Path.Combine(canonicalTarget, entryRelPath));

                    // Security Check 1: Path Traversal (Zip Slip) Protection
                    if (!fullDestPath.StartsWith(canonicalTarget, StringComparison.OrdinalIgnoreCase))
                    {
                        Log.Error("[RUML Security] Blocked Zip Slip attempt: entry '" + entry.FullName + "' targets outside of target folder!");
                        continue;
                    }

                    // Security Check 2: Disallow executable and binary files in translation packs
                    string ext = Path.GetExtension(fullDestPath).ToLowerInvariant();
                    bool risky = false;
                    for (int r = 0; r < RiskyPackExtensions.Length; r++)
                    {
                        if (ext == RiskyPackExtensions[r]) { risky = true; break; }
                    }
                    if (risky)
                    {
                        Log.Error("[RUML Security] Blocked dangerous file in translation pack: '" + entry.FullName + "'");
                        continue;
                    }

                    if (string.IsNullOrEmpty(entry.Name))
                    {
                        if (!Directory.Exists(fullDestPath))
                        {
                            Directory.CreateDirectory(fullDestPath);
                        }
                        continue;
                    }

                    string parentDir = Path.GetDirectoryName(fullDestPath);
                    if (!string.IsNullOrEmpty(parentDir) && !Directory.Exists(parentDir))
                    {
                        Directory.CreateDirectory(parentDir);
                    }

                    // Defense-in-depth: Windows MAX_PATH (260 chars) guard for non-longpath runtime
                    if (fullDestPath.Length >= 250 && !string.IsNullOrEmpty(parentDir))
                    {
                        string fnameOnly = Path.GetFileNameWithoutExtension(fullDestPath);
                        string extOnly = Path.GetExtension(fullDestPath);
                        int maxBaseLen = Math.Max(8, 245 - parentDir.Length - 1 - extOnly.Length);
                        if (fnameOnly.Length > maxBaseLen)
                        {
                            fnameOnly = fnameOnly.Substring(0, maxBaseLen);
                            fullDestPath = Path.Combine(parentDir, fnameOnly + extOnly);
                        }
                    }

                    entry.ExtractToFile(fullDestPath, true);
                }
            }

            // Auto-flatten if archive was packed with a redundant root folder (e.g. CombatExtended/Languages/...)
            try
            {
                string directLanguages = Path.Combine(targetDir, "Languages");
                if (!Directory.Exists(directLanguages))
                {
                    string[] subDirs = Directory.GetDirectories(targetDir);
                    if (subDirs.Length == 1)
                    {
                        string nestedLang = Path.Combine(subDirs[0], "Languages");
                        if (Directory.Exists(nestedLang))
                        {
                            string[] nestedFiles = Directory.GetFiles(subDirs[0]);
                            for (int f = 0; f < nestedFiles.Length; f++)
                            {
                                string dest = Path.Combine(targetDir, Path.GetFileName(nestedFiles[f]));
                                if (File.Exists(dest)) File.Delete(dest);
                                File.Move(nestedFiles[f], dest);
                            }
                            string[] nestedFolders = Directory.GetDirectories(subDirs[0]);
                            for (int d = 0; d < nestedFolders.Length; d++)
                            {
                                string dest = Path.Combine(targetDir, Path.GetFileName(nestedFolders[d]));
                                if (Directory.Exists(dest)) Directory.Delete(dest, true);
                                Directory.Move(nestedFolders[d], dest);
                            }
                            try { Directory.Delete(subDirs[0], true); } catch { /* best-effort cleanup of empty wrapper folder */ }
                        }
                    }
                }
            }
            catch (Exception fex)
            {
                Log.Warning("[RUML] Failed to auto-flatten translation pack in " + targetDir + ": " + fex.Message);
            }
        }

        public static void DownloadAndInstallAsync(CloudTranslationItem item, ModContentPack content, RUMLSettings settings, Action onComplete = null)
        {
            if (IsBusy || item == null || content == null) return;
            IsBusy = true;
            CurrentActionItem = item.Id;
            DownloadPercent = 0f;
            StatusMessage = (string)"RUML_StatusDownloading".Translate(item.ModName);

            ThreadPool.QueueUserWorkItem(delegate(object state)
            {
                string safeName = (item.ModFolder + "_" + item.AuthorFolder).Replace("/", "_").Replace("\\", "_");
                string tempZip = Path.Combine(Path.GetTempPath(), "RUML_" + safeName + "_" + Guid.NewGuid().ToString("N") + ".zip");
                try
                {
                    DownloadFileWithProgress(item.DownloadUrl, tempZip, true);

                    StatusMessage = (string)"RUML_StatusUnpacking".Translate();
                    string extDir = RUMLFolderManager.GetExternalTranslationsDir();
                    string targetDir = Path.Combine(Path.Combine(extDir, item.ModFolder), item.AuthorFolder);

                    if (Directory.Exists(targetDir))
                    {
                        Directory.Delete(targetDir, true);
                    }
                    Directory.CreateDirectory(targetDir);

                    ExtractPackZip(tempZip, targetDir);

                    RUMLFolderManager.EnsureUniquePackFileNames();
                    SaveInstalledMeta(targetDir, item);
                    RUMLFolderManager.InvalidateCache();
                    item.IsInstalled = true;
                    item.LocalVersion = item.Version;
                    item.LocalHash = item.Hash;
                    item.HasUpdate = false;

                    // Ensure mod folder is enabled in settings and this author is selected
                    settings.SetModEnabled(item.ModFolder, true);
                    settings.SetSelectedAuthor(item.ModFolder, item.AuthorFolder);

                    bool manualMode = settings != null && settings.manualApplyMode;
                    LongEventHandler.ExecuteWhenFinished(delegate()
                    {
                        bool pending = RUMLFolderManager.ApplyAndMarkPending(content, settings);
                        if (pending)
                        {
                            Messages.Message((string)"RUML_MsgDownloadedPending".Translate(item.ModName), MessageTypeDefOf.NeutralEvent, false);
                        }
                    });
                    StatusMessage = manualMode
                        ? (string)"RUML_StatusDownloadedPending".Translate(item.ModName)
                        : (string)"RUML_StatusDownloadedApplied".Translate(item.ModName, item.Author);
                }
                catch (Exception ex)
                {
                    StatusMessage = (string)"RUML_StatusInstallError".Translate(ex.Message);
                    Log.Error("[RUML] Failed to install cloud translation: " + ex);
                }
                finally
                {
                    try
                    {
                        if (File.Exists(tempZip)) File.Delete(tempZip);
                    }
                    catch { /* best-effort temp zip cleanup */ }

                    IsBusy = false;
                    CurrentActionItem = "";
                    RefreshLocalState(content);
                    if (onComplete != null)
                    {
                        Action cb = onComplete;
                        LongEventHandler.ExecuteWhenFinished(delegate() { cb(); });
                    }
                }
            });
        }

        public static void CheckUpdatesAsync(string url, ModContentPack content, Action<int> onComplete = null)
        {
            if (IsBusy) return;
            IsBusy = true;
            StatusMessage = (string)"RUML_StatusCheckingUpdates".Translate();

            ThreadPool.QueueUserWorkItem(delegate(object state)
            {
                int updatesCount = 0;
                try
                {
                    List<CloudTranslationItem> parsed;
                    if (TryFetchManifest(url, out parsed))
                    {
                        Items = parsed;
                    }
                    RefreshLocalState(content);
                    for (int i = 0; i < Items.Count; i++)
                    {
                        if (Items[i].IsInstalled && Items[i].HasUpdate)
                        {
                            updatesCount++;
                        }
                    }

                    if (updatesCount > 0)
                    {
                        StatusMessage = (string)"RUML_StatusUpdatesFound".Translate(updatesCount);
                    }
                    else
                    {
                        StatusMessage = (string)"RUML_StatusAllUpToDate".Translate();
                    }
                }
                catch (Exception ex)
                {
                    StatusMessage = (string)"RUML_StatusCheckError".Translate(ex.Message);
                    Log.Warning("[RUML] Failed to check updates: " + ex);
                }
                finally
                {
                    IsBusy = false;
                    RefreshLocalState(content);
                    LongEventHandler.ExecuteWhenFinished(delegate()
                    {
                        if (updatesCount > 0)
                        {
                            Messages.Message((string)"RUML_MsgUpdatesFound".Translate(updatesCount), MessageTypeDefOf.NeutralEvent, false);
                        }
                        else
                        {
                            Messages.Message((string)"RUML_MsgAllUpToDate".Translate(), MessageTypeDefOf.PositiveEvent, false);
                        }
                        if (onComplete != null)
                        {
                            onComplete(updatesCount);
                        }
                    });
                }
            });
        }

        // Installed + enabled (+ optionally only those with a newer manifest version),
        // restricted to the author selected in settings for each mod.
        private static List<CloudTranslationItem> SelectForUpdate(RUMLSettings settings, bool outdatedOnly)
        {
            List<CloudTranslationItem> toUpdate = new List<CloudTranslationItem>();
            for (int i = 0; i < Items.Count; i++)
            {
                CloudTranslationItem it = Items[i];
                if (!it.IsInstalled || !settings.IsModEnabled(it.ModFolder)) continue;
                if (outdatedOnly && !it.HasUpdate) continue;
                string selAuthor = settings.GetSelectedAuthor(it.ModFolder);
                if (string.IsNullOrEmpty(selAuthor) || string.Equals(it.AuthorFolder, selAuthor, StringComparison.OrdinalIgnoreCase))
                {
                    toUpdate.Add(it);
                }
            }
            return toUpdate;
        }

        public static void UpdateOutdatedOnlyAsync(ModContentPack content, RUMLSettings settings, Action onComplete = null)
        {
            if (IsBusy || content == null || settings == null) return;

            if (Items.Count == 0)
            {
                StatusMessage = (string)"RUML_StatusLoadingCatalogBeforeUpdate".Translate();
                FetchManifestAsync(settings.cloudManifestUrl, content, delegate()
                {
                    UpdateOutdatedOnlyAsync(content, settings, onComplete);
                });
                return;
            }

            List<CloudTranslationItem> toUpdate = SelectForUpdate(settings, true);

            if (toUpdate.Count == 0)
            {
                StatusMessage = (string)"RUML_StatusActiveUpToDate".Translate();
                Messages.Message((string)"RUML_MsgActiveUpToDate".Translate(), MessageTypeDefOf.PositiveEvent, false);
                return;
            }

            ExecuteBatchInstall(toUpdate, content, settings, onComplete,
                "RUML_StatusPreparingUpdate", "RUML_StatusUpdatingItem", "RUML_StatusUpdatedCount",
                "RUML_MsgUpdatedPending", "RUML_MsgUpdatedApplied", false, 0);
        }

        public static void UpdateAllActiveAsync(ModContentPack content, RUMLSettings settings, Action onComplete = null)
        {
            if (IsBusy || content == null || settings == null) return;

            if (Items.Count == 0)
            {
                StatusMessage = (string)"RUML_StatusLoadingCatalogBeforeUpdate".Translate();
                FetchManifestAsync(settings.cloudManifestUrl, content, delegate()
                {
                    UpdateAllActiveAsync(content, settings, onComplete);
                });
                return;
            }

            List<CloudTranslationItem> toUpdate = SelectForUpdate(settings, false);

            if (toUpdate.Count == 0)
            {
                StatusMessage = (string)"RUML_StatusNoActiveTranslations".Translate();
                Messages.Message((string)"RUML_MsgNoActiveTranslations".Translate(), MessageTypeDefOf.NeutralEvent, false);
                return;
            }

            ExecuteBatchInstall(toUpdate, content, settings, onComplete,
                "RUML_StatusPreparingUpdate", "RUML_StatusUpdatingItem", "RUML_StatusUpdatedCount",
                "RUML_MsgUpdatedPending", "RUML_MsgUpdatedApplied", false, 0);
        }

        // One version per group: selected author in settings wins, then the installed
        // version (refresh), then the first catalog version. Groups whose picked
        // version is installed and up to date are skipped (counted).
        private static List<CloudTranslationItem> SelectForDownloadAll(List<CloudModGroup> groups, RUMLSettings settings, out int skippedUpToDate)
        {
            skippedUpToDate = 0;
            List<CloudTranslationItem> toDownload = new List<CloudTranslationItem>();
            for (int g = 0; g < groups.Count; g++)
            {
                List<CloudTranslationItem> versions = groups[g].Versions;
                if (versions == null || versions.Count == 0) continue;

                CloudTranslationItem picked = null;
                string selAuthor = settings.GetSelectedAuthor(versions[0].ModFolder);
                if (!string.IsNullOrEmpty(selAuthor))
                {
                    for (int v = 0; v < versions.Count; v++)
                    {
                        if (string.Equals(versions[v].AuthorFolder, selAuthor, StringComparison.OrdinalIgnoreCase))
                        {
                            picked = versions[v];
                            break;
                        }
                    }
                }
                if (picked == null)
                {
                    for (int v = 0; v < versions.Count; v++)
                    {
                        if (versions[v].IsInstalled)
                        {
                            picked = versions[v];
                            break;
                        }
                    }
                }
                if (picked == null) picked = versions[0];

                if (picked.IsInstalled && !picked.HasUpdate)
                {
                    skippedUpToDate++;
                    continue;
                }
                toDownload.Add(picked);
            }
            return toDownload;
        }

        public static void DownloadAllFilteredAsync(ModContentPack content, RUMLSettings settings, string authorFilter, string searchFilter, string languageFilter, int statusFilter, Action onComplete = null)
        {
            if (IsBusy || content == null || settings == null) return;

            if (Items.Count == 0)
            {
                StatusMessage = (string)"RUML_StatusLoadingCatalogBeforeUpdate".Translate();
                FetchManifestAsync(settings.cloudManifestUrl, content, delegate()
                {
                    DownloadAllFilteredAsync(content, settings, authorFilter, searchFilter, languageFilter, statusFilter, onComplete);
                });
                return;
            }

            List<CloudModGroup> groups = GetGroupedItems(authorFilter, searchFilter, languageFilter, statusFilter);
            int skipped = 0;
            List<CloudTranslationItem> toDownload = SelectForDownloadAll(groups, settings, out skipped);

            if (toDownload.Count == 0)
            {
                StatusMessage = (string)"RUML_StatusNothingToDownload".Translate();
                Messages.Message((string)"RUML_MsgNothingToDownload".Translate(), MessageTypeDefOf.NeutralEvent, false);
                return;
            }

            ExecuteBatchInstall(toDownload, content, settings, onComplete,
                "RUML_StatusPreparingDownloadAll", "RUML_StatusDownloadingItem", "RUML_StatusDownloadedCount",
                "RUML_MsgDownloadedAllPending", "RUML_MsgDownloadedAllApplied", true, skipped);
        }

        // Shared batch installer for update flows and bulk download. Message keys are
        // passed in; the done/msg keys receive (success, totalPlanned, skipped) and
        // (success, skipped) respectively — update keys only use the first args.
        private static void ExecuteBatchInstall(List<CloudTranslationItem> toUpdate, ModContentPack content, RUMLSettings settings, Action onComplete,
            string preparingStatusKey, string itemStatusKey, string doneStatusKey, string msgPendingKey, string msgAppliedKey, bool enableDownloaded, int skippedCount)
        {
            IsBusy = true;
            DownloadPercent = 0f;
            StatusMessage = (string)preparingStatusKey.Translate(toUpdate.Count);

            ThreadPool.QueueUserWorkItem(delegate(object state)
            {
                int successCount = 0;
                string extDir = RUMLFolderManager.GetExternalTranslationsDir();

                for (int i = 0; i < toUpdate.Count; i++)
                {
                    CloudTranslationItem item = toUpdate[i];
                    bool wasInstalled = item.IsInstalled;
                    CurrentActionItem = item.Id;
                    DownloadPercent = (float)i / toUpdate.Count * 100f;
                    StatusMessage = (string)itemStatusKey.Translate(i + 1, toUpdate.Count, item.ModName);

                    string safeName = (item.ModFolder + "_" + item.AuthorFolder).Replace("/", "_").Replace("\\", "_");
                    string tempZip = Path.Combine(Path.GetTempPath(), "RUML_upd_" + safeName + "_" + Guid.NewGuid().ToString("N") + ".zip");
                    try
                    {
                        DownloadFileWithProgress(item.DownloadUrl, tempZip, false);

                        string targetDir = Path.Combine(Path.Combine(extDir, item.ModFolder), item.AuthorFolder);
                        if (Directory.Exists(targetDir))
                        {
                            Directory.Delete(targetDir, true);
                        }
                        Directory.CreateDirectory(targetDir);

                        ExtractPackZip(tempZip, targetDir);

                        SaveInstalledMeta(targetDir, item);
                        item.IsInstalled = true;
                        item.LocalVersion = item.Version;
                        item.LocalHash = item.Hash;
                        item.HasUpdate = false;
                        if (enableDownloaded && !wasInstalled)
                        {
                            settings.SetModEnabled(item.ModFolder, true);
                            settings.SetSelectedAuthor(item.ModFolder, item.AuthorFolder);
                        }
                        successCount++;
                    }
                    catch (Exception ex)
                    {
                        Log.Error("[RUML] Failed to update " + item.ModName + ": " + ex);
                    }
                    finally
                    {
                        try { if (File.Exists(tempZip)) File.Delete(tempZip); } catch { /* best-effort temp cleanup */ }
                    }
                }

                RUMLFolderManager.EnsureUniquePackFileNames();

                DownloadPercent = 100f;
                CurrentActionItem = "";
                IsBusy = false;
                StatusMessage = (string)doneStatusKey.Translate(successCount, toUpdate.Count, skippedCount);
                RUMLFolderManager.InvalidateCache();

                LongEventHandler.ExecuteWhenFinished(delegate()
                {
                    bool pending = RUMLFolderManager.ApplyAndMarkPending(content, settings);
                    RefreshLocalState(content);
                    Messages.Message(pending
                        ? (string)msgPendingKey.Translate(successCount, skippedCount)
                        : (string)msgAppliedKey.Translate(successCount, skippedCount),
                        MessageTypeDefOf.PositiveEvent, false);
                    if (onComplete != null)
                    {
                        onComplete();
                    }
                });
            });
        }

        public static void Uninstall(CloudTranslationItem item, ModContentPack content, RUMLSettings settings)
        {
            if (item == null || content == null) return;
            RUMLFolderManager.DeleteAuthorTranslation(item.ModFolder, item.AuthorFolder, content, settings);
            item.IsInstalled = false;
            StatusMessage = (string)"RUML_StatusUninstalled".Translate(item.ModName, item.Author);
            RefreshLocalState(content);
        }

        public static string ExportSampleManifest()
        {
            string desk = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string file = Path.Combine(desk, "RUML_manifest_template.json");

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("[");
            sb.AppendLine("  {");
            sb.AppendLine("    \"id\": \"community.modname\",");
            sb.AppendLine("    \"modName\": \"Название Мода\",");
            sb.AppendLine("    \"packageId\": \"author.modpackageid\",");
            sb.AppendLine("    \"author\": \"Ваш Nickname\",");
            sb.AppendLine("    \"language\": \"Russian\",");
            sb.AppendLine("    \"version\": \"1.0.0\",");
            sb.AppendLine("    \"downloadUrl\": \"https://raw.githubusercontent.com/USER/REPO/main/packs/ModName/Author/ModName.zip\",");
            sb.AppendLine("    \"description\": \"Описание перевода, версия мода и примечания\",");
            sb.AppendLine("    \"modFolder\": \"ModFolder\",");
            sb.AppendLine("    \"authorFolder\": \"AuthorFolder\",");
            sb.AppendLine("    \"targetFolder\": \"ModFolder/AuthorFolder\"");
            sb.AppendLine("  }");
            sb.AppendLine("]");

            File.WriteAllText(file, sb.ToString(), Encoding.UTF8);
            return file;
        }

        public static List<CloudTranslationItem> ParseManifestJson(string json)
        {
            List<CloudTranslationItem> list = new List<CloudTranslationItem>();
            if (string.IsNullOrEmpty(json)) return list;

            try
            {
                using (JsonDocument doc = JsonDocument.Parse(json))
                {
                    if (doc.RootElement.ValueKind != JsonValueKind.Array) return list;
                    foreach (JsonElement el in doc.RootElement.EnumerateArray())
                    {
                        if (el.ValueKind != JsonValueKind.Object) continue;
                        CloudTranslationItem item = new CloudTranslationItem();
                        item.Id = GetJsonString(el, "id");
                        item.ModName = GetJsonString(el, "modName");
                        item.PackageId = GetJsonString(el, "packageId");
                        item.Author = GetJsonString(el, "author");
                        item.Language = RUMLFolderManager.NormalizeLanguageName(GetJsonString(el, "language"));
                        if (string.IsNullOrEmpty(item.Language)) item.Language = "Russian";
                        item.Version = GetJsonString(el, "version");
                        item.Hash = GetJsonString(el, "hash");
                        item.DownloadUrl = GetJsonString(el, "downloadUrl");
                        item.Description = GetJsonString(el, "description");
                        item.TargetFolder = GetJsonString(el, "targetFolder");
                        item.ModFolder = GetJsonString(el, "modFolder");
                        item.AuthorFolder = GetJsonString(el, "authorFolder");

                        if (string.IsNullOrEmpty(item.ModFolder)) item.ModFolder = item.ModName;
                        if (string.IsNullOrEmpty(item.AuthorFolder)) item.AuthorFolder = item.Author;
                        if (string.IsNullOrEmpty(item.TargetFolder))
                        {
                            item.TargetFolder = item.ModFolder + "/" + item.AuthorFolder;
                        }

                        if (!string.IsNullOrEmpty(item.ModName) && !string.IsNullOrEmpty(item.DownloadUrl))
                        {
                            list.Add(item);
                        }
                    }
                }
            }
            catch (Exception jex)
            {
                Log.Warning("[RUML] Failed to parse manifest JSON: " + jex.Message);
            }
            return list;
        }

        private static string GetJsonString(JsonElement obj, string key)
        {
            JsonElement value;
            if (obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(key, out value) && value.ValueKind == JsonValueKind.String)
            {
                return (value.GetString() ?? "").Trim();
            }
            return "";
        }

        /// <summary>Reads one string field from a whole JSON document text (used for info.json files).</summary>
        public static string ExtractJsonField(string jsonText, string key)
        {
            if (string.IsNullOrEmpty(jsonText)) return "";
            try
            {
                using (JsonDocument doc = JsonDocument.Parse(jsonText))
                {
                    return GetJsonString(doc.RootElement, key);
                }
            }
            catch (Exception jex)
            {
                Log.Warning("[RUML] Failed to parse JSON while reading field '" + key + "': " + jex.Message);
                return "";
            }
        }

        /// <summary>Numeric segment compare: "1.10.0" &gt; "1.9.0", "1.1" == "1.1.0". Non-numeric segments compare as 0-prefixed digits.</summary>
        public static int CompareVersions(string a, string b)
        {
            if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return 0;
            string[] pa = (a ?? "").Split('.');
            string[] pb = (b ?? "").Split('.');
            int len = Math.Max(pa.Length, pb.Length);
            for (int i = 0; i < len; i++)
            {
                long va = i < pa.Length ? ParseVersionPart(pa[i]) : 0;
                long vb = i < pb.Length ? ParseVersionPart(pb[i]) : 0;
                if (va != vb) return va.CompareTo(vb);
            }
            return 0;
        }

        private static long ParseVersionPart(string part)
        {
            if (string.IsNullOrEmpty(part)) return 0;
            int digits = 0;
            while (digits < part.Length && char.IsDigit(part[digits])) digits++;
            if (digits == 0) return 0;
            long value;
            return long.TryParse(part.Substring(0, digits), out value) ? value : 0;
        }
    }
}
