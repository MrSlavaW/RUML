using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;
using RimWorld;

namespace RUML
{
    public static class RUMLUI
    {
        public static readonly Color ColorAccentGreen = new Color(0.2f, 0.95f, 0.45f, 1f);
        public static readonly Color ColorButtonGreen = new Color(0.2f, 0.9f, 0.5f, 1f);
        public static readonly Color ColorAccentGold = new Color(1f, 0.85f, 0.2f, 1f);
        public static readonly Color ColorDestructiveRed = new Color(1f, 0.4f, 0.4f, 1f);
        public static readonly Color ColorActiveTab = new Color(0.3f, 0.8f, 1f, 1f);
        public static readonly Color ColorCardBg = new Color(0.12f, 0.12f, 0.12f, 0.45f);
        public static readonly Color ColorCardBgAlt = new Color(0.15f, 0.15f, 0.15f, 0.45f);

        public static void DrawSearchBar(Rect rect, ref string query)
        {
            bool hasText = !string.IsNullOrEmpty(query);
            float clearBtnW = 28f;
            Rect textRect = hasText ? new Rect(rect.x, rect.y, rect.width - clearBtnW - 4f, rect.height) : rect;
            query = Widgets.TextField(textRect, query);

            if (hasText)
            {
                Rect clearRect = new Rect(rect.xMax - clearBtnW, rect.y, clearBtnW, rect.height);
                Color prevCol = GUI.color;
                GUI.color = new Color(0.85f, 0.85f, 0.85f, 1f);
                if (Widgets.ButtonText(clearRect, "✕"))
                {
                    query = "";
                }
                GUI.color = prevCol;
                string tip = (string)"RUML_ClearSearchTooltip".Translate();
                TooltipHandler.TipRegion(clearRect, tip);
            }
        }

        public static void DrawStatusRibbon(Rect rect)
        {
            string sText;
            if (RUMLCloudManager.IsBusy)
            {
                sText = "<color=yellow>" + RUMLCloudManager.StatusMessage + " (" + RUMLCloudManager.DownloadPercent.ToString("F0") + "%)</color>";
            }
            else if (RUMLFolderManager.hasPendingChanges)
            {
                sText = "<color=#FFD700>• " + ((string)"RUML_ApplyPending".Translate()) + "</color>";
            }
            else
            {
                string statusText = string.IsNullOrEmpty(RUMLCloudManager.StatusMessage) ? (string)"RUML_StatusReady".Translate() : RUMLCloudManager.StatusMessage;
                sText = "<color=#80D0FF>" + statusText + "</color>";
            }
            Widgets.Label(rect, sText);
        }

        public static void DrawBottomApplyBar(Rect inRect, ModContentPack content, RUMLSettings settings)
        {
            Rect bottomRect = new Rect(inRect.x, inRect.yMax - 36f, inRect.width, 34f);
            Color prevApplyCol = GUI.color;
            if (RUMLFolderManager.hasPendingChanges)
            {
                GUI.color = ColorAccentGreen;
            }
            string btnText = RUMLFolderManager.hasPendingChanges
                ? ((string)"RUML_ApplyPending".Translate())
                : ((string)"RUML_Apply".Translate());
            if (Widgets.ButtonText(bottomRect, btnText))
            {
                RUMLFolderManager.ApplyFilter(content, settings);
                RUMLFolderManager.ReloadLanguage();
            }
            GUI.color = prevApplyCol;
        }
    }

    public class RUMLMod : Mod
    {
        public static RUMLSettings Settings;
        public static RUMLMod Instance;

        public RUMLState State { get; private set; }

        // Single source for Ludeon (core + DLC) packageIds. Detector builds its ignore-set on top of this.
        public static readonly string[] LudeonPackageIds = new string[]
        {
            "ludeon.rimworld",
            "ludeon.rimworld.royalty",
            "ludeon.rimworld.ideology",
            "ludeon.rimworld.biotech",
            "ludeon.rimworld.anomaly",
            "ludeon.rimworld.odyssey"
        };

        /// <summary>PackageIds RUML has a translation for, derived from the cloud catalog
        /// (manifest carries packageId per pack — no hardcoded folder->packageId table).</summary>
        public static HashSet<string> GetRumlKnownPackageIds()
        {
            HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (RUMLCloudManager.Items != null)
            {
                for (int i = 0; i < RUMLCloudManager.Items.Count; i++)
                {
                    string pid = RUMLCloudManager.Items[i].PackageId;
                    if (!string.IsNullOrEmpty(pid)) set.Add(pid);
                }
            }
            return set;
        }

        public RUMLMod(ModContentPack content) : base(content)
        {
            Instance = this;
            Settings = GetSettings<RUMLSettings>();
            State = new RUMLState { Content = content, Settings = Settings };
            RUMLFolderManager.CurrentSettings = Settings;
            RUMLFolderManager.Changed += OnFolderCacheInvalidated;
            RUMLFolderManager.Initialize(content, Settings);

            // Optional Harmony patch for hardcoded UI literals in IsekaiOverkill.
            // Reflection-guarded: OverkillPatcher is only invoked when both the
            // Harmony and IsekaiOverkill assemblies are actually loaded, so RUML
            // keeps working on installs without either.
            try
            {
                bool hasHarmony = AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == "0Harmony");
                bool hasOverkill = AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == "IsekaiOverkill");
                if (hasHarmony && hasOverkill)
                {
                    Type patcher = typeof(RUMLMod).Assembly.GetType("RUML.OverkillPatcher");
                    patcher?.GetMethod("TryApply")?.Invoke(null, null);
                }
            }
            catch (Exception pex)
            {
                Log.Warning("[RUML] Overkill string patch hook failed: " + pex.Message);
            }

            // Initialize default audit selection on first launch
            if (!Settings.auditInitialized)
            {
                InitDefaultAuditSelection(Settings);
                Settings.auditInitialized = true;
            }

            RUMLCloudManager.RefreshLocalState(content);
        }

        private void OnFolderCacheInvalidated()
        {
            if (State != null) State.InvalidateCaches();
        }

        public static void InitDefaultAuditSelection(RUMLSettings settings)
        {
            List<string> pids = new List<string>();
            if (LoadedModManager.RunningMods != null)
            {
                foreach (ModContentPack m in LoadedModManager.RunningMods)
                {
                    if (m != null && !IsVanillaOrDlc(m.PackageIdPlayerFacing))
                    {
                        pids.Add(m.PackageIdPlayerFacing);
                    }
                }
            }
            settings.SelectAuditMods(pids);
        }

        public static bool IsVanillaOrDlc(string pid)
        {
            if (string.IsNullOrEmpty(pid)) return false;
            for (int i = 0; i < LudeonPackageIds.Length; i++)
            {
                if (string.Equals(pid, LudeonPackageIds[i], StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        public static string GetModDisplayName(ModContentPack mod)
        {
            if (mod == null) return "";
            string pid = mod.PackageIdPlayerFacing ?? "";
            string l = pid.ToLower();
            if (l.Equals("ludeon.rimworld")) return "Core";
            if (l.Equals("ludeon.rimworld.royalty")) return "Royalty";
            if (l.Equals("ludeon.rimworld.ideology")) return "Ideology";
            if (l.Equals("ludeon.rimworld.biotech")) return "Biotech";
            if (l.Equals("ludeon.rimworld.anomaly")) return "Anomaly";
            if (l.Equals("ludeon.rimworld.odyssey")) return "Odyssey";
            if (!string.IsNullOrEmpty(mod.Name)) return mod.Name;
            return pid;
        }

        public override string SettingsCategory()
        {
            return (string)"RUML_SettingsCategory".Translate();
        }

        public override void DoSettingsWindowContents(Rect inRect)
        {
            if (!State.autoCheckUpdatesTriggered)
            {
                State.autoCheckUpdatesTriggered = true;
                if (RUMLCloudManager.Items.Count == 0 && !RUMLCloudManager.IsBusy)
                {
                    RUMLCloudManager.FetchManifestAsync(State.Settings.cloudManifestUrl, State.Content);
                }
            }

            // Main Navigation Header (4 Tabs)
            int installedCount = RUMLFolderManager.GetAllInstalledMods().Count;
            int cloudCount = RUMLCloudManager.Items != null ? RUMLCloudManager.Items.Count : 0;

            string tab0Title = (string)"RUML_TabInstalled".Translate(installedCount);
            string tab1Title = (string)"RUML_TabAuditor".Translate();
            string tab2Title = cloudCount > 0
                ? ((string)"RUML_TabCatalogCount".Translate(cloudCount))
                : ((string)"RUML_TabCatalog".Translate());
            string tab3Title = (string)"RUML_TabSettings".Translate();

            Rect tabRect = new Rect(inRect.x, inRect.y, inRect.width, 32f);
            float tabWidth = (inRect.width - 30f) / 4f;

            if (DrawTabButton(new Rect(tabRect.x, tabRect.y, tabWidth, 32f), tab0Title, State.currentMainTab == 0))
            {
                State.currentMainTab = 0;
            }
            if (DrawTabButton(new Rect(tabRect.x + tabWidth + 10f, tabRect.y, tabWidth, 32f), tab1Title, State.currentMainTab == 1))
            {
                State.currentMainTab = 1;
            }
            if (DrawTabButton(new Rect(tabRect.x + (tabWidth + 10f) * 2, tabRect.y, tabWidth, 32f), tab2Title, State.currentMainTab == 2))
            {
                State.currentMainTab = 2;
            }
            if (DrawTabButton(new Rect(tabRect.x + (tabWidth + 10f) * 3, tabRect.y, tabWidth, 32f), tab3Title, State.currentMainTab == 3))
            {
                State.currentMainTab = 3;
            }

            Rect contentRect = new Rect(inRect.x, inRect.y + 40f, inRect.width, inRect.height - 40f);

            if (State.currentMainTab == 0)
            {
                InstalledTabView.Draw(contentRect, State);
            }
            else if (State.currentMainTab == 1)
            {
                AuditTabView.Draw(contentRect, State);
            }
            else if (State.currentMainTab == 2)
            {
                CloudTabView.Draw(contentRect, State);
            }
            else
            {
                SettingsTabView.Draw(contentRect, State);
            }
        }

        public static bool DrawTabButton(Rect r, string label, bool active)
        {
            Color oldColor = GUI.color;
            if (active)
            {
                GUI.color = RUMLUI.ColorActiveTab;
            }
            bool clicked = Widgets.ButtonText(r, label);
            GUI.color = oldColor;
            return clicked;
        }
    }
}
