using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;
using RimWorld;

namespace RUML
{

    // Tab 3: settings & configuration (extracted from RUMLMod, refactoring phase 3)
    public static class SettingsTabView
    {
        public static void Draw(Rect inRect, RUMLState state)
        {
            Rect listRect = new Rect(inRect.x, inRect.y, inRect.width, inRect.height);
            float curY = 10f;
            float contentW = inRect.width - 44f;
            float leftX = 10f;

            // Compute dynamic view height
            float viewHeight = 560f;
            Rect viewRect = new Rect(0f, 0f, listRect.width - 24f, viewHeight);

            Widgets.BeginScrollView(listRect, ref state.settingsScrollPos, viewRect);

            // =========================================================================
            // 1. TARGET LANGUAGE SETTINGS CARD
            // =========================================================================
            Rect cardLang = new Rect(leftX, curY, contentW, 125f);
            Widgets.DrawBoxSolid(cardLang, RUMLUI.ColorCardBg);
            Widgets.DrawHighlightIfMouseover(cardLang);

            string h1 = (string)"RUML_SettingsLangHeader".Translate();
            Widgets.Label(new Rect(cardLang.x + 10f, cardLang.y + 8f, cardLang.width - 20f, 24f), "<color=#80D0FF><b>" + h1 + "</b></color>");

            string d1 = (string)"RUML_SettingsLangDesc".Translate();
            Text.Font = GameFont.Tiny;
            Widgets.Label(new Rect(cardLang.x + 10f, cardLang.y + 32f, cardLang.width - 20f, 22f), "<color=#A0A0A0>" + d1 + "</color>");
            Text.Font = GameFont.Small;

            string effLang = RUMLFolderManager.GetTargetLanguageFolder();
            string effFriendly = RUMLFolderManager.GetLanguageFriendlyName(effLang);
            string curLangLabel = (string)"RUML_SettingsCurrentLang".Translate();
            Widgets.Label(new Rect(cardLang.x + 10f, cardLang.y + 58f, 200f, 30f), curLangLabel);

            string tLangDisplay;
            if (state.Settings.targetLanguage == "auto" || string.IsNullOrEmpty(state.Settings.targetLanguage))
            {
                tLangDisplay = (string)"RUML_LanguageAuto".Translate(effFriendly);
            }
            else
            {
                string setFriendly = RUMLFolderManager.GetLanguageFriendlyName(state.Settings.targetLanguage);
                tLangDisplay = string.Equals(setFriendly, state.Settings.targetLanguage, StringComparison.OrdinalIgnoreCase) ? state.Settings.targetLanguage : (setFriendly + " (" + state.Settings.targetLanguage + ")");
            }
            string tLangBtnText = tLangDisplay + " ▼";

            Rect tLangBtnRect = new Rect(cardLang.x + 215f, cardLang.y + 54f, 280f, 30f);
            if (Widgets.ButtonText(tLangBtnRect, tLangBtnText))
            {
                List<FloatMenuOption> lOpts = new List<FloatMenuOption>();
                string autoOptText = (string)"RUML_LanguageAuto".Translate(effFriendly);
                lOpts.Add(new FloatMenuOption(autoOptText, delegate()
                {
                    state.Settings.targetLanguage = "auto";
                    RUMLTranslationDetector.ScanRunningMods();
                }));

                if (LanguageDatabase.AllLoadedLanguages != null)
                {
                    foreach (LoadedLanguage l in LanguageDatabase.AllLoadedLanguages)
                    {
                        if (l != null && !string.IsNullOrEmpty(l.folderName))
                        {
                            string fName = RUMLFolderManager.NormalizeLanguageName(l.folderName);
                            string disp = string.IsNullOrEmpty(l.FriendlyNameNative) ? fName : (l.FriendlyNameNative + " (" + fName + ")");
                            lOpts.Add(new FloatMenuOption(disp, delegate()
                            {
                                state.Settings.targetLanguage = fName;
                                RUMLTranslationDetector.ScanRunningMods();
                            }));
                        }
                    }
                }
                Find.WindowStack.Add(new FloatMenu(lOpts));
            }

            string activeDirText = (string)"RUML_SettingsActiveGameFolder".Translate(effLang);
            Widgets.Label(new Rect(cardLang.x + 10f, cardLang.y + 92f, cardLang.width - 20f, 24f), "<color=#50E050>" + activeDirText + "</color>");

            curY += 137f;

            // =========================================================================
            // 2. APPLICATION MODE CARD
            // =========================================================================
            Rect cardApply = new Rect(leftX, curY, contentW, 105f);
            Widgets.DrawBoxSolid(cardApply, RUMLUI.ColorCardBg);
            Widgets.DrawHighlightIfMouseover(cardApply);

            string h2 = (string)"RUML_SettingsApplyHeader".Translate();
            Widgets.Label(new Rect(cardApply.x + 10f, cardApply.y + 8f, cardApply.width - 20f, 24f), "<color=#80D0FF><b>" + h2 + "</b></color>");

            Rect chkBoxRect = new Rect(cardApply.x + 10f, cardApply.y + 36f, 24f, 24f);
            Widgets.Checkbox(chkBoxRect.x, chkBoxRect.y, ref state.Settings.manualApplyMode);

            string modeLabel = (string)"RUML_ManualApplyMode".Translate();
            Rect modeLabelRect = new Rect(cardApply.x + 42f, cardApply.y + 36f, cardApply.width - 52f, 26f);
            Widgets.Label(modeLabelRect, modeLabel);

            string modeTip = (string)"RUML_ManualApplyModeTooltip".Translate();
            Text.Font = GameFont.Tiny;
            Widgets.Label(new Rect(cardApply.x + 42f, cardApply.y + 62f, cardApply.width - 52f, 36f), "<color=#A0A0A0>" + modeTip + "</color>");
            Text.Font = GameFont.Small;

            curY += 117f;

            // =========================================================================
            // 3. CLOUD CATALOG CONFIGURATION CARD
            // =========================================================================
            Rect cardCloud = new Rect(leftX, curY, contentW, 135f);
            Widgets.DrawBoxSolid(cardCloud, RUMLUI.ColorCardBg);
            Widgets.DrawHighlightIfMouseover(cardCloud);

            string h3 = (string)"RUML_SettingsCloudHeader".Translate();
            Widgets.Label(new Rect(cardCloud.x + 10f, cardCloud.y + 8f, cardCloud.width - 20f, 24f), "<color=#80D0FF><b>" + h3 + "</b></color>");

            string urlLabel = (string)"RUML_SettingsManifestUrl".Translate();
            Widgets.Label(new Rect(cardCloud.x + 10f, cardCloud.y + 34f, cardCloud.width - 20f, 22f), urlLabel);

            Rect urlFieldR = new Rect(cardCloud.x + 10f, cardCloud.y + 58f, cardCloud.width - 20f, 28f);
            state.Settings.cloudManifestUrl = Widgets.TextField(urlFieldR, state.Settings.cloudManifestUrl);

            // Row with 3 action buttons evenly spaced
            float btnSpacing = 10f;
            float btnW = (cardCloud.width - 20f - (btnSpacing * 2f)) / 3f;

            Rect resetUrlR = new Rect(cardCloud.x + 10f, cardCloud.y + 94f, btnW, 28f);
            string resetText = (string)"RUML_SettingsResetUrl".Translate();
            if (Widgets.ButtonText(resetUrlR, resetText))
            {
                state.Settings.cloudManifestUrl = RUMLSettings.DefaultManifestUrl;
            }
            TooltipHandler.TipRegion(resetUrlR, (string)"RUML_TipResetManifestUrl".Translate(RUMLSettings.DefaultManifestUrl));

            Rect expMfR = new Rect(resetUrlR.xMax + btnSpacing, cardCloud.y + 94f, btnW, 28f);
            string expMfText = (string)"RUML_ExportManifestTemplate".Translate();
            if (Widgets.ButtonText(expMfR, expMfText))
            {
                string f = RUMLCloudManager.ExportSampleManifest();
                Messages.Message((string)"RUML_MsgManifestTemplateSaved".Translate(f), MessageTypeDefOf.PositiveEvent, false);
            }
            TooltipHandler.TipRegion(expMfR, (string)"RUML_TipExportManifestTemplate".Translate());

            Rect openDirR = new Rect(expMfR.xMax + btnSpacing, cardCloud.y + 94f, btnW, 28f);
            string openTransDir = (string)"RUML_OpenTranslationsFolder".Translate();
            if (Widgets.ButtonText(openDirR, openTransDir))
            {
                RUMLCloudManager.OpenTranslationsFolderInExplorer();
            }
            TooltipHandler.TipRegion(openDirR, RUMLFolderManager.GetExternalTranslationsDir());

            curY += 147f;

            // =========================================================================
            // 4. UTILITIES & MAINTENANCE CARD
            // =========================================================================
            Rect cardUtils = new Rect(leftX, curY, contentW, 110f);
            Widgets.DrawBoxSolid(cardUtils, RUMLUI.ColorCardBg);
            Widgets.DrawHighlightIfMouseover(cardUtils);

            string h4 = (string)"RUML_SettingsUtilsHeader".Translate();
            Widgets.Label(new Rect(cardUtils.x + 10f, cardUtils.y + 8f, cardUtils.width - 20f, 24f), "<color=#80D0FF><b>" + h4 + "</b></color>");

            Rect reloadBtnR = new Rect(cardUtils.x + 10f, cardUtils.y + 36f, 320f, 30f);
            Color prevRelCol = GUI.color;
            GUI.color = RUMLUI.ColorAccentGreen;
            string relText = (string)"RUML_SettingsReloadLanguage".Translate();
            if (Widgets.ButtonText(reloadBtnR, relText))
            {
                RUMLFolderManager.ApplyFilter(state.Content, state.Settings);
                RUMLFolderManager.ReloadLanguage();
            }
            GUI.color = prevRelCol;

            Rect resetAuditR = new Rect(reloadBtnR.xMax + 10f, cardUtils.y + 36f, 280f, 30f);
            string resetAuditText = (string)"RUML_SettingsResetAudit".Translate();
            if (Widgets.ButtonText(resetAuditR, resetAuditText))
            {
                RUMLMod.InitDefaultAuditSelection(state.Settings);
                Messages.Message((string)"RUML_MsgAuditSelectionReset".Translate(), MessageTypeDefOf.PositiveEvent, false);
            }

            string aboutText = (string)"RUML_SettingsAbout".Translate();
            Text.Font = GameFont.Tiny;
            Widgets.Label(new Rect(cardUtils.x + 10f, cardUtils.y + 76f, cardUtils.width - 20f, 24f), "<color=#707070>" + aboutText + "</color>");
            Text.Font = GameFont.Small;

            Widgets.EndScrollView();
        }

    }
}
