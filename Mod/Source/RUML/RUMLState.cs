using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace RUML
{
    /// <summary>All mutable UI state of the RUML settings window (scroll positions, filters,
    /// caches), formerly instance/static fields scattered on RUMLMod. One instance owned by
    /// RUMLMod and passed explicitly to the tab views (refactoring phase 3).</summary>
    public class RUMLState
    {
        public ModContentPack Content;
        public RUMLSettings Settings;

        public Vector2 modsScrollPos = Vector2.zero;
        public Vector2 auditModsScrollPos = Vector2.zero;
        public Vector2 auditResultsScrollPos = Vector2.zero;
        public Vector2 cloudScrollPos = Vector2.zero;
        public Vector2 settingsScrollPos = Vector2.zero;

        public string modsSearchFilter = "";
        public string auditSearchFilter = "";
        public string auditResultSearchFilter = "";
        public string cloudSearchFilter = "";
        public string cloudAuthorFilter = "";
        public string cloudLanguageFilter = "auto";
        public int cloudStatusFilter = 0; // 0: All, 1: Installed, 2: Not Installed, 3: Updates
        public Dictionary<string, int> selectedAuthorIndexByMod = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        public List<ModAuditReport> lastAuditReports = null;
        public int currentMainTab = 0; // 0: Built-in Mods, 1: Auditor, 2: GitHub Cloud
        public int auditSubTab = 0;    // 0: Select Active Mods, 1: Audit Results
        public int auditCategoryFilter = 0; // 0: All, 1: None, 2: Built-in, 3: External Mod, 4: RUML, 5: Translation Packs
        public int auditResultMode = 0; // 0: All, 1: With Missing, 2: 100% Translated
        public string expandedAuditMod = "";
        public int expandedAuditCategoryFilter = 0; // 0: All, 1: Defs, 2: Keyed / Settings
        public bool autoCheckUpdatesTriggered = false;
        public bool auditRunning = false;

        // Caching structures for UI optimization (invalidated via FolderManager.Changed)
        public List<AuditSelectionModRow> cachedAuditSelectionRows = null;
        public int cachedAuditCountAll = 0;
        public int cachedAuditCountNoTrans = 0;
        public int cachedAuditCountBuiltIn = 0;
        public int cachedAuditCountExternal = 0;
        public int cachedAuditCountRuml = 0;
        public int cachedAuditCountTransMods = 0;

        public string lastAuditSearchFilter = null;
        public int lastAuditCategoryFilter = -1;
        public List<AuditSelectionModRow> cachedAuditFilteredRows = null;

        public string lastCloudAuthorFilter = null;
        public string lastCloudSearchFilter = null;
        public string lastCloudLangFilter = null;
        public int lastCloudStatusFilter = -1;
        public int lastCloudItemsCount = -1;
        public List<CloudModGroup> cachedCloudGroups = null;

        public void InvalidateCaches()
        {
            cachedAuditSelectionRows = null;
            cachedAuditFilteredRows = null;
            lastAuditSearchFilter = null;
            lastAuditCategoryFilter = -1;
            cachedCloudGroups = null;
            lastCloudStatusFilter = -1;
        }
    }

    public class AuditSelectionModRow
    {
        public ModContentPack mod;
        public string pid;
        public string displayName;
        public bool isRuml;
        public bool isVanilla;
        public bool isTransMod;
        public bool hasExternal;
        public bool hasBuiltIn;
        public string tag;
        public string builtInBadge;
        public string transBadge;
        public string fullTip;
    }
}
