using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using UnityEngine;
using Verse;
using RimWorld;

namespace RUML
{

    // Tab 1: mod auditor (extracted from RUMLMod, refactoring phase 3)
    public static class AuditTabView
    {
        public static void Draw(Rect inRect, RUMLState state)
        {
            // Sub-Tab Navigation Header
            Rect subHeaderRect = new Rect(inRect.x, inRect.y, inRect.width, 30f);
            float subW = (inRect.width - 10f) / 2f;

            int selCount = state.Settings.auditSelectedPackageIds != null ? state.Settings.auditSelectedPackageIds.Count : 0;
            int repCount = state.lastAuditReports != null ? state.lastAuditReports.Count : 0;

            string sub0Label = (string)"RUML_AuditSubTabSelection".Translate(selCount);
            string sub1Label = (string)"RUML_AuditSubTabResults".Translate(repCount);

            if (RUMLMod.DrawTabButton(new Rect(subHeaderRect.x, subHeaderRect.y, subW, 28f), sub0Label, state.auditSubTab == 0))
            {
                state.auditSubTab = 0;
            }
            if (RUMLMod.DrawTabButton(new Rect(subHeaderRect.x + subW + 10f, subHeaderRect.y, subW, 28f), sub1Label, state.auditSubTab == 1))
            {
                state.auditSubTab = 1;
            }

            Rect bodyRect = new Rect(inRect.x, inRect.y + 36f, inRect.width, inRect.height - 36f);

            if (state.auditSubTab == 0)
            {
                DrawAuditSelectionSubTab(bodyRect, state);
            }
            else
            {
                DrawAuditResultsSubTab(bodyRect, state);
            }
        }


        private static void DrawAuditSelectionSubTab(Rect inRect, RUMLState state)
        {
            var running = LoadedModManager.RunningMods.ToList();
            if (running == null || running.Count == 0) return;

            // Row 1: Search and Clear
            Rect searchRect = new Rect(inRect.x, inRect.y, inRect.width, 26f);
            RUMLUI.DrawSearchBar(searchRect, ref state.auditSearchFilter);

                        AuditSelectionService.EnsureCache(state, running);

            int countAll = state.cachedAuditCountAll;
            int countNoTrans = state.cachedAuditCountNoTrans;
            int countBuiltIn = state.cachedAuditCountBuiltIn;
            int countExternal = state.cachedAuditCountExternal;
            int countRuml = state.cachedAuditCountRuml;
            int countTransMods = state.cachedAuditCountTransMods;

            // Row 2: Category Filter Bar
            string[] catLabels = new string[]
            {
                (string)"RUML_FilterAll".Translate(countAll),
                (string)"RUML_FilterUntranslated".Translate(countNoTrans),
                (string)"RUML_FilterBuiltIn".Translate(countBuiltIn),
                (string)"RUML_FilterExternal".Translate(countExternal),
                (string)"RUML_FilterRUML".Translate(countRuml),
                (string)"RUML_FilterPacks".Translate(countTransMods)
            };
            float catGap = 5f;
            float catBtnW = (inRect.width - catGap * 5f) / 6f;
            for (int c = 0; c < 6; c++)
            {
                Rect catRect = new Rect(inRect.x + c * (catBtnW + catGap), inRect.y + 30f, catBtnW, 26f);
                Color prevCol = GUI.color;
                if (state.auditCategoryFilter == c)
                {
                    GUI.color = RUMLUI.ColorActiveTab;
                }
                if (Widgets.ButtonText(catRect, catLabels[c]))
                {
                    state.auditCategoryFilter = c;
                }
                GUI.color = prevCol;
            }

            // Fast filtered list
            if (state.cachedAuditFilteredRows == null || state.lastAuditSearchFilter != state.auditSearchFilter || state.lastAuditCategoryFilter != state.auditCategoryFilter)
            {
                state.lastAuditSearchFilter = state.auditSearchFilter;
                state.lastAuditCategoryFilter = state.auditCategoryFilter;
                state.cachedAuditFilteredRows = new List<AuditSelectionModRow>();

                for (int i = 0; i < state.cachedAuditSelectionRows.Count; i++)
                {
                    AuditSelectionModRow r = state.cachedAuditSelectionRows[i];
                    if (state.auditCategoryFilter == 1 && (r.isVanilla || r.isTransMod || r.hasBuiltIn || r.hasExternal || r.isRuml)) continue;
                    if (state.auditCategoryFilter == 2 && !r.hasBuiltIn) continue;
                    if (state.auditCategoryFilter == 3 && !r.hasExternal) continue;
                    if (state.auditCategoryFilter == 4 && !r.isRuml) continue;
                    if (state.auditCategoryFilter == 5 && !r.isTransMod) continue;

                    if (!string.IsNullOrEmpty(state.auditSearchFilter) &&
                        r.displayName.IndexOf(state.auditSearchFilter, StringComparison.OrdinalIgnoreCase) < 0 &&
                        r.pid.IndexOf(state.auditSearchFilter, StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        continue;
                    }
                    state.cachedAuditFilteredRows.Add(r);
                }
            }

            // Row 3: Action Buttons (Batch selection)
            Rect btnRowRect = new Rect(inRect.x, inRect.y + 60f, inRect.width, 26f);
            float bGap = 6f;
            float bW = (inRect.width - bGap * 4f) / 5f;

            string selInFilterText = (string)"RUML_SelectInFilter".Translate();
            if (Widgets.ButtonText(new Rect(btnRowRect.x, btnRowRect.y, bW, 26f), selInFilterText))
            {
                for (int i = 0; i < state.cachedAuditFilteredRows.Count; i++)
                {
                    state.Settings.SetAuditModSelected(state.cachedAuditFilteredRows[i].pid, true);
                }
            }
            string deselInFilterText = (string)"RUML_DeselectInFilter".Translate();
            if (Widgets.ButtonText(new Rect(btnRowRect.x + (bW + bGap), btnRowRect.y, bW, 26f), deselInFilterText))
            {
                for (int i = 0; i < state.cachedAuditFilteredRows.Count; i++)
                {
                    state.Settings.SetAuditModSelected(state.cachedAuditFilteredRows[i].pid, false);
                }
            }
            string selAllText = (string)"RUML_SelectAll".Translate();
            if (Widgets.ButtonText(new Rect(btnRowRect.x + (bW + bGap) * 2, btnRowRect.y, bW, 26f), selAllText))
            {
                List<string> all = new List<string>(state.cachedAuditSelectionRows.Count);
                for (int i = 0; i < state.cachedAuditSelectionRows.Count; i++) all.Add(state.cachedAuditSelectionRows[i].pid);
                state.Settings.SelectAuditMods(all);
            }
            string deselAllText = (string)"RUML_DeselectAll".Translate();
            if (Widgets.ButtonText(new Rect(btnRowRect.x + (bW + bGap) * 3, btnRowRect.y, bW, 26f), deselAllText))
            {
                state.Settings.DeselectAllAuditMods();
            }
            string exVanillaText = (string)"RUML_ExcludeVanilla".Translate();
            if (Widgets.ButtonText(new Rect(btnRowRect.x + (bW + bGap) * 4, btnRowRect.y, bW, 26f), exVanillaText))
            {
                List<string> nonVanilla = new List<string>();
                for (int i = 0; i < state.cachedAuditSelectionRows.Count; i++)
                {
                    if (!state.cachedAuditSelectionRows[i].isVanilla)
                    {
                        nonVanilla.Add(state.cachedAuditSelectionRows[i].pid);
                    }
                }
                state.Settings.SelectAuditMods(nonVanilla);
            }

            // Row 4: Status count
            Rect statusRect = new Rect(inRect.x, inRect.y + 90f, inRect.width, 20f);
            int selectedCount = state.Settings.auditSelectedPackageIds != null ? state.Settings.auditSelectedPackageIds.Count : 0;
            string statusSelectedText = state.auditRunning
                ? "<color=yellow>" + (string)"RUML_StatusAuditing".Translate() + "</color>"
                : (string)"RUML_AuditStatusSelected".Translate("<color=cyan>" + selectedCount + "</color>", "<color=white>" + running.Count + "</color>", "<color=#80D0FF>" + state.cachedAuditFilteredRows.Count + "</color>");
            Widgets.Label(statusRect, statusSelectedText);

            // Row 5: Scrollable Active Mods Checkbox List
            Rect listRect = new Rect(inRect.x, inRect.y + 114f, inRect.width, inRect.height - 164f);
            float rowHeight = 38f;
            float rowStep = 42f;
            Rect viewRect = new Rect(0f, 0f, listRect.width - 24f, state.cachedAuditFilteredRows.Count * rowStep);
            Widgets.BeginScrollView(listRect, ref state.auditModsScrollPos, viewRect);

            float curY = 0f;
            for (int i = 0; i < state.cachedAuditFilteredRows.Count; i++)
            {
                if (curY + rowStep < state.auditModsScrollPos.y - 10f || curY > state.auditModsScrollPos.y + listRect.height + 10f)
                {
                    curY += rowStep;
                    continue;
                }

                AuditSelectionModRow r = state.cachedAuditFilteredRows[i];
                string pid = r.pid;
                bool isSelected = state.Settings.IsAuditModSelected(pid);
                Rect rowRect = new Rect(0f, curY, viewRect.width, rowHeight);
                Widgets.DrawBoxSolid(rowRect, RUMLUI.ColorCardBg);
                Widgets.DrawHighlightIfMouseover(rowRect);

                float chkSize = 24f;
                float textX = rowRect.x + 8f;
                float textW = rowRect.width - chkSize - 20f;

                // Line 1: Mod Name + Badges
                Rect titleRect = new Rect(textX, curY + 2f, textW, 20f);
                string titleText = r.displayName + r.tag + r.builtInBadge + r.transBadge;
                bool prevWrap = Text.WordWrap;
                Text.WordWrap = false;
                Text.Font = GameFont.Small;
                Widgets.Label(titleRect, titleText);

                // Line 2: PackageId in tiny font
                Rect pidRect = new Rect(textX, curY + 20f, textW, 16f);
                Text.Font = GameFont.Tiny;
                Widgets.Label(pidRect, "<color=#888888>(" + pid + ")</color>");
                Text.Font = GameFont.Small;
                Text.WordWrap = prevWrap;

                // Checkbox on the right
                Rect checkR = new Rect(rowRect.width - chkSize - 8f, curY + 7f, chkSize, chkSize);
                bool newCheck = isSelected;
                Widgets.Checkbox(checkR.x, checkR.y, ref newCheck);

                // Clicking anywhere on the row card also toggles the checkbox
                Rect clickRowRect = new Rect(rowRect.x, rowRect.y, rowRect.width - chkSize - 12f, rowRect.height);
                if (Widgets.ButtonInvisible(clickRowRect))
                {
                    newCheck = !isSelected;
                }

                if (newCheck != isSelected)
                {
                    state.Settings.SetAuditModSelected(pid, newCheck);
                }

                if (!string.IsNullOrEmpty(r.fullTip))
                {
                    TooltipHandler.TipRegion(rowRect, r.fullTip);
                }

                curY += rowStep;
            }

            Widgets.EndScrollView();

            // Bottom Action Button: Run Audit on Selected
            Rect bottomRect = new Rect(inRect.x, inRect.yMax - 44f, inRect.width, 40f);
            Color oldCol = GUI.color;
            GUI.color = RUMLUI.ColorAccentGreen;
            string btnText = (string)"RUML_RunAudit".Translate(selectedCount);
            GUI.enabled = !state.auditRunning;
            if (Widgets.ButtonText(bottomRect, btnText))
            {
                RunAuditAsync(state, true);
            }
            GUI.enabled = true;
            GUI.color = oldCol;
        }


        // Phase 4: audit runs off the UI thread (full def scan used to freeze the game
        // on the button click); results are marshaled back via LongEventHandler.
        private static void RunAuditAsync(RUMLState state, bool switchToResults)
        {
            if (state.auditRunning) return;
            state.auditRunning = true;
            RUMLCloudManager.StatusMessage = (string)"RUML_StatusAuditing".Translate();
            HashSet<string> targets = state.Settings.auditSelectedPackageIds != null
                ? new HashSet<string>(state.Settings.auditSelectedPackageIds, StringComparer.OrdinalIgnoreCase)
                : null;
            HashSet<string> known = RUMLMod.GetRumlKnownPackageIds();
            ThreadPool.QueueUserWorkItem(delegate(object unused)
            {
                List<ModAuditReport> reports = null;
                try
                {
                    reports = RUMLAuditor.RunAudit(targets, known);
                }
                catch (Exception ex)
                {
                    Log.Error("[RUML] Audit failed: " + ex);
                }
                LongEventHandler.ExecuteWhenFinished(delegate()
                {
                    state.auditRunning = false;
                    if (reports != null)
                    {
                        state.lastAuditReports = reports;
                        if (switchToResults)
                        {
                            state.auditSubTab = 1;
                        }
                        else
                        {
                            Messages.Message((string)"RUML_MsgAuditDone".Translate(), MessageTypeDefOf.PositiveEvent, false);
                        }
                    }
                    else
                    {
                        Messages.Message((string)"RUML_MsgAuditFailed".Translate(), MessageTypeDefOf.RejectInput, false);
                    }
                });
            });
        }

        private static void DrawAuditResultsSubTab(Rect inRect, RUMLState state)
        {
            if (state.lastAuditReports == null || state.lastAuditReports.Count == 0)
            {
                Rect msgRect = new Rect(inRect.x, inRect.y + 40f, inRect.width, 60f);
                string noRepText = (string)"RUML_AuditNoReportsYet".Translate();
                Widgets.Label(msgRect, noRepText);

                Rect goBackRect = new Rect(inRect.x, inRect.y + 110f, 240f, 36f);
                string goBackText = (string)"RUML_BackToMods".Translate();
                if (Widgets.ButtonText(goBackRect, goBackText))
                {
                    state.auditSubTab = 0;
                }
                return;
            }

            // Summary Header Row
            int totalMods = state.lastAuditReports.Count;
            int withMissing = 0;
            int fullTranslated = 0;
            int sumTotalItems = 0;
            int sumMissingItems = 0;
            int sumTotalDefs = 0;
            int sumTotalKeyed = 0;

            foreach (var r in state.lastAuditReports)
            {
                sumTotalItems += r.TotalItems;
                sumMissingItems += r.MissingItems;
                sumTotalDefs += r.TotalDefs;
                sumTotalKeyed += r.TotalKeyed;
                if (r.MissingItems > 0) withMissing++;
                else fullTranslated++;
            }
            float avgPercent = sumTotalItems > 0 ? ((float)(sumTotalItems - sumMissingItems) / sumTotalItems * 100f) : 100f;

            Rect sumRect = new Rect(inRect.x, inRect.y, inRect.width, 24f);
            string sumText = (string)"RUML_AuditSummary".Translate(
                    "<b>" + totalMods + "</b>",
                    "<b>" + sumTotalItems + "</b>",
                    sumTotalDefs,
                    sumTotalKeyed,
                    "<color=#FF6B6B><b>" + sumMissingItems + "</b></color>",
                    "<b>" + avgPercent.ToString("F1") + "</b>");
            Widgets.Label(sumRect, sumText);

            // Action Buttons Row
            Rect actRow = new Rect(inRect.x, inRect.y + 28f, inRect.width, 30f);
            float actW = (inRect.width - 30f) / 4f;

            string expRepText = (string)"RUML_ExportReport".Translate();
            if (Widgets.ButtonText(new Rect(actRow.x, actRow.y, actW, 30f), expRepText))
            {
                string f = RUMLAuditor.ExportReportToFile(state.lastAuditReports);
                Messages.Message((string)"RUML_MsgReportSaved".Translate(f), MessageTypeDefOf.PositiveEvent, false);
            }
            string expTplText = (string)"RUML_ExportTemplates".Translate();
            if (Widgets.ButtonText(new Rect(actRow.x + actW + 10f, actRow.y, actW, 30f), expTplText))
            {
                string dir = RUMLAuditor.ExportMissingTemplates(state.lastAuditReports);
                if (!string.IsNullOrEmpty(dir))
                {
                    Messages.Message((string)"RUML_MsgTemplatesSaved".Translate(dir), MessageTypeDefOf.PositiveEvent, false);
                }
            }
            string repAuditText = (string)"RUML_RepeatAudit".Translate();
            GUI.enabled = !state.auditRunning;
            if (Widgets.ButtonText(new Rect(actRow.x + (actW + 10f) * 2, actRow.y, actW, 30f), repAuditText))
            {
                RunAuditAsync(state, false);
            }
            GUI.enabled = true;
            string backModsText = (string)"RUML_BackToMods".Translate();
            if (Widgets.ButtonText(new Rect(actRow.x + (actW + 10f) * 3, actRow.y, actW, 30f), backModsText))
            {
                state.auditSubTab = 0;
            }

            // Filter & Search Row
            Rect filterRow = new Rect(inRect.x, inRect.y + 64f, inRect.width, 28f);
            float fBtnW = 120f;
            Rect srchR = new Rect(filterRow.x, filterRow.y, inRect.width - (fBtnW * 3 + 20f), 28f);
            RUMLUI.DrawSearchBar(srchR, ref state.auditResultSearchFilter);

            string mode0Text = (string)"RUML_AuditResultAll".Translate(totalMods);
            string mode1Text = (string)"RUML_AuditResultMissing".Translate(withMissing);
            string mode2Text = (string)"RUML_AuditResultComplete".Translate(fullTranslated);

            if (RUMLMod.DrawTabButton(new Rect(srchR.xMax + 10f, filterRow.y, fBtnW, 28f), mode0Text, state.auditResultMode == 0))
            {
                state.auditResultMode = 0;
            }
            if (RUMLMod.DrawTabButton(new Rect(srchR.xMax + fBtnW + 15f, filterRow.y, fBtnW, 28f), mode1Text, state.auditResultMode == 1))
            {
                state.auditResultMode = 1;
            }
            if (RUMLMod.DrawTabButton(new Rect(srchR.xMax + (fBtnW * 2) + 20f, filterRow.y, fBtnW, 28f), mode2Text, state.auditResultMode == 2))
            {
                state.auditResultMode = 2;
            }

            // Filtered results list
            List<ModAuditReport> filtered = new List<ModAuditReport>();
            foreach (var rep in state.lastAuditReports)
            {
                if (state.auditResultMode == 1 && rep.MissingItems == 0) continue;
                if (state.auditResultMode == 2 && rep.MissingItems > 0) continue;

                if (!string.IsNullOrEmpty(state.auditResultSearchFilter))
                {
                    if (rep.ModName.IndexOf(state.auditResultSearchFilter, StringComparison.OrdinalIgnoreCase) < 0 &&
                        rep.PackageId.IndexOf(state.auditResultSearchFilter, StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        continue;
                    }
                }
                filtered.Add(rep);
            }

            // Scrollable Results List
            Rect listRect = new Rect(inRect.x, inRect.y + 98f, inRect.width, inRect.height - 100f);

            float totalContentH = 0f;
            foreach (var rep in filtered)
            {
                bool isExpanded = (state.expandedAuditMod == rep.PackageId);
                if (isExpanded)
                {
                    List<string> tList = GetFilteredMissingList(rep, state.expandedAuditCategoryFilter);
                    totalContentH += 56f + 30f + Math.Min(tList.Count, 15) * 22f + 30f;
                }
                else
                {
                    totalContentH += 56f;
                }
            }

            Rect viewRect = new Rect(0f, 0f, listRect.width - 24f, Math.Max(totalContentH, listRect.height));
            Widgets.BeginScrollView(listRect, ref state.auditResultsScrollPos, viewRect);

            float y = 0f;
            foreach (var rep in filtered)
            {
                bool isExpanded = (state.expandedAuditMod == rep.PackageId);
                List<string> targetMissing = isExpanded ? GetFilteredMissingList(rep, state.expandedAuditCategoryFilter) : null;
                float cardH = isExpanded ? (56f + 30f + Math.Min(targetMissing.Count, 15) * 22f + 30f) : 52f;

                if (y + cardH < state.auditResultsScrollPos.y - 10f || y > state.auditResultsScrollPos.y + listRect.height + 10f)
                {
                    y += cardH + 4f;
                    continue;
                }

                Rect row = new Rect(0f, y, viewRect.width, cardH);
                Widgets.DrawBoxSolid(row, RUMLUI.ColorCardBgAlt);
                Widgets.DrawHighlightIfMouseover(row);

                // Top Line: Mod Name, PackageId, Tag
                string tag = rep.IsRUMLMod ? " <color=#FFD700>[RUML]</color>" : "";
                if (string.IsNullOrEmpty(tag) && RUMLMod.IsVanillaOrDlc(rep.PackageId))
                {
                    tag = string.Equals(rep.PackageId, "ludeon.rimworld", StringComparison.OrdinalIgnoreCase)
                        ? " <color=#E0B020>[Core]</color>"
                        : " <color=#E0B020>[DLC]</color>";
                }
                string builtInBadge = RUMLTranslationDetector.GetBuiltInModBadge(rep.PackageId);
                string builtInTip = RUMLTranslationDetector.GetBuiltInModTooltip(rep.PackageId);
                string transBadge = "";
                string transTip = null;

                List<TargetModInfo> repTargetMods;
                if (RUMLTranslationDetector.IsTranslationMod(rep.PackageId, out repTargetMods))
                {
                    transBadge = RUMLTranslationDetector.GetTranslationModSelfBadge(rep.PackageId, rep.ModName);
                    transTip = RUMLTranslationDetector.GetTranslationModSelfTooltip(rep.PackageId);
                }
                else
                {
                    List<ActiveTranslationModInfo> repActiveTrans;
                    if (RUMLTranslationDetector.HasActiveTranslation(rep.PackageId, out repActiveTrans))
                    {
                        transBadge = RUMLTranslationDetector.GetTargetModBadge(rep.PackageId);
                        transTip = RUMLTranslationDetector.GetTargetModTooltip(rep.PackageId);
                    }
                }

                string title = "<b>" + rep.ModName + "</b>" + tag + builtInBadge + transBadge + " <color=grey>(" + rep.PackageId + ")</color>";
                Widgets.Label(new Rect(row.x + 8f, row.y + 4f, row.width - 150f, 22f), title);

                string resTip = "";
                if (!string.IsNullOrEmpty(builtInTip)) resTip += builtInTip;
                if (!string.IsNullOrEmpty(transTip)) resTip += (string.IsNullOrEmpty(resTip) ? "" : "\n\n") + transTip;
                if (rep.IsRUMLMod)
                {
                    string rumlTip = (string)"RUML_TipRumlActive".Translate();
                    resTip += (string.IsNullOrEmpty(resTip) ? "" : "\n\n") + rumlTip;
                }
                if (!string.IsNullOrEmpty(resTip))
                {
                    TooltipHandler.TipRegion(row, resTip);
                }

                // Right percentage badge
                Color pCol = rep.Percent >= 99.9f ? new Color(0.2f, 0.9f, 0.3f) : (rep.Percent >= 50f ? new Color(1f, 0.8f, 0.2f) : new Color(1f, 0.3f, 0.3f));
                string pText = "<color=#" + ColorUtility.ToHtmlStringRGB(pCol) + "><b>" + rep.Percent.ToString("F1") + "%</b></color>";
                Widgets.Label(new Rect(row.width - 140f, row.y + 4f, 130f, 22f), pText);

                // Bottom Line: Counts and Status
                string transSub = (string)"RUML_AuditRowTranslated".Translate(rep.TranslatedItems, rep.TotalItems, rep.TranslatedDefs, rep.TotalDefs, rep.TranslatedKeyed, rep.TotalKeyed);

                string missSub = rep.MissingItems > 0
                    ? ("<color=#FF7070>" + ((string)"RUML_AuditRowMissing".Translate(rep.MissingItems)) + "</color>")
                    : ("<color=#50E050>" + ((string)"RUML_AuditRowComplete".Translate()) + "</color>");

                Widgets.Label(new Rect(row.x + 8f, row.y + 26f, row.width - 160f, 20f), transSub + missSub);

                // Expand Missing Details Button
                if (rep.MissingItems > 0)
                {
                    Rect expBtnRect = new Rect(row.width - 150f, row.y + 24f, 140f, 22f);
                    string expBtnLabel = isExpanded
                        ? ((string)"RUML_HideDetails".Translate())
                        : ((string)"RUML_ShowMissing".Translate(rep.MissingItems));
                    if (Widgets.ButtonText(expBtnRect, expBtnLabel))
                    {
                        state.expandedAuditMod = isExpanded ? "" : rep.PackageId;
                        state.expandedAuditCategoryFilter = 0;
                    }
                }

                // Expanded missing lines preview & category filter
                if (isExpanded)
                {
                    Rect catRow = new Rect(row.x + 12f, row.y + 50f, row.width - 24f, 24f);
                    float catBtnW = 120f;
                    int defMissing = rep.MissingDefs;
                    int keyedMissing = rep.MissingKeyed;

                    string cat0Label = (string)"RUML_FilterAll".Translate(rep.MissingItems);
                    string cat1Label = (string)"RUML_CategoryDefs".Translate(defMissing);
                    string cat2Label = (string)"RUML_CategoryKeyed".Translate(keyedMissing);

                    if (RUMLMod.DrawTabButton(new Rect(catRow.x, catRow.y, catBtnW, 24f), cat0Label, state.expandedAuditCategoryFilter == 0))
                    {
                        state.expandedAuditCategoryFilter = 0;
                    }
                    if (RUMLMod.DrawTabButton(new Rect(catRow.x + catBtnW + 8f, catRow.y, catBtnW, 24f), cat1Label, state.expandedAuditCategoryFilter == 1))
                    {
                        state.expandedAuditCategoryFilter = 1;
                    }
                    if (RUMLMod.DrawTabButton(new Rect(catRow.x + (catBtnW + 8f) * 2, catRow.y, catBtnW + 35f, 24f), cat2Label, state.expandedAuditCategoryFilter == 2))
                    {
                        state.expandedAuditCategoryFilter = 2;
                    }

                    Text.Font = GameFont.Tiny;
                    float lineY = catRow.y + 28f;
                    int showCount = Math.Min(targetMissing.Count, 15);
                    for (int i = 0; i < showCount; i++)
                    {
                        Rect lineR = new Rect(row.x + 16f, lineY, row.width - 32f, 20f);
                        Widgets.Label(lineR, "<color=#FFB0B0>• " + targetMissing[i] + "</color>");
                        lineY += 22f;
                    }
                    if (targetMissing.Count > showCount)
                    {
                        Rect moreR = new Rect(row.x + 16f, lineY, row.width - 32f, 20f);
                        string moreText = (string)"RUML_AuditMoreLines".Translate(targetMissing.Count - showCount);
                        Widgets.Label(moreR, "<color=grey>" + moreText + "</color>");
                    }
                    else if (targetMissing.Count == 0)
                    {
                        Rect emptyR = new Rect(row.x + 16f, lineY, row.width - 32f, 20f);
                        string emptyCatText = (string)"RUML_AllStringsTranslatedInCat".Translate();
                        Widgets.Label(emptyR, "<color=#50E050>" + emptyCatText + "</color>");
                    }
                    Text.Font = GameFont.Small;
                }

                y += cardH + 4f;
            }

            Widgets.EndScrollView();
        }


        private static List<string> GetFilteredMissingList(ModAuditReport rep, int categoryFilter)
        {
            if (rep == null) return new List<string>();
            if (categoryFilter == 1)
            {
                List<string> defs = new List<string>();
                defs.AddRange(rep.MissingDefLabels);
                defs.AddRange(rep.MissingDefDescriptions);
                defs.AddRange(rep.MissingDefOther);
                return defs;
            }
            if (categoryFilter == 2)
            {
                return rep.MissingKeyedList;
            }
            return rep.MissingList;
        }

        // =========================================================================
        // TAB 2: GITHUB CLOUD THIRD-PARTY TRANSLATIONS
        // =========================================================================
    }

    /// <summary>Builds the auditor mod-selection cache. Invalidation is explicit via
    /// RUMLState.InvalidateCaches (event-driven from FolderManager.Changed).</summary>
    public static class AuditSelectionService
    {
        public static void EnsureCache(RUMLState state, List<ModContentPack> running)
        {
// Rebuild rows cache if null or running mods count changed
            if (state.cachedAuditSelectionRows == null || state.cachedAuditSelectionRows.Count != running.Count)
            {
                state.cachedAuditSelectionRows = new List<AuditSelectionModRow>(running.Count);
                state.cachedAuditCountAll = running.Count;
                state.cachedAuditCountNoTrans = 0;
                state.cachedAuditCountBuiltIn = 0;
                state.cachedAuditCountExternal = 0;
                state.cachedAuditCountRuml = 0;
                state.cachedAuditCountTransMods = 0;

                HashSet<string> rumlPackageIds = RUMLMod.GetRumlKnownPackageIds();

                for (int i = 0; i < running.Count; i++)
                {
                    var m = running[i];
                    string pid = m.PackageIdPlayerFacing;
                    bool isRuml = rumlPackageIds.Contains(pid);
                    List<TargetModInfo> dummyTargets;
                    bool isTransMod = RUMLTranslationDetector.IsTranslationMod(m.PackageId, out dummyTargets) || RUMLTranslationDetector.IsTranslationMod(pid, out dummyTargets);
                    List<ActiveTranslationModInfo> dummyAct;
                    bool hasExternal = RUMLTranslationDetector.HasActiveTranslation(m.PackageId, out dummyAct) || RUMLTranslationDetector.HasActiveTranslation(pid, out dummyAct);
                    bool hasBuiltIn = RUMLTranslationDetector.HasBuiltInTranslation(m.PackageId) || RUMLTranslationDetector.HasBuiltInTranslation(pid);
                    bool isVanilla = RUMLMod.IsVanillaOrDlc(pid);

                    if (isTransMod) state.cachedAuditCountTransMods++;
                    if (hasBuiltIn) state.cachedAuditCountBuiltIn++;
                    if (hasExternal) state.cachedAuditCountExternal++;
                    if (isRuml) state.cachedAuditCountRuml++;
                    if (!isVanilla && !isTransMod && !hasBuiltIn && !hasExternal && !isRuml) state.cachedAuditCountNoTrans++;

                    string tag = "";
                    if (isRuml)
                    {
                        tag = " <color=#FFD700>[RUML]</color>";
                    }
                    else if (isVanilla)
                    {
                        tag = string.Equals(pid, "ludeon.rimworld", StringComparison.OrdinalIgnoreCase)
                            ? " <color=#E0B020>[Core]</color>"
                            : " <color=#E0B020>[DLC]</color>";
                    }

                    string builtInBadge = RUMLTranslationDetector.GetBuiltInModBadge(m.PackageId);
                    string builtInTip = RUMLTranslationDetector.GetBuiltInModTooltip(m.PackageId);

                    string transBadge = "";
                    string transTip = null;
                    if (isTransMod)
                    {
                        transBadge = RUMLTranslationDetector.GetTranslationModSelfBadge(m.PackageId, m.Name);
                        transTip = RUMLTranslationDetector.GetTranslationModSelfTooltip(m.PackageId);
                    }
                    else if (hasExternal)
                    {
                        transBadge = RUMLTranslationDetector.GetTargetModBadge(m.PackageId);
                        transTip = RUMLTranslationDetector.GetTargetModTooltip(m.PackageId);
                    }

                    string dispName = RUMLMod.GetModDisplayName(m);
                    string fullTip = dispName + "\n(" + pid + ")";
                    if (!string.IsNullOrEmpty(builtInTip)) fullTip += "\n\n" + builtInTip;
                    if (!string.IsNullOrEmpty(transTip)) fullTip += "\n\n" + transTip;
                    if (isRuml)
                    {
                        string rumlTip = (string)"RUML_TipRumlActive".Translate();
                        fullTip += "\n\n" + rumlTip;
                    }

                    AuditSelectionModRow row = new AuditSelectionModRow
                    {
                        mod = m,
                        pid = pid,
                        displayName = dispName,
                        isRuml = isRuml,
                        isVanilla = isVanilla,
                        isTransMod = isTransMod,
                        hasExternal = hasExternal,
                        hasBuiltIn = hasBuiltIn,
                        tag = tag,
                        builtInBadge = builtInBadge,
                        transBadge = transBadge,
                        fullTip = fullTip
                    };
                    state.cachedAuditSelectionRows.Add(row);
                }
                state.cachedAuditFilteredRows = null;
            }

                    }
    }

}
