using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;
using RimWorld;

namespace RUML
{

    // Tab 2: GitHub cloud catalog (extracted from RUMLMod, refactoring phase 3)
    public static class CloudTabView
    {
        public static void Draw(Rect inRect, RUMLState state)
        {
            // Row 1: Catalog Sync & Management Actions
            float btnH = 28f;
            float b1W = 160f; // Обновить каталог
            float b2W = 210f; // Обновить все активные
            float b3W = 210f; // Открыть папку переводов

            Rect b1 = new Rect(inRect.x, inRect.y, b1W, btnH);
            string updCatText = (string)"RUML_UpdateCatalog".Translate();
            if (Widgets.ButtonText(b1, updCatText))
            {
                RUMLCloudManager.FetchManifestAsync(state.Settings.cloudManifestUrl, state.Content);
            }
            TooltipHandler.TipRegion(b1, (string)"RUML_TipRefreshCatalog".Translate());

            Rect b4 = new Rect(b1.xMax + 10f, inRect.y, b2W, btnH);
            Color prevAllCol = GUI.color;
            GUI.color = RUMLUI.ColorButtonGreen;
            string updAllText = (string)"RUML_UpdateAllActive".Translate();
            if (Widgets.ButtonText(b4, updAllText))
            {
                RUMLCloudManager.UpdateAllActiveAsync(state.Content, state.Settings);
            }
            GUI.color = prevAllCol;
            TooltipHandler.TipRegion(b4, (string)"RUML_TipUpdateActiveNewer".Translate());

            Rect b5 = new Rect(b4.xMax + 10f, inRect.y, b2W, btnH);
            Color prevDlCol = GUI.color;
            GUI.color = RUMLUI.ColorButtonGreen;
            string dlAllText = (string)"RUML_DownloadAllFiltered".Translate();
            if (Widgets.ButtonText(b5, dlAllText))
            {
                string topLang = RUMLFolderManager.GetTargetLanguageFolder();
                string effFilterLangTop = (state.cloudLanguageFilter == "auto") ? topLang : state.cloudLanguageFilter;
                RUMLCloudManager.DownloadAllFilteredAsync(state.Content, state.Settings,
                    state.cloudAuthorFilter, state.cloudSearchFilter, effFilterLangTop, state.cloudStatusFilter);
            }
            GUI.color = prevDlCol;
            TooltipHandler.TipRegion(b5, (string)"RUML_TipDownloadAllFiltered".Translate());

            Rect b2 = new Rect(b5.xMax + 10f, inRect.y, b3W, btnH);
            string openTransDir = (string)"RUML_OpenTranslationsFolder".Translate();
            if (Widgets.ButtonText(b2, openTransDir))
            {
                RUMLCloudManager.OpenTranslationsFolderInExplorer();
            }
            TooltipHandler.TipRegion(b2, RUMLFolderManager.GetExternalTranslationsDir());

            Rect bSettings = new Rect(inRect.xMax - 150f, inRect.y, 150f, btnH);
            string settingsBtnText = (string)"RUML_CatalogSettings".Translate();
            if (Widgets.ButtonText(bSettings, settingsBtnText))
            {
                state.currentMainTab = 3;
            }
            TooltipHandler.TipRegion(bSettings, (string)"RUML_TipCatalogSettings".Translate());

            // Row 2: Status Message & Progress
            Rect statusR = new Rect(inRect.x, inRect.y + 34f, inRect.width, 24f);
            RUMLUI.DrawStatusRibbon(statusR);

            // Row 3: Search filter, Status filter, Language filter & Author dropdown
            float statusBtnW = 160f;
            float langBtnW = 180f;
            float authBtnW = 160f;
            float totalFilterBtnsW = statusBtnW + langBtnW + authBtnW + 30f;
            Rect searchR = new Rect(inRect.x, inRect.y + 62f, inRect.width - totalFilterBtnsW, 28f);
            RUMLUI.DrawSearchBar(searchR, ref state.cloudSearchFilter);

            string effLang = RUMLFolderManager.GetTargetLanguageFolder();
            string effFriendly = RUMLFolderManager.GetLanguageFriendlyName(effLang);

            // Status Filter Button (Все / Установленные / Не установленные / С обновлениями)
            Rect statusBtnR = new Rect(searchR.xMax + 10f, inRect.y + 62f, statusBtnW, 28f);
            string statusBtnLabel;
            if (state.cloudStatusFilter == 1)
            {
                statusBtnLabel = (string)"RUML_StatusFilterInstalled".Translate();
            }
            else if (state.cloudStatusFilter == 2)
            {
                statusBtnLabel = (string)"RUML_StatusFilterNotInstalled".Translate();
            }
            else if (state.cloudStatusFilter == 3)
            {
                statusBtnLabel = (string)"RUML_StatusFilterUpdates".Translate();
            }
            else
            {
                statusBtnLabel = (string)"RUML_StatusFilterAll".Translate();
            }
            statusBtnLabel += " ▼";

            if (Widgets.ButtonText(statusBtnR, statusBtnLabel))
            {
                int cAll, cInst, cNotInst, cUpd;
                RUMLCloudManager.GetStatusCounts(state.cloudAuthorFilter, state.cloudSearchFilter, (state.cloudLanguageFilter == "auto") ? effLang : state.cloudLanguageFilter, out cAll, out cInst, out cNotInst, out cUpd);

                List<FloatMenuOption> sOpts = new List<FloatMenuOption>();
                string optAll = (string)"RUML_FilterAllCount".Translate(cAll);
                sOpts.Add(new FloatMenuOption(optAll, delegate()
                {
                    state.cloudStatusFilter = 0;
                }));

                string optInst = (string)"RUML_FilterInstalledCount".Translate(cInst);
                sOpts.Add(new FloatMenuOption(optInst, delegate()
                {
                    state.cloudStatusFilter = 1;
                }));

                string optNotInst = (string)"RUML_FilterNotInstalledCount".Translate(cNotInst);
                sOpts.Add(new FloatMenuOption(optNotInst, delegate()
                {
                    state.cloudStatusFilter = 2;
                }));

                string optUpd = (string)"RUML_FilterUpdatesCount".Translate(cUpd);
                sOpts.Add(new FloatMenuOption(optUpd, delegate()
                {
                    state.cloudStatusFilter = 3;
                }));

                Find.WindowStack.Add(new FloatMenu(sOpts));
            }

            // Language Filter Button
            Rect langBtnR = new Rect(statusBtnR.xMax + 10f, inRect.y + 62f, langBtnW, 28f);
            string langBtnLabel;
            if (state.cloudLanguageFilter == "auto")
            {
                langBtnLabel = (string)"RUML_LanguageAuto".Translate(effFriendly);
            }
            else if (string.IsNullOrEmpty(state.cloudLanguageFilter) || state.cloudLanguageFilter == "all")
            {
                langBtnLabel = (string)"RUML_LanguageAll".Translate();
            }
            else
            {
                string curFriendly = RUMLFolderManager.GetLanguageFriendlyName(state.cloudLanguageFilter);
                langBtnLabel = (string)"RUML_LangFilter".Translate(curFriendly);
            }
            langBtnLabel += " ▼";

            if (Widgets.ButtonText(langBtnR, langBtnLabel))
            {
                List<FloatMenuOption> langOpts = new List<FloatMenuOption>();
                string autoText = (string)"RUML_LanguageAuto".Translate(effFriendly);
                langOpts.Add(new FloatMenuOption(autoText, delegate()
                {
                    state.cloudLanguageFilter = "auto";
                }));
                string allText = (string)"RUML_LanguageAll".Translate();
                langOpts.Add(new FloatMenuOption(allText, delegate()
                {
                    state.cloudLanguageFilter = "all";
                }));

                List<string> availLangs = RUMLCloudManager.GetAvailableLanguages();
                for (int li = 0; li < availLangs.Count; li++)
                {
                    string lName = availLangs[li];
                    string dispName = RUMLFolderManager.GetLanguageFriendlyName(lName);
                    string optLabel = string.Equals(dispName, lName, StringComparison.OrdinalIgnoreCase) ? lName : (dispName + " (" + lName + ")");
                    langOpts.Add(new FloatMenuOption(optLabel, delegate()
                    {
                        state.cloudLanguageFilter = lName;
                    }));
                }
                Find.WindowStack.Add(new FloatMenu(langOpts));
            }

            // Author Filter Button
            Rect authorBtnR = new Rect(langBtnR.xMax + 10f, inRect.y + 62f, authBtnW, 28f);
            string authBtnLabel = string.IsNullOrEmpty(state.cloudAuthorFilter)
                ? ((string)"RUML_AllAuthors".Translate(RUMLCloudManager.Items.Count))
                : ((string)"RUML_AuthorFilter".Translate(state.cloudAuthorFilter));
            if (!authBtnLabel.EndsWith("▼")) authBtnLabel += " ▼";

            if (Widgets.ButtonText(authorBtnR, authBtnLabel))
            {
                List<FloatMenuOption> opts = new List<FloatMenuOption>();
                string allAuthText = (string)"RUML_AllAuthors".Translate(RUMLCloudManager.Items.Count);
                opts.Add(new FloatMenuOption(allAuthText, delegate()
                {
                    state.cloudAuthorFilter = "";
                }));
                foreach (KeyValuePair<string, int> kv in RUMLCloudManager.GetAuthorCounts())
                {
                    string aName = kv.Key;
                    int aCount = kv.Value;
                    opts.Add(new FloatMenuOption(aName + " (" + aCount + ")", delegate()
                    {
                        state.cloudAuthorFilter = aName;
                    }));
                }
                Find.WindowStack.Add(new FloatMenu(opts));
            }

            // List of Grouped Cloud Translations
            Rect listRect = new Rect(inRect.x, inRect.y + 96f, inRect.width, inRect.height - 138f);
            string effectiveFilterLang = (state.cloudLanguageFilter == "auto") ? effLang : state.cloudLanguageFilter;
            int curCloudCount = RUMLCloudManager.Items != null ? RUMLCloudManager.Items.Count : 0;
            if (state.cachedCloudGroups == null ||
                state.lastCloudAuthorFilter != state.cloudAuthorFilter ||
                state.lastCloudSearchFilter != state.cloudSearchFilter ||
                state.lastCloudLangFilter != effectiveFilterLang ||
                state.lastCloudStatusFilter != state.cloudStatusFilter ||
                state.lastCloudItemsCount != curCloudCount)
            {
                state.lastCloudAuthorFilter = state.cloudAuthorFilter;
                state.lastCloudSearchFilter = state.cloudSearchFilter;
                state.lastCloudLangFilter = effectiveFilterLang;
                state.lastCloudStatusFilter = state.cloudStatusFilter;
                state.lastCloudItemsCount = curCloudCount;
                state.cachedCloudGroups = RUMLCloudManager.GetGroupedItems(state.cloudAuthorFilter, state.cloudSearchFilter, effectiveFilterLang, state.cloudStatusFilter);
            }

            Rect viewRect = new Rect(0f, 0f, listRect.width - 24f, Math.Max(state.cachedCloudGroups.Count * 84f, listRect.height));
            Widgets.BeginScrollView(listRect, ref state.cloudScrollPos, viewRect);

            float curY = 0f;
            for (int gi = 0; gi < state.cachedCloudGroups.Count; gi++)
            {
                if (curY + 84f < state.cloudScrollPos.y - 10f || curY > state.cloudScrollPos.y + listRect.height + 10f)
                {
                    curY += 84f;
                    continue;
                }

                var grp = state.cachedCloudGroups[gi];
                string modKey = string.IsNullOrEmpty(grp.PackageId) ? grp.ModName : grp.PackageId;
                int selIdx = 0;
                if (!state.selectedAuthorIndexByMod.TryGetValue(modKey, out selIdx))
                {
                    selIdx = 0;
                    for (int v = 0; v < grp.Versions.Count; v++)
                    {
                        if (grp.Versions[v].IsInstalled)
                        {
                            selIdx = v;
                            break;
                        }
                    }
                }
                if (selIdx < 0 || selIdx >= grp.Versions.Count) selIdx = 0;
                CloudTranslationItem item = grp.Versions[selIdx];

                Rect card = new Rect(0f, curY, viewRect.width, 78f);
                Widgets.DrawBoxSolid(card, RUMLUI.ColorCardBg);
                Widgets.DrawHighlightIfMouseover(card);

                // Line 1: Mod Name, Version, and Author Selector
                string upBadge = item.HasUpdate 
                    ? (" <color=#FFD700>" + ((string)"RUML_UpdateAvailable".Translate()) + "</color>") 
                    : "";
                string authorPrefix = (string)"RUML_TableColAuthor".Translate();

                if (grp.Versions.Count > 1)
                {
                    string prefix = "<b>" + item.ModName + "</b>" + upBadge + "  <color=grey>(v" + item.Version + ")</color>  " + authorPrefix + ": ";
                    float prefixW = Text.CalcSize(prefix.StripTags()).x;
                    Rect prefixR = new Rect(card.x + 8f, card.y + 5f, prefixW + 4f, 22f);
                    Widgets.Label(prefixR, prefix);

                    string selAuthText = "<color=#40E0D0>" + item.Author + "</color>" + (string)"RUML_AuthorsCountSuffix".Translate(grp.Versions.Count) + " ▼";
                    float rowAuthBtnW = Math.Max(Text.CalcSize(selAuthText.StripTags()).x + 20f, 120f);
                    Rect authBtnR = new Rect(prefixR.xMax + 4f, card.y + 3f, rowAuthBtnW, 24f);
                    if (Widgets.ButtonText(authBtnR, selAuthText))
                    {
                        List<FloatMenuOption> authOpts = new List<FloatMenuOption>();
                        for (int v = 0; v < grp.Versions.Count; v++)
                        {
                            int vIdx = v;
                            CloudTranslationItem vItem = grp.Versions[v];
                            string optLabel = vItem.Author + " (v" + vItem.Version + ")" + (vItem.IsInstalled ? " [" + (string)"RUML_Installed".Translate() + "]" : "");
                            authOpts.Add(new FloatMenuOption(optLabel, delegate()
                            {
                                state.selectedAuthorIndexByMod[modKey] = vIdx;
                            }));
                        }
                        Find.WindowStack.Add(new FloatMenu(authOpts));
                    }
                }
                else
                {
                    string fullTitle = "<b>" + item.ModName + "</b>" + upBadge + "  <color=grey>(v" + item.Version + ")</color>  " + authorPrefix + ": <color=#40E0D0>" + item.Author + "</color>";
                    Rect fullTitleR = new Rect(card.x + 8f, card.y + 5f, card.width - 230f, 22f);
                    Widgets.Label(fullTitleR, fullTitle);
                }

                // Line 2: Description
                string desc = "<color=#C0C0C0>" + item.Description + "</color>";
                Widgets.Label(new Rect(card.x + 8f, card.y + 28f, card.width - 230f, 22f), desc);

                // Line 3: Mod active status
                string modStatus = item.IsTargetModActive
                    ? ("<color=#50E050>" + ((string)"RUML_ModActiveInGame".Translate(item.PackageId)) + "</color>")
                    : ("<color=#FFA040>" + ((string)"RUML_ModInactiveInGame".Translate(item.PackageId)) + "</color>");

                List<ActiveTranslationModInfo> cloudTransList;
                if (RUMLTranslationDetector.HasActiveTranslation(item.PackageId, out cloudTransList))
                {
                    string alrTrans = (string)"RUML_ModAlreadyTranslatedInGame".Translate();
                    modStatus += "  |<color=#E0A020>[" + alrTrans + "]</color>";
                    string cloudTransTip = RUMLTranslationDetector.GetTargetModTooltip(item.PackageId);
                    if (!string.IsNullOrEmpty(cloudTransTip))
                    {
                        TooltipHandler.TipRegion(card, cloudTransTip);
                    }
                }
                Widgets.Label(new Rect(card.x + 8f, card.y + 51f, card.width - 230f, 22f), modStatus);

                // Action Buttons (Right)
                if (item.IsInstalled)
                {
                    Rect uninstR = new Rect(card.width - 215f, card.y + 22f, 95f, 34f);
                    Color prevCol = GUI.color;
                    GUI.color = RUMLUI.ColorDestructiveRed;
                    string uninstText = (string)"RUML_Uninstall".Translate();
                    if (Widgets.ButtonText(uninstR, uninstText))
                    {
                        RUMLCloudManager.Uninstall(item, state.Content, state.Settings);
                    }
                    GUI.color = prevCol;

                    Rect updateR = new Rect(card.width - 115f, card.y + 22f, 110f, 34f);
                    Color prevUpCol = GUI.color;
                    if (item.HasUpdate)
                    {
                        GUI.color = RUMLUI.ColorAccentGold;
                    }
                    string upLabel = item.HasUpdate
                        ? ((string)"RUML_StatusUpdateAvailable".Translate())
                        : ((string)"RUML_Update".Translate());
                    if (Widgets.ButtonText(updateR, upLabel))
                    {
                        RUMLCloudManager.DownloadAndInstallAsync(item, state.Content, state.Settings);
                    }
                    GUI.color = prevUpCol;
                }
                else
                {
                    Rect dlR = new Rect(card.width - 215f, card.y + 22f, 210f, 34f);
                    Color prevC = GUI.color;
                    GUI.color = RUMLUI.ColorButtonGreen;
                    string dlLabel = state.Settings.manualApplyMode
                        ? ((string)"RUML_Download".Translate())
                        : ((string)"RUML_DownloadAndApply".Translate());
                    if (Widgets.ButtonText(dlR, dlLabel))
                    {
                        RUMLCloudManager.DownloadAndInstallAsync(item, state.Content, state.Settings);
                    }
                    GUI.color = prevC;
                }

                curY += 84f;
            }

            Widgets.EndScrollView();

            // Bottom Controls: Unified Apply Bar
            RUMLUI.DrawBottomApplyBar(inRect, state.Content, state.Settings);
        }

        // =========================================================================
        // TAB 3: MOD SETTINGS & CONFIGURATION
        // =========================================================================
    }
}
