using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;
using RimWorld;

namespace RUML
{

    // Tab 0: installed & built-in translations (extracted from RUMLMod, refactoring phase 3)
    public static class InstalledTabView
    {
        private static List<InstalledModItem> RefreshInstalledList(RUMLState state)
        {
            RUMLFolderManager.InvalidateCache();
            List<InstalledModItem> allMods = RUMLFolderManager.GetAllInstalledMods();
            RUMLFolderManager.ApplyFilter(state.Content, state.Settings);
            RUMLCloudManager.RefreshLocalState(state.Content);
            string msg = (string)"RUML_ListRefreshedCount".Translate(allMods.Count);
            RUMLCloudManager.StatusMessage = msg;
            Messages.Message(msg, MessageTypeDefOf.TaskCompletion, false);
            return allMods;
        }


        public static void Draw(Rect inRect, RUMLState state)
        {
            List<InstalledModItem> allMods = RUMLFolderManager.GetAllInstalledMods();
            if (allMods.Count == 0)
            {
                Rect infoRect = new Rect(inRect.x + 10f, inRect.y + 20f, inRect.width - 20f, 65f);
                string noModsText = (string)"RUML_NoInstalledTranslations".Translate();
                Widgets.Label(infoRect, noModsText);

                Rect goBtn = new Rect(inRect.x + 10f, infoRect.yMax + 10f, 320f, 34f);
                string goBtnText = (string)"RUML_GoToCatalog".Translate();
                if (Widgets.ButtonText(goBtn, goBtnText))
                {
                    state.currentMainTab = 2;
                }

                Rect refBtnEmpty = new Rect(inRect.x + 10f, goBtn.yMax + 14f, 200f, 32f);
                string refTextEmpty = (string)"RUML_RefreshList".Translate();
                if (Widgets.ButtonText(refBtnEmpty, refTextEmpty))
                {
                    allMods = RefreshInstalledList(state);
                }
                TooltipHandler.TipRegion(refBtnEmpty, (string)"RUML_RefreshListTooltip".Translate());

                Rect emptyDirRect = new Rect(refBtnEmpty.xMax + 10f, goBtn.yMax + 14f, 240f, 32f);
                string openDirText = (string)"RUML_OpenTranslationsFolder".Translate();
                if (Widgets.ButtonText(emptyDirRect, openDirText))
                {
                    RUMLCloudManager.OpenTranslationsFolderInExplorer();
                }
                TooltipHandler.TipRegion(emptyDirRect, RUMLFolderManager.GetExternalTranslationsDir());
                return;
            }

            // Top Controls: Row 1 - Search, Refresh List & Batch Toggle
            Rect topRect = new Rect(inRect.x, inRect.y, inRect.width, 30f);
            float refW = 145f;
            float btnW = 115f;

            Rect searchRect = new Rect(topRect.x, topRect.y, inRect.width - (refW + btnW * 2 + 30f), 30f);
            RUMLUI.DrawSearchBar(searchRect, ref state.modsSearchFilter);

            string refreshListText = (string)"RUML_RefreshList".Translate();
            Rect refBtnRect = new Rect(searchRect.xMax + 10f, topRect.y, refW, 30f);
            if (Widgets.ButtonText(refBtnRect, refreshListText))
            {
                allMods = RefreshInstalledList(state);
            }
            TooltipHandler.TipRegion(refBtnRect, (string)"RUML_RefreshListTooltip".Translate());

            string enableAllText = (string)"RUML_EnableAll".Translate();
            Rect enableBtnRect = new Rect(refBtnRect.xMax + 10f, topRect.y, btnW, 30f);
            if (Widgets.ButtonText(enableBtnRect, enableAllText))
            {
                foreach (InstalledModItem m in allMods) state.Settings.SetModEnabled(m.ModFolder, true);
                RUMLFolderManager.ApplyAndMarkPending(state.Content, state.Settings);
            }

            string disableAllText = (string)"RUML_DisableAll".Translate();
            Rect disableBtnRect = new Rect(enableBtnRect.xMax + 10f, topRect.y, btnW, 30f);
            if (Widgets.ButtonText(disableBtnRect, disableAllText))
            {
                foreach (InstalledModItem m in allMods) state.Settings.SetModEnabled(m.ModFolder, false);
                RUMLFolderManager.ApplyAndMarkPending(state.Content, state.Settings);
            }

            // Row 2: Check Updates, Update Outdated Only, Reinstall All, Open AppData
            Rect actRow = new Rect(inRect.x, inRect.y + 36f, inRect.width, 30f);
            float actW1 = 170f;
            float actW2 = 195f;
            float actW3 = 165f;
            float actW4 = 180f;

            string chkUpdText = (string)"RUML_CheckUpdates".Translate();
            if (Widgets.ButtonText(new Rect(actRow.x, actRow.y, actW1, 30f), chkUpdText))
            {
                RUMLCloudManager.CheckUpdatesAsync(state.Settings.cloudManifestUrl, state.Content);
            }

            Color prevBtnCol = GUI.color;
            GUI.color = RUMLUI.ColorButtonGreen;
            string updOutdatedText = (string)"RUML_UpdateOutdated".Translate();
            if (Widgets.ButtonText(new Rect(actRow.x + actW1 + 10f, actRow.y, actW2, 30f), updOutdatedText))
            {
                RUMLCloudManager.UpdateOutdatedOnlyAsync(state.Content, state.Settings);
            }
            GUI.color = prevBtnCol;
            TooltipHandler.TipRegion(new Rect(actRow.x + actW1 + 10f, actRow.y, actW2, 30f), (string)"RUML_TipUpdateOutdatedOnly".Translate());

            string updAllText = (string)"RUML_UpdateAllActive".Translate();
            if (Widgets.ButtonText(new Rect(actRow.x + actW1 + actW2 + 20f, actRow.y, actW3, 30f), updAllText))
            {
                RUMLCloudManager.UpdateAllActiveAsync(state.Content, state.Settings);
            }
            TooltipHandler.TipRegion(new Rect(actRow.x + actW1 + actW2 + 20f, actRow.y, actW3, 30f), (string)"RUML_TipUpdateAllActiveForce".Translate());

            Rect openDirRect = new Rect(actRow.x + actW1 + actW2 + actW3 + 30f, actRow.y, actW4, 30f);
            string openDirText2 = (string)"RUML_OpenTranslationsFolder".Translate();
            if (Widgets.ButtonText(openDirRect, openDirText2))
            {
                RUMLCloudManager.OpenTranslationsFolderInExplorer();
            }
            TooltipHandler.TipRegion(openDirRect, RUMLFolderManager.GetExternalTranslationsDir());

            // Row 3: Status / Progress message
            Rect statusR = new Rect(inRect.x, inRect.y + 70f, inRect.width, 22f);
            RUMLUI.DrawStatusRibbon(statusR);

            // Table Header Bar (Column Labels)
            Rect tableHeaderRect = new Rect(inRect.x, inRect.y + 96f, inRect.width, 24f);
            Widgets.DrawBoxSolid(tableHeaderRect, new Color(0.08f, 0.08f, 0.08f, 0.75f));

            float listContentW = inRect.width - 24f;
            float actionW = 75f;
            float statusW = 105f;
            float authorW = 160f;
            float actionX = listContentW - actionW - 4f;
            float statusX = actionX - statusW - 10f;
            float authorX = statusX - authorW - 10f;
            float nameX = 8f;
            float nameW = authorX - nameX - 10f;

            Rect h1 = new Rect(tableHeaderRect.x + nameX, tableHeaderRect.y + 2f, nameW, 20f);
            string colMod = (string)"RUML_TableColMod".Translate();
            Widgets.Label(h1, "<color=#C0C0C0><b>" + colMod + "</b></color>");

            Rect h2 = new Rect(tableHeaderRect.x + authorX, tableHeaderRect.y + 2f, authorW, 20f);
            string colAuthor = (string)"RUML_TableColAuthor".Translate();
            Widgets.Label(h2, "<color=#C0C0C0><b>" + colAuthor + "</b></color>");

            Rect h3 = new Rect(tableHeaderRect.x + statusX, tableHeaderRect.y + 2f, statusW, 20f);
            Text.Anchor = TextAnchor.MiddleCenter;
            string colStatus = (string)"RUML_TableColStatus".Translate();
            Widgets.Label(h3, "<color=#C0C0C0><b>" + colStatus + "</b></color>");
            Text.Anchor = TextAnchor.UpperLeft;

            Rect h4 = new Rect(tableHeaderRect.x + actionX, tableHeaderRect.y + 2f, actionW, 20f);
            Text.Anchor = TextAnchor.MiddleCenter;
            string colAction = (string)"RUML_TableColAction".Translate();
            Widgets.Label(h4, "<color=#C0C0C0><b>" + colAction + "</b></color>");
            Text.Anchor = TextAnchor.UpperLeft;

            // Scrollable List (starts below table header)
            Rect listRect = new Rect(inRect.x, inRect.y + 122f, inRect.width, inRect.height - 164f);
            List<InstalledModItem> filtered = new List<InstalledModItem>();
            foreach (InstalledModItem m in allMods)
            {
                if (string.IsNullOrEmpty(state.modsSearchFilter) || m.ModFolder.IndexOf(state.modsSearchFilter, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    filtered.Add(m);
                }
            }

            Rect viewRect = new Rect(0f, 0f, listRect.width - 24f, filtered.Count * 44f);
            Widgets.BeginScrollView(listRect, ref state.modsScrollPos, viewRect);

            float curY = 0f;
            foreach (InstalledModItem item in filtered)
            {
                if (curY + 44f < state.modsScrollPos.y - 10f || curY > state.modsScrollPos.y + listRect.height + 10f)
                {
                    curY += 44f;
                    continue;
                }

                string modFolder = item.ModFolder;
                bool isEnabled = state.Settings.IsModEnabled(modFolder);

                string activeAuthor = state.Settings.GetSelectedAuthor(modFolder);
                if (string.IsNullOrEmpty(activeAuthor) || !item.Authors.Contains(activeAuthor))
                {
                    activeAuthor = item.Authors.Count > 0 ? item.Authors[0] : "";
                    state.Settings.SetSelectedAuthor(modFolder, activeAuthor);
                }

                // Match cloud item for update status
                CloudTranslationItem cloudItem = null;
                for (int ci = 0; ci < RUMLCloudManager.Items.Count; ci++)
                {
                    CloudTranslationItem cit = RUMLCloudManager.Items[ci];
                    if (string.Equals(cit.ModFolder, modFolder, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(cit.AuthorFolder, activeAuthor, StringComparison.OrdinalIgnoreCase))
                    {
                        cloudItem = cit;
                        break;
                    }
                }
                bool hasUpdate = cloudItem != null && cloudItem.HasUpdate;

                Rect cardRect = new Rect(0f, curY, viewRect.width, 38f);
                Widgets.DrawBoxSolid(cardRect, RUMLUI.ColorCardBg);
                Widgets.DrawHighlightIfMouseover(cardRect);

                // Col 1: Fixed Checkbox (left) + ModName + [v1.X.X]
                Rect chkRect = new Rect(nameX, curY + 7f, 24f, 24f);
                bool newCheck = isEnabled;
                Widgets.Checkbox(chkRect.x, chkRect.y, ref newCheck);
                if (newCheck != isEnabled)
                {
                    state.Settings.SetModEnabled(modFolder, newCheck);
                    RUMLFolderManager.ApplyAndMarkPending(state.Content, state.Settings);
                }

                string ver = (cloudItem != null && !string.IsNullOrEmpty(cloudItem.LocalVersion))
                    ? cloudItem.LocalVersion
                    : RUMLFolderManager.GetInstalledVersion(modFolder, activeAuthor);

                string modLabel = "<b>" + modFolder + "</b> <color=#80D0FF>[v" + (string.IsNullOrEmpty(ver) ? "1.0.0" : ver) + "]</color>";
                Rect nameRect = new Rect(nameX + 32f, curY + 6f, nameW - 32f, 26f);
                Widgets.Label(nameRect, modLabel);
                TooltipHandler.TipRegion(new Rect(nameX, curY + 4f, nameW, 30f), (isEnabled ? (string)"RUML_TipTranslationEnabled".Translate() : (string)"RUML_TipTranslationDisabled".Translate()));

                // Col 2: Fixed Author Selector Button or Single Author Badge
                Rect authorRect = new Rect(authorX, curY + 5f, authorW, 28f);
                if (item.Authors.Count > 1)
                {
                    string authBtnLabel = "<color=#40E0D0>" + activeAuthor + "</color>" + (string)"RUML_AuthorsCountSuffix".Translate(item.Authors.Count) + " ▼";
                    if (Widgets.ButtonText(authorRect, authBtnLabel))
                    {
                        List<FloatMenuOption> authOpts = new List<FloatMenuOption>();
                        for (int a = 0; a < item.Authors.Count; a++)
                        {
                            string aName = item.Authors[a];
                            string optLabel = aName + (string.Equals(aName, activeAuthor, StringComparison.OrdinalIgnoreCase) ? (string)"RUML_AuthorActiveMark".Translate() : "");
                            authOpts.Add(new FloatMenuOption(optLabel, delegate()
                            {
                                state.Settings.SetSelectedAuthor(modFolder, aName);
                                RUMLFolderManager.ApplyAndMarkPending(state.Content, state.Settings);
                            }));
                        }
                        Find.WindowStack.Add(new FloatMenu(authOpts));
                    }
                    TooltipHandler.TipRegion(authorRect, (string)"RUML_TipSwitchAuthor".Translate());
                }
                else if (item.Authors.Count == 1)
                {
                    string authorLabel = "<color=#40E0D0>" + item.Authors[0] + "</color>";
                    Widgets.Label(new Rect(authorRect.x, authorRect.y + 4f, authorRect.width, 24f), authorLabel);
                }

                // Col 3: Fixed Status / Update button
                Rect statusColRect = new Rect(statusX, curY + 5f, statusW, 28f);
                if (hasUpdate)
                {
                    Color prevUCol = GUI.color;
                    GUI.color = RUMLUI.ColorAccentGold;
                    string updLabel = (string)"RUML_StatusUpdateAvailable".Translate();
                    if (Widgets.ButtonText(statusColRect, updLabel))
                    {
                        RUMLCloudManager.DownloadAndInstallAsync(cloudItem, state.Content, state.Settings);
                    }
                    GUI.color = prevUCol;
                    TooltipHandler.TipRegion(statusColRect, "v" + (cloudItem.LocalVersion ?? "1.0") + " -> v" + cloudItem.Version);
                }
                else
                {
                    Text.Anchor = TextAnchor.MiddleCenter;
                    string upToDateText = (string)"RUML_StatusUpToDate".Translate();
                    Widgets.Label(statusColRect, "<color=#50E050>" + upToDateText + "</color>");
                    Text.Anchor = TextAnchor.UpperLeft;
                }

                // Col 4: Fixed Delete button
                Rect delBtnRect = new Rect(actionX, curY + 5f, actionW, 28f);
                Color prevCol = GUI.color;
                GUI.color = RUMLUI.ColorDestructiveRed;
                string delLabel = (string)"RUML_Uninstall".Translate();
                if (Widgets.ButtonText(delBtnRect, delLabel))
                {
                    RUMLFolderManager.DeleteAuthorTranslation(modFolder, activeAuthor, state.Content, state.Settings);
                }
                GUI.color = prevCol;
                TooltipHandler.TipRegion(delBtnRect, activeAuthor);

                curY += 44f;
            }

            Widgets.EndScrollView();

            // Bottom Controls: Unified Apply Bar
            RUMLUI.DrawBottomApplyBar(inRect, state.Content, state.Settings);
        }

        // =========================================================================
        // TAB 1: MODS AUDITOR & MISSING STRINGS DISCOVERY
        // =========================================================================
    }
}
