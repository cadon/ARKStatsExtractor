using ARKBreedingStats.Library;
using ARKBreedingStats.values;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Threading;
using ARKBreedingStats.importExportGun;
using ARKBreedingStats.NamePatterns;
using ARKBreedingStats.SpeciesOptions;
using ARKBreedingStats.uiControls;
using ARKBreedingStats.utils;
using ARKBreedingStats.InfoGraphic;
using ARKBreedingStats.InfoGraphic.Modern;

namespace ARKBreedingStats.settings
{
    public partial class Settings : Form
    {
        private StatMultipliers[] _multSetter;
        private readonly CreatureCollection _cc;
        private ToolTip _tt;
        private Dictionary<string, string> _languages;
        public SettingsTabPages LastTabPageIndex;
        public bool LanguageChanged;
        public bool ColorRegionDisplayChanged;
        private CancellationTokenSource _cancellationTokenSource;
        private string _lastInfoGraphicBackgroundFolder;

        public Settings(CreatureCollection cc, SettingsTabPages page)
        {
            InitializeData();
            _cc = cc;
            CreateListOfProcesses();
            LoadSettings(cc);
            Localization();
            tabControlSettings.SelectTab((int)page);
            DialogResult = DialogResult.Ignore;
        }

        private const string DefaultOcrProcessNameAse = "ShooterGame";
        private const string DefaultOcrProcessNameAsa = "ArkAscended";

        /// <summary>
        /// Creates the list of currently running processes for an easy selection for the process the OCR uses to capture.
        /// </summary>
        private void CreateListOfProcesses()
        {
            // Wine doesn't support the Process.ProcessName getter and OCR doesn't work there currently
            try
            {
                cbbOCRApp.DataSource = System.Diagnostics.Process.GetProcesses()
                    .Select(p => new ProcessSelector { ProcessName = p.ProcessName, MainWindowTitle = p.MainWindowTitle })
                    .Where(pn =>
                        !string.IsNullOrEmpty(pn.MainWindowTitle)
                        && pn.ProcessName != "System"
                        && pn.ProcessName != "idle")
                    .Distinct()
                    .OrderBy(pn => pn.ProcessName)
                    .ToArray();
            }
            catch (InvalidOperationException)
            {
                // OCR currently doesn't work on Wine, so hide settings tab page
                tabControlSettings.TabPages.Remove(tabPageOCR);
            }
        }

        private struct ProcessSelector : IEquatable<ProcessSelector>
        {
            public string ProcessName;
            public string MainWindowTitle;
            public override string ToString() => $"{ProcessName} ({MainWindowTitle})";

            public bool Equals(ProcessSelector other) => ProcessName == other.ProcessName && MainWindowTitle == other.MainWindowTitle;

            public override bool Equals(object obj) => obj is ProcessSelector other && Equals(other);

            public override int GetHashCode()
            {
                unchecked
                {
                    return ((ProcessName != null ? ProcessName.GetHashCode() : 0) * 397) ^ (MainWindowTitle != null ? MainWindowTitle.GetHashCode() : 0);
                }
            }
        }

        private void cbOCRApp_SelectedIndexChanged(object sender, EventArgs e)
        {
            tbOCRCaptureApp.Text = (cbbOCRApp.SelectedItem is ProcessSelector ps) ? ps.ProcessName : null;
        }

        private void InitializeData()
        {
            InitializeComponent();
            DisplayServerMultiplierPresets();
            _tt = new ToolTip();

            var multiplierNames = new[]{("WildLevel", "PerLevelStatsMultiplier_DinoWild"),
                ("TameLevel", "PerLevelStatsMultiplier_DinoTamed"),
                ("TameAdd", "PerLevelStatsMultiplier_DinoTamed_Add"),
                ("TameAff", "PerLevelStatsMultiplier_DinoTamed_Affinity")};
            tlpStatMultipliers.ColumnCount = 5;
            tlpStatMultipliers.RowCount = Stats.StatsCount + 1;
            var colWidth = (int)(70 * UiUtils.UiScaling);
            for (var i = 0; i < 4; i++)
            {
                tlpStatMultipliers.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, colWidth));
                var lb = new Label { Text = multiplierNames[i].Item1, Anchor = AnchorStyles.Right };
                _tt.SetToolTip(lb, multiplierNames[i].Item2);
                tlpStatMultipliers.Controls.Add(lb, i + 1, 0);
            }
            _multSetter = new StatMultipliers[Stats.StatsCount];
            for (var s = 0; s < Stats.StatsCount; s++)
            {
                var lb = new Label { Text = $"[{s}] {Utils.StatName(s)}" };
                var inputControls = Enumerable.Range(0, 4).Select(i => new Nud { DecimalPlaces = 4, Increment = 0.1M, Maximum = 2_000_000_000, Width = colWidth }).ToArray();
                _multSetter[s] = new StatMultipliers(inputControls);
                tlpStatMultipliers.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                tlpStatMultipliers.Controls.Add(lb, 0, s + 1);
                // due to historical reasons the internally used indices are in the order add, aff, dom, wild
                // but it should be displayed in the order wild, dom, add, aff
                var displayOrder = new[] { 2, 3, 1, 0 };
                for (var i = 0; i < 4; i++)
                    tlpStatMultipliers.Controls.Add(inputControls[i], displayOrder[i] + 1, s + 1);
            }

            CbHideInvisibleColorRegions.Visible = Values.V.InvisibleColorRegionsExist;

            // set neutral numbers for stat-multipliers to the default values to easier see what is non-default
            ServerMultipliers officialMultipliers = Values.V.serverMultipliersPresets.GetPreset(ServerMultipliersPresets.Official);
            for (int s = 0; s < Stats.StatsCount; s++)
            {
                if (s < officialMultipliers.statMultipliers.Length)
                    _multSetter[s].SetNeutralValues(officialMultipliers.statMultipliers[s]);
                else _multSetter[s].SetNeutralValues(null);
            }
            nudTamingSpeed.NeutralNumber = 1;
            nudDinoCharacterFoodDrain.NeutralNumber = 1;
            NudWildDinoCharacterFoodDrainMultiplier.NeutralNumber = 1;
            NudWildDinoTorporDrainMultiplier.NeutralNumber = 1;
            nudTamedDinoCharacterFoodDrain.NeutralNumber = 1;
            nudMatingInterval.NeutralNumber = 1;
            nudMatingSpeed.NeutralNumber = 1;
            nudEggHatchSpeed.NeutralNumber = 1;
            nudBabyMatureSpeed.NeutralNumber = 1;
            nudBabyCuddleInterval.NeutralNumber = 1;
            nudBabyImprintAmount.NeutralNumber = 1;
            nudBabyImprintingStatScale.NeutralNumber = 1;
            nudBabyFoodConsumptionSpeed.NeutralNumber = 1;
            // event
            nudTamingSpeedEvent.NeutralNumber = 1.5M;
            nudDinoCharacterFoodDrainEvent.NeutralNumber = 1;
            nudTamedDinoCharacterFoodDrainEvent.NeutralNumber = 1;
            nudMatingIntervalEvent.NeutralNumber = 1;
            nudEggHatchSpeedEvent.NeutralNumber = 1;
            nudBabyMatureSpeedEvent.NeutralNumber = 1;
            nudBabyCuddleIntervalEvent.NeutralNumber = 1;
            nudBabyImprintAmountEvent.NeutralNumber = 1;
            nudBabyFoodConsumptionSpeedEvent.NeutralNumber = 1;

            customSCStarving.Title = "Starving: ";
            customSCWakeup.Title = "Wakeup: ";
            customSCBirth.Title = "Birth: ";
            customSCCustom.Title = "Custom: ";

            fileSelectorExtractedSaveFolder.IsFile = false;

            Disposed += Settings_Disposed;
            LanguageChanged = false;

            // Tooltips
            _tt.SetToolTip(NudBackupEveryMinutes, "If the value is 0 then every time something is changed a backup file is created.\nThis can create very similar backup files and potential data losses could be overwritten fast.\nA value of 5 is recommended.");
            _tt.SetToolTip(chkCollectionSync, "If checked, the tool automatically reloads the library if it was changed. Use this if multiple persons edit the file, e.g. via a shared folder.\nIt's recommended to check this along with \"Auto save\"");
            _tt.SetToolTip(checkBoxAutoSave, "If checked, the library is saved after each change automatically.\nIt's recommended to check this along with \"Auto load collection file\"");
            _tt.SetToolTip(nudMaxGraphLevel, "This number defines the level that is shown as maximum in the charts.\nUsually it's good to set this value to one third of the max wild level.");
            _tt.SetToolTip(chkbSpeechRecognition, "If the overlay is enabled, you can ask via the microphone for taming-infos,\ne.g.\"Argentavis level 30\" to display basic taming-infos in the overlay");
            _tt.SetToolTip(labelBabyFoodConsumptionSpeed, "BabyFoodConsumptionSpeedMultiplier");
            _tt.SetToolTip(checkBoxDisplayHiddenStats, "Enable if you have the oxygen-values of all creatures, e.g. by using a mod.");
            _tt.SetToolTip(labelEvent, "These values are used if the Event-Checkbox under the species-selector is selected.");
            _tt.SetToolTip(cbConsiderWildLevelSteps, "Enable to sort out all level-combinations that are not possible for naturally spawned creatures.\nThe step is max-wild-level / 30 by default, e.g. with a max wildlevel of 150, only creatures with levels that are a multiple of 5 are possible (can be different with mods).\nDisable if there are creatures that have other levels, e.g. spawned in by an admin.");
            _tt.SetToolTip(cbSingleplayerSettings, "Check this if you have enabled the \"Singleplayer-Settings\" in your game. This settings adjusts some of the multipliers again.");
            _tt.SetToolTip(CbAtlasSettings, "Check this if you use this tool with creatures from the game ATLAS. This settings adjusts some of the multipliers to match the ones of ATLAS.");
            _tt.SetToolTip(cbAllowMoreThanHundredImprinting, "Enable this if on your server more than 100% imprinting are possible, e.g. with the mod S+ with a Nanny");
            _tt.SetToolTip(cbDevTools, "Shows extra tabs for multiplier-testing and extraction test-cases.");
            _tt.SetToolTip(nudMaxServerLevel, "The max level allowed on the server. Currently creatures with more than 450 levels will be deleted on official servers.\nA creature that can be potentially have a higher level than this (if maximally leveled up) will be marked with a orange-red text in the library.\nSet to 0 to disable a warning in the loaded library.");
            _tt.SetToolTip(lbMaxTotalLevel, "The max level allowed on the server. Currently creatures with more than 450 levels will be deleted on official servers.\nThis limit can be enabled on unoffical servers with the setting DestroyTamesOverLevelClamp.\nA creature in this library that can be potentially have a higher level than this (if maximally leveled up) will be marked with a orange-red text in the library.\nSet to 0 to disable a warning in the loaded library.");
            _tt.SetToolTip(CbExportFileRenameAfterImport, "Use a pattern to create the new file name, a subset of the keywords and functions from the naming pattern work.");
            _tt.SetToolTip(CbHighlightAdjustedMultipliers, "Highlight multipliers that are set to non-official values.\nDoes not update on multiplier change, this button needs to be rechecked then.\nCan be used to share screenshots of these settings.");
            _tt.SetToolTip(LbLanguage2, "Here you can specify a different language for exported data, e.g. the info graphics.");
            _tt.SetToolTip(BtInfoGraphicColorTextOutlineAuto, "Set outline color automatically based on the text color");
            _tt.SetToolTip(CbInfoGraphicColorsByCreature, "Sets the colors of text, background and border based on the main color of the creature while using the lightness of the set colors");
            _tt.SetToolTip(CbInfoGraphicTintBackgroundByCreature, "Tints the background image based on the main color of the creature while using the lightness of the background color");
            _tt.SetToolTip(CbSwitchFoodBonus, "The food stat values are used differently by ASA since a patch in November 2026.\nThis option tries to compensate that to allow extractions.\nThis setting has no effect when in ASE mode.");

            // localizations / translations
            // for a new translation
            // * a file local/strings.[languageCode].resx needs to exist.
            // * reference translator in aboutBox
            // * the compiler created dll-file needs to be added to the installer files: edit the file setup.iss in the repository base folder.
            // * the entry in the dictionary below needs to be added
            _languages = new Dictionary<string, string>
            {
                { "Deutsch", "de"},
                { "English", "en"},
                { "Español", "es"},
                { "Français", "fr"},
                { "Italiano", "it"},
                { "日本語", "ja"},
                { "Polski", "pl"},
                { "Português do Brasil", "pt-BR"},
                { "русский", "ru"},
                { "Türkçe", "tr"},
                { "简体中文", "zh"},
                { "繁體中文", "zh-TW"}
            };

            CbbLanguage.Items.Add(Loc.S("SystemLanguage"));
            CbbLanguage2.Items.Add("-"); // indicates no secondary language, i.e. the same as primary

            foreach (string l in _languages.Keys)
            {
                CbbLanguage.Items.Add(l);
                CbbLanguage2.Items.Add(l);
            }

            _languages[Loc.S("SystemLanguage")] = string.Empty;

            foreach (var cm in Enum.GetNames(typeof(UiColors.ColorMode)))
                CbbColorMode.Items.Add(cm);

            CbbAppTheme.Items.Add("System");
            CbbAppTheme.Items.Add("Light");
            CbbAppTheme.Items.Add("Dark");

            var availableFonts = FontFamily.Families.Select(f => f.Name).ToArray();
            CbbInfoGraphicFontName.Items.AddRange(availableFonts);
            CbbInfoGraphicModernFontName.Items.AddRange(availableFonts);
            CbbAppDefaultFontName.Items.AddRange(availableFonts);

            CbbInfoGraphicBackgroundResizing.DataSource = Enum.GetValues<InfoGraphicSettings.BackgroundImageResizings>();

            CbbInfoGraphicStyle.Items.Add("Classic");
            CbbInfoGraphicStyle.Items.Add("Modern");
            CbbInfoGraphicModernTheme.Items.Add("Dark");
            CbbInfoGraphicModernTheme.Items.Add("Light");
            CbbInfoGraphicModernValueDisplay.Items.Add("Current");
            CbbInfoGraphicModernValueDisplay.Items.Add("Breeding");
            CbbInfoGraphicModernValueDisplay.Items.Add("Breeding | current");
            CbbInfoGraphicModernRegionNames.Items.Add("Never");
            CbbInfoGraphicModernRegionNames.Items.Add("Only without creature image");
            CbbInfoGraphicModernRegionNames.Items.Add("Always");
        }

        private void LoadSettings(CreatureCollection cc)
        {
            if (cc.serverMultipliers?.statMultipliers != null)
            {
                for (int s = 0; s < Stats.StatsCount; s++)
                {
                    if (s < cc.serverMultipliers.statMultipliers.Length && cc.serverMultipliers.statMultipliers[s].Length > 3)
                    {
                        _multSetter[s].Multipliers = cc.serverMultipliers.statMultipliers[s];
                    }
                    else _multSetter[s].Multipliers = null;
                }
            }
            cbSingleplayerSettings.Checked = cc.serverMultipliers?.SinglePlayerSettings == true;
            CbAtlasSettings.Checked = _cc.serverMultipliers?.AtlasSettings == true;
            CbSwitchFoodBonus.Checked = Properties.Settings.Default.SwitchFoodTaTm;
            if (_cc.Game == Ark.Asa)
            {
                RbGameAsa.Checked = true;
            }
            else
            {
                CbAllowSpeedLeveling.Visible = false;
            }

            switch (Properties.Settings.Default.NewLibraryGame)
            {
                case Ark.Game.Ase: RbNewLibraryGameAse.Checked = true; break;
                case Ark.Game.Asa: RbNewLibraryGameAsa.Checked = true; break;
                case Ark.Game.SameAsBefore: RbNewLibraryGameKeep.Checked = true; break;
                default: RbNewLibraryGameAskEachTime.Checked = true; break;
            }

            nudMaxDomLevels.ValueSave = cc.maxDomLevel;
            numericUpDownMaxBreedingSug.ValueSave = cc.maxBreedingSuggestions;
            nudMaxWildLevels.ValueSave = cc.maxWildLevel;
            nudMaxServerLevel.ValueSave = cc.maxServerLevel > 0 ? cc.maxServerLevel : 0;
            nudMaxGraphLevel.ValueSave = cc.maxChartLevel;
            CbAllowSpeedLeveling.Checked = cc.serverMultipliers?.AllowSpeedLeveling ?? false;
            CbAllowFlyerSpeedLeveling.Checked = cc.serverMultipliers?.AllowFlyerSpeedLeveling ?? false;
            #region Non-event multiplier
            var multipliers = cc.serverMultipliers;
            if (multipliers == null)
            {
                multipliers = new ServerMultipliers();
            }
            nudMatingSpeed.ValueSave = (decimal)multipliers.MatingSpeedMultiplier;
            nudMatingInterval.ValueSave = (decimal)multipliers.MatingIntervalMultiplier;
            nudEggHatchSpeed.ValueSave = (decimal)multipliers.EggHatchSpeedMultiplier;
            nudBabyMatureSpeed.ValueSave = (decimal)multipliers.BabyMatureSpeedMultiplier;
            nudBabyImprintingStatScale.ValueSave = (decimal)multipliers.BabyImprintingStatScaleMultiplier;
            nudBabyCuddleInterval.ValueSave = (decimal)multipliers.BabyCuddleIntervalMultiplier;
            nudBabyImprintAmount.ValueSave = (decimal)multipliers.BabyImprintAmountMultiplier;
            nudTamingSpeed.ValueSave = (decimal)multipliers.TamingSpeedMultiplier;
            nudDinoCharacterFoodDrain.ValueSave = (decimal)multipliers.DinoCharacterFoodDrainMultiplier;
            NudWildDinoCharacterFoodDrainMultiplier.ValueSave = (decimal)multipliers.WildDinoCharacterFoodDrainMultiplier;
            NudWildDinoTorporDrainMultiplier.ValueSave = (decimal)multipliers.WildDinoTorporDrainMultiplier;
            nudTamedDinoCharacterFoodDrain.ValueSave = (decimal)multipliers.TamedDinoCharacterFoodDrainMultiplier;
            nudBabyFoodConsumptionSpeed.ValueSave = (decimal)multipliers.BabyFoodConsumptionSpeedMultiplier;
            #endregion
            #region event-multiplier
            multipliers = cc.serverMultipliersEvents ?? multipliers;
            nudBabyCuddleIntervalEvent.ValueSave = (decimal)multipliers.BabyCuddleIntervalMultiplier;
            nudBabyImprintAmountEvent.ValueSave = (decimal)multipliers.BabyImprintAmountMultiplier;
            nudTamingSpeedEvent.ValueSave = (decimal)multipliers.TamingSpeedMultiplier;
            nudDinoCharacterFoodDrainEvent.ValueSave = (decimal)multipliers.DinoCharacterFoodDrainMultiplier;
            nudTamedDinoCharacterFoodDrainEvent.ValueSave = (decimal)multipliers.TamedDinoCharacterFoodDrainMultiplier;
            nudMatingIntervalEvent.ValueSave = (decimal)multipliers.MatingIntervalMultiplier;
            nudEggHatchSpeedEvent.ValueSave = (decimal)multipliers.EggHatchSpeedMultiplier;
            nudBabyMatureSpeedEvent.ValueSave = (decimal)multipliers.BabyMatureSpeedMultiplier;
            nudBabyFoodConsumptionSpeedEvent.ValueSave = (decimal)multipliers.BabyFoodConsumptionSpeedMultiplier;
            #endregion

            TbRemoteServerSettingsUri.Text = cc.ServerSettingsUriSource;
            checkBoxAutoSave.Checked = Properties.Settings.Default.autosave;
            chkCollectionSync.Checked = Properties.Settings.Default.syncCollection;
            NudWaitBeforeAutoLoad.ValueSave = Properties.Settings.Default.WaitBeforeAutoLoadMs;
            NudBackupEveryMinutes.ValueSave = Properties.Settings.Default.BackupEveryMinutes;
            NudKeepBackupFilesCount.ValueSave = Properties.Settings.Default.BackupFileCount;
            SetFolderSelectionButton(BtBackupFolder, Properties.Settings.Default.BackupFolder, true);

            chkbSpeechRecognition.Checked = Properties.Settings.Default.SpeechRecognition;
            if (Properties.Settings.Default.celsius) radioButtonCelsius.Checked = true;
            else radioButtonFahrenheit.Checked = true;
            cbIgnoreSexInBreedingPlan.Checked = Properties.Settings.Default.IgnoreSexInBreedingPlan;

            #region extractor
            checkBoxDisplayHiddenStats.Checked = Properties.Settings.Default.DisplayHiddenStats;
            CbSetMutationLevelsExtractor.Checked = Properties.Settings.Default.MoveMutationLevelsOnExtractionIfUnique;
            CbExtractorConvertWildTorporTotalLevel.Checked = Properties.Settings.Default.ExtractorConvertWildTorporTotalLevel;
            #endregion

            CbbAppDefaultFontName.Text = Properties.Settings.Default.DefaultFontName;
            nudDefaultFontSize.Value = (decimal)Properties.Settings.Default.DefaultFontSize;

            CbKeepMultipliersForNewLibrary.Checked = Properties.Settings.Default.KeepMultipliersForNewLibrary;

            GbImgCacheLocalAppData.Visible = !Updater.Updater.IsProgramInstalled; // setting is only relevant for portable app
            CbImgCacheUseLocalAppData.Checked = Properties.Settings.Default.ImgCacheUseLocalAppData || Updater.Updater.IsProgramInstalled;

            #region overlay
            nudOverlayInfoDuration.ValueSave = Properties.Settings.Default.OverlayInfoDuration;
            nudOverlayTimerPosX.ValueSave = Properties.Settings.Default.OverlayTimerPosition.X;
            nudOverlayTimerPosY.ValueSave = Properties.Settings.Default.OverlayTimerPosition.Y;
            nudOverlayInfoPosDFR.ValueSave = Properties.Settings.Default.OverlayInfoPosition.X;
            nudOverlayInfoPosY.ValueSave = Properties.Settings.Default.OverlayInfoPosition.Y;
            nudOverlayInfoWidth.ValueSave = Properties.Settings.Default.OverlayInfoSize.Width;
            nudOverlayInfoHeight.ValueSave = Properties.Settings.Default.OverlayInfoSize.Height;
            cbCustomOverlayLocation.Checked = Properties.Settings.Default.UseCustomOverlayLocation;
            nudCustomOverlayLocX.ValueSave = Properties.Settings.Default.CustomOverlayLocation.X;
            nudCustomOverlayLocY.ValueSave = Properties.Settings.Default.CustomOverlayLocation.Y;
            CbOverlayDisplayInheritance.Checked = Properties.Settings.Default.DisplayInheritanceInOverlay;
            #endregion

            #region Timers
            cbTimersInOverlayAutomatically.Checked = Properties.Settings.Default.DisplayTimersInOverlayAutomatically;
            cbKeepExpiredTimersInOverlay.Checked = Properties.Settings.Default.KeepExpiredTimersInOverlay;
            cbDeleteExpiredTimersOnSaving.Checked = Properties.Settings.Default.DeleteExpiredTimersOnSaving;
            #endregion

            #region OCR
            cbShowOCRButton.Checked = Properties.Settings.Default.showOCRButton;
            nudWaitBeforeScreenCapture.ValueSave = Properties.Settings.Default.waitBeforeScreenCapture;
            nudWhiteThreshold.ValueSave = Properties.Settings.Default.OCRWhiteThreshold;
            tbOCRCaptureApp.Text = Properties.Settings.Default.OCRApp;
            CbOCRFromClipboard.Checked = Properties.Settings.Default.OCRFromClipboard;
            var rec = Properties.Settings.Default.OCRFromRectangle;
            NudOCRClipboardCropLeft.ValueSave = rec.Left;
            NudOCRClipboardCropTop.ValueSave = rec.Top;
            NudOCRClipboardCropWidth.ValueSave = rec.Width;
            NudOCRClipboardCropHeight.ValueSave = rec.Height;
            cbOCRIgnoreImprintValue.Checked = Properties.Settings.Default.OCRIgnoresImprintValue;
            NudOverlayRelativeFontSize.ValueSave = (decimal)Properties.Settings.Default.OverlayRelativeFontSize;
            #endregion

            customSCStarving.SoundFile = Properties.Settings.Default.soundStarving;
            customSCWakeup.SoundFile = Properties.Settings.Default.soundWakeup;
            customSCBirth.SoundFile = Properties.Settings.Default.soundBirth;
            customSCCustom.SoundFile = Properties.Settings.Default.soundCustom;

            tbPlayAlarmsSeconds.Text = Properties.Settings.Default.playAlarmTimes;

            cbConsiderWildLevelSteps.Checked = cc.considerWildLevelSteps;
            nudWildLevelStep.ValueSave = cc.wildLevelStep;
            cbInventoryCheck.Checked = Properties.Settings.Default.inventoryCheckTimer;
            cbAllowMoreThanHundredImprinting.Checked = cc.allowMoreThanHundredImprinting;
            CbHighlightLevel255.Checked = Properties.Settings.Default.Highlight255Level;

            #region InfoGraphic

            nudInfoGraphicHeight.ValueSave = Properties.Settings.Default.InfoGraphicHeight;
            CbInfoGraphicDisplayMaxWildLevel.Checked = Properties.Settings.Default.InfoGraphicShowMaxWildLevel;
            if (Properties.Settings.Default.InfoGraphicWithDomLevels)
                RbInfoGraphicDomValues.Checked = true;
            else
                RbInfoGraphicBreedingValues.Checked = true;
            CbInfoGraphicSumWildMut.Checked = Properties.Settings.Default.InfoGraphicDisplaySumWildMut;
            CbbInfoGraphicFontName.Text = Properties.Settings.Default.InfoGraphicFontName;
            CbInfoGraphicMutationCounter.Checked = Properties.Settings.Default.InfoGraphicDisplayMutations;
            CbInfoGraphicGenerations.Checked = Properties.Settings.Default.InfoGraphicDisplayGeneration;
            CbInfoGraphicCreatureName.Checked = Properties.Settings.Default.InfoGraphicDisplayName;
            BtInfoGraphicBackColor.SetBackColorAndAccordingForeColor(Color.FromArgb(255, Properties.Settings.Default.InfoGraphicBackColor));
            BtInfoGraphicForeColor.SetBackColorAndAccordingForeColor(Color.FromArgb(255, Properties.Settings.Default.InfoGraphicForeColor));
            BtInfoGraphicBorderColor.SetBackColorAndAccordingForeColor(Color.FromArgb(255, Properties.Settings.Default.InfoGraphicBorderColor));
            BtInfoGraphicTextOutlineColor.SetBackColorAndAccordingForeColor(Color.FromArgb(255, Properties.Settings.Default.InfoGraphicTextOutlineColor));
            BtInfoGraphicCreatureOutlineColor.SetBackColorAndAccordingForeColor(Color.FromArgb(255, Properties.Settings.Default.InfoGraphicCreatureOutlineColor));
            NudInfoGraphicBorderWidth.ValueSave = Properties.Settings.Default.InfoGraphicBorderWidth;
            NudInfoGraphicBorderRadius.ValueSave = (decimal)Properties.Settings.Default.InfoGraphicBorderRadius;
            NudInfoGraphicTextOutlineWidth.ValueSave = (decimal)Properties.Settings.Default.InfoGraphicTextOutlineWidth;
            NudInfoGraphicBgAlpha.ValueSave = Properties.Settings.Default.InfoGraphicBackColor.A;
            NudInfoGraphicFgAlpha.ValueSave = Properties.Settings.Default.InfoGraphicForeColor.A;
            NudInfoGraphicBorderAlpha.ValueSave = Properties.Settings.Default.InfoGraphicBorderColor.A;
            NudInfoGraphicTextOutlineAlpha.ValueSave = Properties.Settings.Default.InfoGraphicTextOutlineColor.A;
            NudInfoGraphicCreatureOutlineAlpha.ValueSave = Properties.Settings.Default.InfoGraphicCreatureOutlineColor.A;
            NudInfoGraphicCreatureOutlineWidth.ValueSave = Properties.Settings.Default.InfoGraphicCreatureOutlineWidth;
            NudInfoGraphicCreatureOutlineBlurring.ValueSave = (decimal)Properties.Settings.Default.InfoGraphicCreatureOutlineBlurring;
            NudInfoGraphicCreatureScaling.ValueSave = (decimal)Properties.Settings.Default.InfoGraphicCreatureScaling;
            NudInfoGraphicPaddingTop.ValueSave = Properties.Settings.Default.InfoGraphicPadding?[0] ?? 0;
            NudInfoGraphicPaddingRight.ValueSave = Properties.Settings.Default.InfoGraphicPadding?[1] ?? 0;
            NudInfoGraphicPaddingBottom.ValueSave = Properties.Settings.Default.InfoGraphicPadding?[2] ?? 0;
            NudInfoGraphicPaddingLeft.ValueSave = Properties.Settings.Default.InfoGraphicPadding?[3] ?? 0;
            CbInfoGraphicAddRegionNames.Checked = Properties.Settings.Default.InfoGraphicExtraRegionNames;
            CbInfoGraphicColorRegionNamesIfNoImage.Checked = Properties.Settings.Default.InfoGraphicShowRegionNamesIfNoImage;
            CbInfoGraphicStatValues.Checked = Properties.Settings.Default.InfoGraphicShowStatValues;
            InfoGraphicBackgroundImagePath = Properties.Settings.Default.InfoGraphicBackgroundImagePath;
            CbbInfoGraphicBackgroundResizing.SelectedItem = Properties.Settings.Default.InfoGraphicBackgroundSizing;
            CbInfoGraphicColorsByCreature.Checked = Properties.Settings.Default.InfographicColorByCreature;
            CbInfoGraphicTintBackgroundByCreature.Checked = Properties.Settings.Default.InfographicTintBackgroundImage;
            // modern style
            CbbInfoGraphicStyle.SelectedIndex = ClampIndex(Properties.Settings.Default.InfoGraphicStyle, CbbInfoGraphicStyle);
            NudInfoGraphicModernWidth.ValueSave = Properties.Settings.Default.InfoGraphicModernWidth;
            CbbInfoGraphicModernTheme.SelectedIndex = ClampIndex(Properties.Settings.Default.InfoGraphicModernTheme, CbbInfoGraphicModernTheme);
            CbbInfoGraphicModernValueDisplay.SelectedIndex = ClampIndex(Properties.Settings.Default.InfoGraphicModernValueDisplay, CbbInfoGraphicModernValueDisplay);
            CbbInfoGraphicModernRegionNames.SelectedIndex = ClampIndex(Properties.Settings.Default.InfoGraphicModernRegionNames, CbbInfoGraphicModernRegionNames);
            CbbInfoGraphicModernFontName.Text = Properties.Settings.Default.InfoGraphicModernFontName;
            BtInfoGraphicModernAccentColor.SetBackColorAndAccordingForeColor(Color.FromArgb(255, Properties.Settings.Default.InfoGraphicModernAccentColor));
            SetModernBackColorButton(Properties.Settings.Default.InfoGraphicModernBackColor);
            CbInfoGraphicModernAccentFromCreature.Checked = Properties.Settings.Default.InfoGraphicModernAccentFromCreature;
            CbInfoGraphicModernBarsByLevelQuality.Checked = Properties.Settings.Default.InfoGraphicModernBarsByLevelQuality;
            CbInfoGraphicModernShowCreatureName.Checked = Properties.Settings.Default.InfoGraphicModernShowCreatureName;
            CbInfoGraphicModernShowSpecies.Checked = Properties.Settings.Default.InfoGraphicModernShowSpecies;
            CbInfoGraphicModernShowGeneration.Checked = Properties.Settings.Default.InfoGraphicModernShowGeneration;
            CbInfoGraphicModernShowMaxWildLevel.Checked = Properties.Settings.Default.InfoGraphicModernShowMaxWildLevel;
            CbInfoGraphicModernSumWildMut.Checked = Properties.Settings.Default.InfoGraphicModernSumWildMut;
            CbInfoGraphicModernArtworkHalo.Checked = Properties.Settings.Default.InfoGraphicModernArtworkHalo;
            CbInfoGraphicModernShowSpeciesSuffixes.Checked = Properties.Settings.Default.InfoGraphicModernShowSpeciesSuffixes;
            CbInfoGraphicModernShowStatValues.Checked = Properties.Settings.Default.InfoGraphicModernShowStatValues;
            CbInfoGraphicModernShowColors.Checked = Properties.Settings.Default.InfoGraphicModernShowColors;
            CbInfoGraphicModernShowMutations.Checked = Properties.Settings.Default.InfoGraphicModernShowMutations;
            CbInfoGraphicModernTransparentBackground.Checked = Properties.Settings.Default.InfoGraphicModernTransparentBackground;
            UpdateInfoGraphicStyleControlVisibility();
            // stitching
            NudInfoGraphicStitchMaxWidth.ValueSave = Properties.Settings.Default.InfoGraphicStitchMaxWidth;
            NudInfoGraphicStitchGap.ValueSave = Properties.Settings.Default.InfoGraphicStitchGap;
            NudInfoGraphicStitchBackgroundOpacity.ValueSave = Properties.Settings.Default.InfoGraphicStitchBackground.A;
            BtInfoGraphicStitchBackgroundColor.SetBackColorAndAccordingForeColor(Color.FromArgb(255, Properties.Settings.Default.InfoGraphicStitchBackground));

            #endregion

            #region library

            CbPauseGrowingTimerAfterAdding.Checked = Properties.Settings.Default.PauseGrowingTimerAfterAddingBaby;
            cbCreatureColorsLibrary.Checked = Properties.Settings.Default.showColorsInLibrary;
            cbApplyGlobalSpeciesToLibrary.Checked = Properties.Settings.Default.ApplyGlobalSpeciesToLibrary;
            CbLibrarySelectSelectedSpeciesOnLoad.Checked = Properties.Settings.Default.LibrarySelectSelectedSpeciesOnLoad;
            cbLibraryHighlightTopCreatures.Checked = Properties.Settings.Default.LibraryHighlightTopCreatures;
            CbConsiderWastedStatsForTopCreatures.Checked = Properties.Settings.Default.ConsiderWastedStatsForTopCreatures;
            CbNaturalSorting.Checked = Properties.Settings.Default.UseNaturalSort;
            CbNaturalSortIgnoreSpaces.Enabled = Properties.Settings.Default.UseNaturalSort;
            CbNaturalSortIgnoreSpaces.Checked = Properties.Settings.Default.NaturalSortIgnoreSpaces;
            CbDisplayLibraryCreatureIndex.Checked = Properties.Settings.Default.DisplayLibraryCreatureIndex;
            CbLibraryDisplayZeroMutationLevels.Checked = Properties.Settings.Default.LibraryDisplayZeroMutationLevels;
            CbLibraryShowStatLevelsThatCannotLevelup.Checked = Properties.Settings.Default.LibraryShowStatLevelsThatCannotLevelup;
            CbLibraryGenerateNameWarnTooLongName.Checked = Properties.Settings.Default.DisplayWarningAboutTooLongNameGenerated;
            CbCopyNameToClipboardWhenAppliedInLibrary.Checked = Properties.Settings.Default.CopyNameToClipboardWhenAppliedInLibrary;

            #endregion

            #region import exported
            if (Properties.Settings.Default.ExportCreatureFolders != null)
            {
                foreach (string path in Properties.Settings.Default.ExportCreatureFolders)
                {
                    aTExportFolderLocationsBindingSource.Add(ATImportExportedFolderLocation.CreateFromString(path));
                }

            }
            dataGridViewExportFolders.DataBindingComplete += (s, e) => HighlightDefaultImportExportFolderEntry();
            dataGridView_FileLocations.DataBindingComplete += (s, e) => HighlightMissingFilesInImportSaveFileView();
            nudWarnImportMoreThan.Value = Properties.Settings.Default.WarnWhenImportingMoreCreaturesThan;
            CbApplyNamingPatternOnImportAlways.Checked = Properties.Settings.Default.applyNamePatternOnAutoImportAlways;
            cbApplyNamePatternOnImportOnEmptyNames.Checked = Properties.Settings.Default.applyNamePatternOnImportIfEmptyName;
            cbApplyNamePatternOnImportOnNewCreatures.Checked = Properties.Settings.Default.applyNamePatternOnAutoImportForNewCreatures;
            CbIgnoreIngameNameIfAlreadyImported.Checked = Properties.Settings.Default.IgnoreIngameNameIfAlreadyImported;
            cbCopyPatternNameToClipboard.Checked = Properties.Settings.Default.copyNameToClipboardOnImportWhenAutoNameApplied;
            CbCopyNameToClipboardOnImport.Checked = Properties.Settings.Default.CopyNameToClipboardOnImport;
            cbAutoImportExported.Checked = Properties.Settings.Default.AutoImportExportedCreatures;
            CbAutoExtractAddToLibrary.Checked = Properties.Settings.Default.OnAutoImportAddToLibrary;
            cbPlaySoundOnAutomaticImport.Checked = Properties.Settings.Default.PlaySoundOnAutoImport;
            CbImportPlaySoundColorFeedback.Checked = Properties.Settings.Default.PlayColorSoundOnAutoImport;
            cbMoveImportedFileToSubFolder.Checked = Properties.Settings.Default.MoveAutoImportedFileToSubFolder;
            SetFolderSelectionButton(BtImportArchiveFolder, Properties.Settings.Default.ImportExportedArchiveFolder);
            cbDeleteAutoImportedFile.Checked = Properties.Settings.Default.DeleteAutoImportedFile;
            CbExportFileRenameAfterImport.Checked = Properties.Settings.Default.AutoImportedExportFileRename;
            TbExportFileRename.Text = Properties.Settings.Default.AutoImportedExportFileRenamePattern;
            CbAutoImportSuccessGotoLibrary.Checked = Properties.Settings.Default.AutoImportGotoLibraryAfterSuccess;
            CbBringToFrontOnImportExportIssue.Checked = Properties.Settings.Default.ImportExportedBringToFrontOnIssue;
            nudImportLowerBoundTE.ValueSave = (decimal)Properties.Settings.Default.ImportLowerBoundTE * 100;
            if (Properties.Settings.Default.ImportExportUseTamerStringForOwner)
                RbTamerStringForOwner.Checked = true;
            else
                RbTamerStringForTribe.Checked = true;
            #endregion

            #region import savegame
            if (Properties.Settings.Default.arkSavegamePaths != null)
            {
                foreach (string path in Properties.Settings.Default.arkSavegamePaths)
                {
                    aTImportFileLocationBindingSource.Add(ATImportFileLocation.CreateFromString(path));
                }
            }
            fileSelectorExtractedSaveFolder.Link = Properties.Settings.Default.savegameExtractionPath;

            cbImportUpdateCreatureStatus.Checked = cc.changeCreatureStatusOnSavegameImport;
            textBoxImportTribeNameFilter.Text = Properties.Settings.Default.ImportTribeNameFilter;
            cbIgnoreUnknownBPOnSaveImport.Checked = Properties.Settings.Default.IgnoreUnknownBlueprintsOnSaveImport;
            cbSaveImportCryo.Checked = Properties.Settings.Default.SaveImportCryo;
            CbImportUnclaimedBabies.Checked = Properties.Settings.Default.SaveFileImportUnclaimedBabies;
            #endregion

            #region Export for spreadsheet

            var exportFields = Properties.Settings.Default.CreatureTableExportFields;
            if (exportFields != null)
            {
                foreach (ExportImportCreatures.TableExportFields f in exportFields)
                    ClbExportSpreadsheetFields.Items.Add(f, true);
            }

            foreach (ExportImportCreatures.TableExportFields f in Enum.GetValues(typeof(ExportImportCreatures.TableExportFields)))
            {
                if (exportFields?.Contains((int)f) ?? false) continue;
                ClbExportSpreadsheetFields.Items.Add(f, false);
            }

            #endregion

            NudSpeciesSelectorCountLastUsed.ValueSave = Properties.Settings.Default.SpeciesSelectorCountLastSpecies;

            CbStreamerMode.Checked = Properties.Settings.Default.StreamerMode;
            CbDisplayServerTokenPopup.Checked = Properties.Settings.Default.DisplayPopupForServerToken;
            cbDevTools.Checked = Properties.Settings.Default.DevTools;

            cbPrettifyJSON.Checked = Properties.Settings.Default.prettifyCollectionJson;

            cbAdminConsoleCommandWithCheat.Checked = Properties.Settings.Default.AdminConsoleCommandWithCheat;

            CbAskSaveSettingsOnClose.Checked = Properties.Settings.Default.AskSaveSettingsOnClose;

            string langKey = _languages.FirstOrDefault(x => x.Value == Properties.Settings.Default.language).Key ?? string.Empty;
            int langI = CbbLanguage.Items.IndexOf(langKey);
            CbbLanguage.SelectedIndex = langI == -1 ? 0 : langI;

            langKey = _languages.FirstOrDefault(x => x.Value == Properties.Settings.Default.language2).Key ?? string.Empty;
            langI = CbbLanguage2.Items.IndexOf(langKey);
            CbbLanguage2.SelectedIndex = langI == -1 ? 0 : langI;

            CbHideInvisibleColorRegions.Checked = Properties.Settings.Default.HideInvisibleColorRegions;
            CbAlwaysShowAllColorRegions.Checked = Properties.Settings.Default.AlwaysShowAllColorRegions;
            CbColorIdOnColorRegionButton.Checked = Properties.Settings.Default.ShowColorIdOnRegionButtons;

            CbbColorMode.SelectedIndex = Math.Min(CbbColorMode.Items.Count, Math.Max(0, Properties.Settings.Default.ColorMode));
            CbbAppTheme.SelectedIndex = Math.Min(CbbAppTheme.Items.Count - 1, Math.Max(0, Properties.Settings.Default.AppTheme));

            // Populate the palette key dropdown and select the current palette
            CbbPaletteKey.Items.AddRange(UiColors.GetAllPaletteKeys());
            var currentKey = UiColors.CurrentPaletteKey;
            var keyIndex = CbbPaletteKey.Items.IndexOf(currentKey);
            CbbPaletteKey.SelectedIndex = keyIndex >= 0 ? keyIndex : 0;
            LoadPaletteForSelectedKey();

            CbbPaletteKey.SelectedIndexChanged += (s, e) => LoadPaletteForSelectedKey();
            BtnResetPalette.Click += BtnResetPalette_Click;
            propertyGrid1.SelectedGridItemChanged += PropertyGrid1_SelectedGridItemChanged;
            propertyGrid1.PropertyValueChanged += PropertyGrid1_PropertyValueChanged;
        }

        private void SaveSettings()
        {
            if (_cc.serverMultipliers == null)
            {
                _cc.serverMultipliers = new ServerMultipliers();
            }
            if (_cc.serverMultipliers.statMultipliers == null)
            {
                _cc.serverMultipliers.statMultipliers = new double[Stats.StatsCount][];
            }
            if (_cc.serverMultipliers?.statMultipliers != null)
            {
                for (int s = 0; s < Stats.StatsCount; s++)
                {
                    if (_cc.serverMultipliers.statMultipliers[s] == null)
                        _cc.serverMultipliers.statMultipliers[s] = new double[4];
                    for (int sm = 0; sm < 4; sm++)
                        _cc.serverMultipliers.statMultipliers[s][sm] = _multSetter[s].Multipliers[sm];
                }
            }

            if (_cc.serverMultipliers.statMultipliers[Stats.Torpidity][ServerMultipliers.IndexLevelWild] != 1)
            {
                // Torpidity is handled differently by the game, IwM has no effect. Set IwM to 1.
                // See https://github.com/cadon/ARKStatsExtractor/issues/942 for more infos about this.
                MessageBoxes.ShowMessageBox("The increase per wild level of torpidity setting (PerLevelStatsMultiplier_DinoWild[2]) is ignored by ARK, only the value 1 is used for that setting.\nA different value was entered for that setting.\nSmart Breeding will reset this value to 1, since the game also uses that value, regardless what is entered in the server settings. This is done to prevent extraction issues.",
                    "Torpidity multiplier reset");
                _cc.serverMultipliers.statMultipliers[Stats.Torpidity][ServerMultipliers.IndexLevelWild] = 1;
            }

            _cc.serverMultipliers.SinglePlayerSettings = cbSingleplayerSettings.Checked;
            _cc.serverMultipliers.AtlasSettings = CbAtlasSettings.Checked;
            Properties.Settings.Default.SwitchFoodTaTm = CbSwitchFoodBonus.Checked;
            _cc.Game = RbGameAsa.Checked ? Ark.Asa : Ark.Ase;
            Properties.Settings.Default.NewLibraryGame = RbNewLibraryGameAse.Checked ? Ark.Game.Ase
                : RbNewLibraryGameAsa.Checked ? Ark.Game.Asa
                : RbNewLibraryGameKeep.Checked ? Ark.Game.SameAsBefore
                : Ark.Game.Unknown;

            _cc.maxDomLevel = (int)nudMaxDomLevels.Value;
            _cc.maxWildLevel = (int)nudMaxWildLevels.Value;
            _cc.maxServerLevel = (int)nudMaxServerLevel.Value;
            _cc.maxChartLevel = (int)nudMaxGraphLevel.Value;
            _cc.serverMultipliers.AllowSpeedLeveling = CbAllowSpeedLeveling.Checked || RbGameAse.Checked;
            _cc.serverMultipliers.AllowFlyerSpeedLeveling = CbAllowFlyerSpeedLeveling.Checked;
            _cc.maxBreedingSuggestions = (int)numericUpDownMaxBreedingSug.Value;
            Properties.Settings.Default.IgnoreSexInBreedingPlan = cbIgnoreSexInBreedingPlan.Checked;

            Properties.Settings.Default.KeepMultipliersForNewLibrary = CbKeepMultipliersForNewLibrary.Checked;

            #region non-event-multiplier
            _cc.serverMultipliers.TamingSpeedMultiplier = (double)nudTamingSpeed.Value;
            _cc.serverMultipliers.DinoCharacterFoodDrainMultiplier = (double)nudDinoCharacterFoodDrain.Value;
            _cc.serverMultipliers.WildDinoCharacterFoodDrainMultiplier = (double)NudWildDinoCharacterFoodDrainMultiplier.Value;
            _cc.serverMultipliers.WildDinoTorporDrainMultiplier = (double)NudWildDinoTorporDrainMultiplier.Value;
            _cc.serverMultipliers.TamedDinoCharacterFoodDrainMultiplier = (double)nudTamedDinoCharacterFoodDrain.Value;
            _cc.serverMultipliers.MatingSpeedMultiplier = (double)nudMatingSpeed.Value;
            _cc.serverMultipliers.MatingIntervalMultiplier = (double)nudMatingInterval.Value;
            _cc.serverMultipliers.EggHatchSpeedMultiplier = (double)nudEggHatchSpeed.Value;
            _cc.serverMultipliers.BabyCuddleIntervalMultiplier = (double)nudBabyCuddleInterval.Value;
            _cc.serverMultipliers.BabyImprintAmountMultiplier = (double)nudBabyImprintAmount.Value;
            _cc.serverMultipliers.BabyImprintingStatScaleMultiplier = (double)nudBabyImprintingStatScale.Value;
            _cc.serverMultipliers.BabyMatureSpeedMultiplier = (double)nudBabyMatureSpeed.Value;
            _cc.serverMultipliers.BabyFoodConsumptionSpeedMultiplier = (double)nudBabyFoodConsumptionSpeed.Value;
            #endregion

            #region event-multiplier
            if (_cc.serverMultipliersEvents == null) _cc.serverMultipliersEvents = new ServerMultipliers();
            _cc.serverMultipliersEvents.TamingSpeedMultiplier = (double)nudTamingSpeedEvent.Value;
            _cc.serverMultipliersEvents.DinoCharacterFoodDrainMultiplier = (double)nudDinoCharacterFoodDrainEvent.Value;
            _cc.serverMultipliersEvents.TamedDinoCharacterFoodDrainMultiplier = (double)nudTamedDinoCharacterFoodDrainEvent.Value;
            _cc.serverMultipliersEvents.MatingIntervalMultiplier = (double)nudMatingIntervalEvent.Value;
            _cc.serverMultipliersEvents.EggHatchSpeedMultiplier = (double)nudEggHatchSpeedEvent.Value;
            _cc.serverMultipliersEvents.BabyCuddleIntervalMultiplier = (double)nudBabyCuddleIntervalEvent.Value;
            _cc.serverMultipliersEvents.BabyImprintAmountMultiplier = (double)nudBabyImprintAmountEvent.Value;
            _cc.serverMultipliersEvents.BabyImprintingStatScaleMultiplier = (double)nudBabyImprintingStatScale.Value;
            _cc.serverMultipliersEvents.BabyMatureSpeedMultiplier = (double)nudBabyMatureSpeedEvent.Value;
            _cc.serverMultipliersEvents.BabyFoodConsumptionSpeedMultiplier = (double)nudBabyFoodConsumptionSpeedEvent.Value;
            #endregion

            _cc.ServerSettingsUriSource = string.IsNullOrEmpty(TbRemoteServerSettingsUri.Text) ? null : TbRemoteServerSettingsUri.Text;
            Properties.Settings.Default.autosave = checkBoxAutoSave.Checked;
            Properties.Settings.Default.syncCollection = chkCollectionSync.Checked;
            Properties.Settings.Default.WaitBeforeAutoLoadMs = (int)NudWaitBeforeAutoLoad.Value;
            Properties.Settings.Default.BackupEveryMinutes = (int)NudBackupEveryMinutes.Value;
            Properties.Settings.Default.BackupFileCount = (int)NudKeepBackupFilesCount.Value;
            Properties.Settings.Default.BackupFolder = BtBackupFolder.Tag as string;

            Properties.Settings.Default.SpeechRecognition = chkbSpeechRecognition.Checked;
            Properties.Settings.Default.celsius = radioButtonCelsius.Checked;

            #region extractor
            Properties.Settings.Default.DisplayHiddenStats = checkBoxDisplayHiddenStats.Checked;
            Properties.Settings.Default.MoveMutationLevelsOnExtractionIfUnique = CbSetMutationLevelsExtractor.Checked;
            Properties.Settings.Default.ExtractorConvertWildTorporTotalLevel = CbExtractorConvertWildTorporTotalLevel.Checked;
            #endregion

            Properties.Settings.Default.DefaultFontName = CbbAppDefaultFontName.Text;
            Properties.Settings.Default.DefaultFontSize = (float)nudDefaultFontSize.Value;

            Properties.Settings.Default.ImgCacheUseLocalAppData = CbImgCacheUseLocalAppData.Checked;

            #region overlay
            Properties.Settings.Default.OverlayInfoDuration = (int)nudOverlayInfoDuration.Value;
            Properties.Settings.Default.OverlayTimerPosition = new Point((int)nudOverlayTimerPosX.Value, (int)nudOverlayTimerPosY.Value);
            Properties.Settings.Default.OverlayInfoPosition = new Point((int)nudOverlayInfoPosDFR.Value, (int)nudOverlayInfoPosY.Value);
            Properties.Settings.Default.OverlayInfoSize = new Size((int)nudOverlayInfoWidth.Value, (int)nudOverlayInfoHeight.Value);

            Properties.Settings.Default.UseCustomOverlayLocation = cbCustomOverlayLocation.Checked;
            Properties.Settings.Default.CustomOverlayLocation = new Point((int)nudCustomOverlayLocX.Value, (int)nudCustomOverlayLocY.Value);
            Properties.Settings.Default.DisplayInheritanceInOverlay = CbOverlayDisplayInheritance.Checked;
            #endregion

            #region Timers
            Properties.Settings.Default.DisplayTimersInOverlayAutomatically = cbTimersInOverlayAutomatically.Checked;
            Properties.Settings.Default.KeepExpiredTimersInOverlay = cbKeepExpiredTimersInOverlay.Checked;
            Properties.Settings.Default.DeleteExpiredTimersOnSaving = cbDeleteExpiredTimersOnSaving.Checked;
            #endregion

            #region OCR
            Properties.Settings.Default.showOCRButton = cbShowOCRButton.Checked;
            Properties.Settings.Default.waitBeforeScreenCapture = (int)nudWaitBeforeScreenCapture.Value;
            Properties.Settings.Default.OCRWhiteThreshold = (byte)nudWhiteThreshold.Value;
            Properties.Settings.Default.OCRApp = tbOCRCaptureApp.Text;
            Properties.Settings.Default.OCRFromClipboard = CbOCRFromClipboard.Checked;
            Properties.Settings.Default.OCRFromRectangle = new Rectangle((int)NudOCRClipboardCropLeft.Value, (int)NudOCRClipboardCropTop.Value, (int)NudOCRClipboardCropWidth.Value, (int)NudOCRClipboardCropHeight.Value);
            Properties.Settings.Default.OCRIgnoresImprintValue = cbOCRIgnoreImprintValue.Checked;
            Properties.Settings.Default.OverlayRelativeFontSize = (float)NudOverlayRelativeFontSize.Value;
            #endregion

            Properties.Settings.Default.soundStarving = customSCStarving.SoundFile;
            Properties.Settings.Default.soundWakeup = customSCWakeup.SoundFile;
            Properties.Settings.Default.soundBirth = customSCBirth.SoundFile;
            Properties.Settings.Default.soundCustom = customSCCustom.SoundFile;

            Properties.Settings.Default.playAlarmTimes = tbPlayAlarmsSeconds.Text;

            _cc.considerWildLevelSteps = cbConsiderWildLevelSteps.Checked;
            _cc.wildLevelStep = (int)nudWildLevelStep.Value;
            Properties.Settings.Default.inventoryCheckTimer = cbInventoryCheck.Checked;
            _cc.allowMoreThanHundredImprinting = cbAllowMoreThanHundredImprinting.Checked;
            Properties.Settings.Default.Highlight255Level = CbHighlightLevel255.Checked;

            #region InfoGraphic

            Properties.Settings.Default.InfoGraphicHeight = (int)nudInfoGraphicHeight.Value;
            Properties.Settings.Default.InfoGraphicShowMaxWildLevel = CbInfoGraphicDisplayMaxWildLevel.Checked;
            Properties.Settings.Default.InfoGraphicWithDomLevels = RbInfoGraphicDomValues.Checked;
            Properties.Settings.Default.InfoGraphicDisplaySumWildMut = CbInfoGraphicSumWildMut.Checked;
            Properties.Settings.Default.InfoGraphicFontName = CbbInfoGraphicFontName.Text;
            Properties.Settings.Default.InfoGraphicDisplayMutations = CbInfoGraphicMutationCounter.Checked;
            Properties.Settings.Default.InfoGraphicDisplayGeneration = CbInfoGraphicGenerations.Checked;
            Properties.Settings.Default.InfoGraphicDisplayName = CbInfoGraphicCreatureName.Checked;
            Properties.Settings.Default.InfoGraphicBackColor = Color.FromArgb((int)NudInfoGraphicBgAlpha.Value, BtInfoGraphicBackColor.BackColor);
            Properties.Settings.Default.InfoGraphicForeColor = Color.FromArgb((int)NudInfoGraphicFgAlpha.Value, BtInfoGraphicForeColor.BackColor);
            Properties.Settings.Default.InfoGraphicBorderColor = Color.FromArgb((int)NudInfoGraphicBorderAlpha.Value, BtInfoGraphicBorderColor.BackColor);
            Properties.Settings.Default.InfoGraphicTextOutlineColor = Color.FromArgb((int)NudInfoGraphicTextOutlineAlpha.Value, BtInfoGraphicTextOutlineColor.BackColor);
            Properties.Settings.Default.InfoGraphicCreatureOutlineColor = Color.FromArgb((int)NudInfoGraphicCreatureOutlineAlpha.Value, BtInfoGraphicCreatureOutlineColor.BackColor);
            Properties.Settings.Default.InfoGraphicBorderWidth = (int)NudInfoGraphicBorderWidth.Value;
            Properties.Settings.Default.InfoGraphicBorderRadius = (float)NudInfoGraphicBorderRadius.Value;
            Properties.Settings.Default.InfoGraphicTextOutlineWidth = (float)NudInfoGraphicTextOutlineWidth.Value;
            NudInfoGraphicCreatureOutlineAlpha.ValueSave = Properties.Settings.Default.InfoGraphicCreatureOutlineColor.A;
            Properties.Settings.Default.InfoGraphicCreatureOutlineWidth = (int)NudInfoGraphicCreatureOutlineWidth.Value;
            Properties.Settings.Default.InfoGraphicCreatureOutlineBlurring = (float)NudInfoGraphicCreatureOutlineBlurring.Value;
            Properties.Settings.Default.InfoGraphicCreatureScaling = (float)NudInfoGraphicCreatureScaling.Value;
            Properties.Settings.Default.InfoGraphicPadding = [(int)NudInfoGraphicPaddingTop.Value, (int)NudInfoGraphicPaddingRight.Value, (int)NudInfoGraphicPaddingBottom.Value, (int)NudInfoGraphicPaddingLeft.Value];
            Properties.Settings.Default.InfoGraphicExtraRegionNames = CbInfoGraphicAddRegionNames.Checked;
            Properties.Settings.Default.InfoGraphicShowRegionNamesIfNoImage = CbInfoGraphicColorRegionNamesIfNoImage.Checked;
            Properties.Settings.Default.InfoGraphicShowStatValues = CbInfoGraphicStatValues.Checked;
            Properties.Settings.Default.InfoGraphicBackgroundImagePath = InfoGraphicBackgroundImagePath;
            Properties.Settings.Default.InfoGraphicBackgroundSizing =
                (InfoGraphicSettings.BackgroundImageResizings)(CbbInfoGraphicBackgroundResizing.SelectedItem ??
                                                               InfoGraphicSettings.BackgroundImageResizings.Original);
            Properties.Settings.Default.InfographicColorByCreature = CbInfoGraphicColorsByCreature.Checked;
            Properties.Settings.Default.InfographicTintBackgroundImage = CbInfoGraphicTintBackgroundByCreature.Checked;
            // modern style
            Properties.Settings.Default.InfoGraphicStyle = Math.Max(0, CbbInfoGraphicStyle.SelectedIndex);
            Properties.Settings.Default.InfoGraphicModernWidth = (int)NudInfoGraphicModernWidth.Value;
            Properties.Settings.Default.InfoGraphicModernTheme = Math.Max(0, CbbInfoGraphicModernTheme.SelectedIndex);
            Properties.Settings.Default.InfoGraphicModernValueDisplay = Math.Max(0, CbbInfoGraphicModernValueDisplay.SelectedIndex);
            Properties.Settings.Default.InfoGraphicModernRegionNames = Math.Max(0, CbbInfoGraphicModernRegionNames.SelectedIndex);
            Properties.Settings.Default.InfoGraphicModernFontName = CbbInfoGraphicModernFontName.Text;
            Properties.Settings.Default.InfoGraphicModernAccentColor = BtInfoGraphicModernAccentColor.BackColor;
            Properties.Settings.Default.InfoGraphicModernBackColor = _infoGraphicModernBackColor;
            Properties.Settings.Default.InfoGraphicModernAccentFromCreature = CbInfoGraphicModernAccentFromCreature.Checked;
            Properties.Settings.Default.InfoGraphicModernBarsByLevelQuality = CbInfoGraphicModernBarsByLevelQuality.Checked;
            Properties.Settings.Default.InfoGraphicModernShowCreatureName = CbInfoGraphicModernShowCreatureName.Checked;
            Properties.Settings.Default.InfoGraphicModernShowSpecies = CbInfoGraphicModernShowSpecies.Checked;
            Properties.Settings.Default.InfoGraphicModernShowGeneration = CbInfoGraphicModernShowGeneration.Checked;
            Properties.Settings.Default.InfoGraphicModernShowMaxWildLevel = CbInfoGraphicModernShowMaxWildLevel.Checked;
            Properties.Settings.Default.InfoGraphicModernSumWildMut = CbInfoGraphicModernSumWildMut.Checked;
            Properties.Settings.Default.InfoGraphicModernArtworkHalo = CbInfoGraphicModernArtworkHalo.Checked;
            Properties.Settings.Default.InfoGraphicModernShowSpeciesSuffixes = CbInfoGraphicModernShowSpeciesSuffixes.Checked;
            Properties.Settings.Default.InfoGraphicModernShowStatValues = CbInfoGraphicModernShowStatValues.Checked;
            Properties.Settings.Default.InfoGraphicModernShowColors = CbInfoGraphicModernShowColors.Checked;
            Properties.Settings.Default.InfoGraphicModernShowMutations = CbInfoGraphicModernShowMutations.Checked;
            Properties.Settings.Default.InfoGraphicModernTransparentBackground = CbInfoGraphicModernTransparentBackground.Checked;
            // stitching
            Properties.Settings.Default.InfoGraphicStitchMaxWidth = (int)NudInfoGraphicStitchMaxWidth.Value;
            Properties.Settings.Default.InfoGraphicStitchGap = (int)NudInfoGraphicStitchGap.Value;
            Properties.Settings.Default.InfoGraphicStitchBackground = Color.FromArgb((int)NudInfoGraphicStitchBackgroundOpacity.Value, BtInfoGraphicStitchBackgroundColor.BackColor);

            #endregion

            #region library

            Properties.Settings.Default.PauseGrowingTimerAfterAddingBaby = CbPauseGrowingTimerAfterAdding.Checked;
            Properties.Settings.Default.showColorsInLibrary = cbCreatureColorsLibrary.Checked;
            Properties.Settings.Default.ApplyGlobalSpeciesToLibrary = cbApplyGlobalSpeciesToLibrary.Checked;
            Properties.Settings.Default.LibrarySelectSelectedSpeciesOnLoad = CbLibrarySelectSelectedSpeciesOnLoad.Checked;
            Properties.Settings.Default.LibraryHighlightTopCreatures = cbLibraryHighlightTopCreatures.Checked;
            Properties.Settings.Default.ConsiderWastedStatsForTopCreatures = CbConsiderWastedStatsForTopCreatures.Checked;
            Properties.Settings.Default.UseNaturalSort = CbNaturalSorting.Checked;
            Properties.Settings.Default.NaturalSortIgnoreSpaces = CbNaturalSortIgnoreSpaces.Checked;
            Properties.Settings.Default.DisplayLibraryCreatureIndex = CbDisplayLibraryCreatureIndex.Checked;
            Properties.Settings.Default.LibraryDisplayZeroMutationLevels = CbLibraryDisplayZeroMutationLevels.Checked;
            Properties.Settings.Default.LibraryShowStatLevelsThatCannotLevelup = CbLibraryShowStatLevelsThatCannotLevelup.Checked;
            Properties.Settings.Default.DisplayWarningAboutTooLongNameGenerated = CbLibraryGenerateNameWarnTooLongName.Checked;
            Properties.Settings.Default.CopyNameToClipboardWhenAppliedInLibrary = CbCopyNameToClipboardWhenAppliedInLibrary.Checked;

            #endregion

            #region import exported
            Properties.Settings.Default.WarnWhenImportingMoreCreaturesThan = (int)nudWarnImportMoreThan.Value;
            Properties.Settings.Default.ExportCreatureFolders = aTExportFolderLocationsBindingSource.OfType<ATImportExportedFolderLocation>()
                    .Where(location => !string.IsNullOrWhiteSpace(location.FolderPath))
                    .Select(location => location.ToString()).ToArray();

            Properties.Settings.Default.applyNamePatternOnAutoImportAlways = CbApplyNamingPatternOnImportAlways.Checked;
            Properties.Settings.Default.applyNamePatternOnImportIfEmptyName = cbApplyNamePatternOnImportOnEmptyNames.Checked;
            Properties.Settings.Default.applyNamePatternOnAutoImportForNewCreatures = cbApplyNamePatternOnImportOnNewCreatures.Checked;
            Properties.Settings.Default.IgnoreIngameNameIfAlreadyImported = CbIgnoreIngameNameIfAlreadyImported.Checked;
            Properties.Settings.Default.copyNameToClipboardOnImportWhenAutoNameApplied = cbCopyPatternNameToClipboard.Checked;
            Properties.Settings.Default.CopyNameToClipboardOnImport = CbCopyNameToClipboardOnImport.Checked;
            Properties.Settings.Default.AutoImportExportedCreatures = cbAutoImportExported.Checked;
            Properties.Settings.Default.OnAutoImportAddToLibrary = CbAutoExtractAddToLibrary.Checked;
            Properties.Settings.Default.PlaySoundOnAutoImport = cbPlaySoundOnAutomaticImport.Checked;
            Properties.Settings.Default.PlayColorSoundOnAutoImport = CbImportPlaySoundColorFeedback.Checked;
            Properties.Settings.Default.MoveAutoImportedFileToSubFolder = cbMoveImportedFileToSubFolder.Checked;
            Properties.Settings.Default.ImportExportedArchiveFolder = BtImportArchiveFolder.Tag as string;
            Properties.Settings.Default.DeleteAutoImportedFile = cbDeleteAutoImportedFile.Checked;
            Properties.Settings.Default.AutoImportedExportFileRename = CbExportFileRenameAfterImport.Checked;
            Properties.Settings.Default.AutoImportedExportFileRenamePattern = TbExportFileRename.Text;
            Properties.Settings.Default.AutoImportGotoLibraryAfterSuccess = CbAutoImportSuccessGotoLibrary.Checked;
            Properties.Settings.Default.ImportExportedBringToFrontOnIssue = CbBringToFrontOnImportExportIssue.Checked;
            Properties.Settings.Default.ImportLowerBoundTE = (double)nudImportLowerBoundTE.Value / 100;

            _cc.changeCreatureStatusOnSavegameImport = cbImportUpdateCreatureStatus.Checked;
            Properties.Settings.Default.ImportTribeNameFilter = textBoxImportTribeNameFilter.Text;
            Properties.Settings.Default.ImportExportUseTamerStringForOwner = RbTamerStringForOwner.Checked;
            #endregion

            #region import savegame
            Properties.Settings.Default.savegameExtractionPath = fileSelectorExtractedSaveFolder.Link;
            Properties.Settings.Default.arkSavegamePaths = aTImportFileLocationBindingSource.OfType<ATImportFileLocation>()
                    .Where(location => !string.IsNullOrWhiteSpace(location.FileLocation))
                    .Select(location => location.ToString()).ToArray();

            Properties.Settings.Default.IgnoreUnknownBlueprintsOnSaveImport = cbIgnoreUnknownBPOnSaveImport.Checked;
            Properties.Settings.Default.SaveImportCryo = cbSaveImportCryo.Checked;
            Properties.Settings.Default.SaveFileImportUnclaimedBabies = CbImportUnclaimedBabies.Checked;
            #endregion

            #region Export for spreadsheet

            var exportFields = new List<int>();
            var exportFieldCount = ClbExportSpreadsheetFields.Items.Count;
            for (int i = 0; i < exportFieldCount; i++)
            {
                if (ClbExportSpreadsheetFields.GetItemChecked(i))
                    exportFields.Add((int)Enum.Parse(typeof(ExportImportCreatures.TableExportFields), ClbExportSpreadsheetFields.Items[i].ToString()));
            }
            Properties.Settings.Default.CreatureTableExportFields = exportFields.ToArray();

            #endregion

            Properties.Settings.Default.SpeciesSelectorCountLastSpecies = (int)NudSpeciesSelectorCountLastUsed.Value;

            Properties.Settings.Default.StreamerMode = CbStreamerMode.Checked;
            Properties.Settings.Default.DisplayPopupForServerToken = CbDisplayServerTokenPopup.Checked;
            Properties.Settings.Default.DevTools = cbDevTools.Checked;

            Properties.Settings.Default.prettifyCollectionJson = cbPrettifyJSON.Checked;

            Properties.Settings.Default.AdminConsoleCommandWithCheat = cbAdminConsoleCommandWithCheat.Checked;

            Properties.Settings.Default.AskSaveSettingsOnClose = CbAskSaveSettingsOnClose.Checked;

            string oldLanguageSetting = Properties.Settings.Default.language;
            Properties.Settings.Default.language = _languages.TryGetValue(CbbLanguage.SelectedItem.ToString(), out var languageId) ? languageId : string.Empty;
            string oldLanguage2Setting = Properties.Settings.Default.language2;
            Properties.Settings.Default.language2 = _languages.TryGetValue(CbbLanguage2.SelectedItem.ToString(), out languageId) ? languageId : string.Empty;

            LanguageChanged = oldLanguageSetting != Properties.Settings.Default.language || oldLanguage2Setting != Properties.Settings.Default.language2;

            ColorRegionDisplayChanged = CbHideInvisibleColorRegions.Checked != Properties.Settings.Default.HideInvisibleColorRegions
                || Properties.Settings.Default.AlwaysShowAllColorRegions != CbAlwaysShowAllColorRegions.Checked;
            Properties.Settings.Default.HideInvisibleColorRegions = CbHideInvisibleColorRegions.Checked;
            Properties.Settings.Default.AlwaysShowAllColorRegions = CbAlwaysShowAllColorRegions.Checked;
            Properties.Settings.Default.ShowColorIdOnRegionButtons = CbColorIdOnColorRegionButton.Checked;

            Properties.Settings.Default.ColorMode = Math.Max(0, CbbColorMode.SelectedIndex);
            Properties.Settings.Default.AppTheme = Math.Max(0, CbbAppTheme.SelectedIndex);

            // Save the edited palette under the key selected in the palette dropdown
            if (propertyGrid1.SelectedObject is UiPalette editedPalette
                && CbbPaletteKey.SelectedItem is string selectedKey
                && UiColors.TryParsePaletteKey(selectedKey, out var editColorMode, out var editIsDark))
            {
                UiColors.SaveUserPalette(editColorMode, editIsDark, editedPalette);
            }

            // Re-initialize the active palette from the current app theme/color mode settings
            UiColors.Initialize((UiColors.ColorMode)Math.Max(0, CbbColorMode.SelectedIndex), Math.Max(0, CbbAppTheme.SelectedIndex));

            Properties.Settings.Default.Save();
        }

        private void btAddSavegameFileLocation_Click(object sender, EventArgs e)
        {
            ATImportFileLocation atImportFileLocation = EditFileLocation(new ATImportFileLocation());
            if (atImportFileLocation != null)
            {
                aTImportFileLocationBindingSource.Add(atImportFileLocation);
                CheckSaveImportPath(atImportFileLocation.FileLocation);
            }
        }

        /// <summary>
        /// Checks if the set path to a savegame is actually an ark save file and warns if not.
        /// </summary>
        private void CheckSaveImportPath(string filePath)
        {
            if (!filePath.EndsWith(".ark") && !filePath.EndsWith(".gz") && !filePath.Contains("*") && !filePath.Contains("(?<"))
            {
                MessageBoxes.ShowMessageBox($"The file location must include the path and the filename of the save file. The set path\n{filePath}\ndoesn't end with \".ark\" and seems to miss the file name.", "Possibly wrong path", MessageBoxIcon.Warning);
            }
        }

        private void buttonOK_Click(object sender, EventArgs e)
        {
            SaveSettings();
        }

        private void tabPage2_DragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop)
                || e.Data.GetDataPresent(DataFormats.Text))
                e.Effect = DragDropEffects.Copy;
        }

        private void tabPage2_DragDrop(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                string[] files = (string[])e.Data.GetData(DataFormats.FileDrop);
                bool doMergeSettings = false; // only ask for the first dropped file if settings should be reset, for the later ones always do merge
                foreach (string filePath in files)
                {
                    switch (Path.GetExtension(filePath))
                    {
                        case ".sav":
                        case ".json":
                            LoadServerMultipliersFromSavFile(filePath);
                            break;
                        default:
                            ExtractSettingsFromFile(filePath, doMergeSettings);
                            break;
                    }

                    doMergeSettings = true;
                }
            }
            else if (e.Data.GetDataPresent(DataFormats.Text))
            {
                ExtractSettingsFromText(e.Data.GetData(DataFormats.Text) as string);
            }
        }

        private void ExtractSettingsFromFile(string file, bool doMergeSettings = false)
        {
            if (!File.Exists(file))
                return;

            ExtractSettingsFromText(File.ReadAllText(file), doMergeSettings);
        }

        /// <summary>
        /// Parse the text and set the recognized settings accordingly.
        /// </summary>
        /// <param name="text">Text containing the settings</param>
        /// <param name="doMergeSettings">If true the user is not asked if the settings should be reset before applying the settings.</param>
        private void ExtractSettingsFromText(string text, bool doMergeSettings = false)
        {
            if (string.IsNullOrWhiteSpace(text)) return;

            // ignore lines that start with a semicolon (comments)
            text = Regex.Replace(text, @"(?:\A|[\r\n]+);[^\r\n]*", string.Empty);

            double d;
            Match m;
            var cultureForStrings = System.Globalization.CultureInfo.GetCultureInfo("en-US");

            // reset values to the default

            if (text.Contains("ASBMaxGraphLevels") || doMergeSettings)
            {
                // the file is exported by this application and contains all needed values
                // or it's not the first file of an import (i.e. user was already asked if to reset or merge)
            }
            else
            {
                var result = CustomMessageBox.Show(
                    "Do you wish to reset all multipliers to their defaults before importing this file, or merge with the current ones?",
                    "Importing settings", "Reset then import", "Merge with current", Loc.S("Cancel"),
                    MessageBoxIcon.Information);

                switch (result)
                {
                    case DialogResult.Yes:
                        ApplyMultiplierPreset(Values.V.serverMultipliersPresets.GetPreset(ServerMultipliersPresets.Official));
                        break;
                    case DialogResult.Cancel: return;
                }

                if (result != DialogResult.Yes && text.Contains("PerLevelStatsMultiplier_Dino"))
                {
                    // the file contains stat multipliers, reset all non-existing to the default first
                    ApplyMultiplierPreset(Values.V.serverMultipliersPresets.GetPreset(ServerMultipliersPresets.Official), true);
                }
            }

            // get stat-multipliers
            // if an ini file is imported the server is most likely unofficial with no level cap, if the server has a max level, it will be parsed.
            nudMaxServerLevel.ValueSave = 0;

            for (int s = 0; s < Stats.StatsCount; s++)
            {
                ParseAndSetStatMultiplier(ServerMultipliers.IndexTamingAdd, @"PerLevelStatsMultiplier_DinoTamed_Add\[" + s + @"\] ?= ?(\d*\.?\d+)");
                ParseAndSetStatMultiplier(ServerMultipliers.IndexTamingMult, @"PerLevelStatsMultiplier_DinoTamed_Affinity\[" + s + @"\] ?= ?(\d*\.?\d+)");
                ParseAndSetStatMultiplier(ServerMultipliers.IndexLevelDom, @"PerLevelStatsMultiplier_DinoTamed\[" + s + @"\] ?= ?(\d*\.?\d+)");
                ParseAndSetStatMultiplier(ServerMultipliers.IndexLevelWild, @"PerLevelStatsMultiplier_DinoWild\[" + s + @"\] ?= ?(\d*\.?\d+)");

                void ParseAndSetStatMultiplier(int multiplierIndex, string regexPattern)
                {
                    m = Regex.Match(text, regexPattern);
                    if (m.Success && double.TryParse(m.Groups[1].Value,
                        System.Globalization.NumberStyles.AllowDecimalPoint, cultureForStrings, out d))
                    {
                        _multSetter[s].SetMultiplier(multiplierIndex, d == 0 ? 1 : d);
                    }
                }
            }
            // some server files have a different value for wild level torpor increase, but ARK ignores that value.
            // reset that value, so no error message pops up, so user is not confused. Error message only on manual input
            _multSetter[Stats.Torpidity].SetMultiplier(ServerMultipliers.IndexLevelWild, 1);

            // breeding
            ParseAndSetValue(nudMatingInterval, @"MatingIntervalMultiplier ?= ?(\d*\.?\d+)");
            ParseAndSetValue(nudEggHatchSpeed, @"EggHatchSpeedMultiplier ?= ?(\d*\.?\d+)");
            ParseAndSetValue(nudMatingSpeed, @"MatingSpeedMultiplier ?= ?(\d*\.?\d+)");
            ParseAndSetValue(nudBabyMatureSpeed, @"BabyMatureSpeedMultiplier ?= ?(\d*\.?\d+)");
            ParseAndSetValue(nudBabyImprintingStatScale, @"BabyImprintingStatScaleMultiplier ?= ?(\d*\.?\d+)");
            ParseAndSetValue(nudBabyImprintAmount, @"BabyImprintAmountMultiplier ?= ?(\d*\.?\d+)");
            ParseAndSetValue(nudBabyCuddleInterval, @"BabyCuddleIntervalMultiplier ?= ?(\d*\.?\d+)");
            ParseAndSetValue(nudBabyFoodConsumptionSpeed, @"BabyFoodConsumptionSpeedMultiplier ?= ?(\d*\.?\d+)");
            ParseAndSetValue(nudTamedDinoCharacterFoodDrain, @"TamedDinoCharacterFoodDrainMultiplier ?= ?(\d*\.?\d+)");

            ParseAndSetCheckbox(cbSingleplayerSettings, @"bUseSingleplayerSettings ?= ?(true|false)");
            ParseAndSetValue(nudMaxServerLevel, @"DestroyTamesOverLevelClamp ?= ?(\d+)");

            // GameUserSettings.ini
            ParseAndSetValue(nudTamingSpeed, @"TamingSpeedMultiplier ?= ?(\d*\.?\d+)");
            ParseAndSetValue(nudDinoCharacterFoodDrain, @"DinoCharacterFoodDrainMultiplier ?= ?(\d*\.?\d+)");
            ParseAndSetValue(NudWildDinoCharacterFoodDrainMultiplier, @"WildDinoCharacterFoodDrainMultiplier ?= ?(\d*\.?\d+)");
            // Game.ini
            ParseAndSetValue(NudWildDinoTorporDrainMultiplier, @"WildDinoTorporDrainMultiplier ?= ?(\d*\.?\d+)");
            ParseAndSetCheckbox(CbAllowFlyerSpeedLeveling, @"bAllowFlyerSpeedLeveling ?= ?(true|false)");
            ParseAndSetCheckbox(CbAllowSpeedLeveling, @"bAllowSpeedLeveling ?= ?(true|false)");

            //// the settings below don't appear in ARK server config files directly or not at all and are used only in ASB
            // max levels
            ParseAndSetValue(nudMaxDomLevels, @"ASBMaxDomLevels_Dinos ?= ?(\d+)");
            ParseAndSetValue(nudMaxGraphLevel, @"ASBMaxGraphLevels ?= ?(\d+)");
            // extractor
            if (ParseAndSetValue(nudWildLevelStep, @"ASBExtractorWildLevelSteps ?= ?(\d+)"))
                cbConsiderWildLevelSteps.Checked = nudWildLevelStep.Value != 1;
            ParseAndSetCheckbox(cbAllowMoreThanHundredImprinting, @"ASBAllowHyperImprinting ?= ?(true|false)");

            // event multipliers breeding
            ParseAndSetValue(nudMatingIntervalEvent, @"ASBEvent_MatingIntervalMultiplier ?= ?(\d*\.?\d+)");
            ParseAndSetValue(nudEggHatchSpeedEvent, @"ASBEvent_EggHatchSpeedMultiplier ?= ?(\d*\.?\d+)");
            ParseAndSetValue(nudBabyMatureSpeedEvent, @"ASBEvent_BabyMatureSpeedMultiplier ?= ?(\d*\.?\d+)");
            ParseAndSetValue(nudBabyCuddleIntervalEvent, @"ASBEvent_BabyCuddleIntervalMultiplier ?= ?(\d*\.?\d+)");
            ParseAndSetValue(nudBabyFoodConsumptionSpeedEvent, @"ASBEvent_BabyFoodConsumptionSpeedMultiplier ?= ?(\d*\.?\d+)");
            // event multipliers taming
            ParseAndSetValue(nudTamingSpeedEvent, @"ASBEvent_TamingSpeedMultiplier ?= ?(\d*\.?\d+)");
            ParseAndSetValue(nudDinoCharacterFoodDrainEvent, @"ASBEvent_DinoCharacterFoodDrainMultiplier ?= ?(\d*\.?\d+)");

            bool ParseAndSetValue(Nud nud, string regexPattern)
            {
                m = Regex.Match(text, regexPattern);
                if (m.Success && double.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.AllowDecimalPoint,
                    cultureForStrings, out d))
                {
                    nud.ValueSave = (decimal)d;
                    return true;
                }

                return false;
            }

            void ParseAndSetCheckbox(CheckBox cb, string regexPattern)
            {
                m = Regex.Match(text, regexPattern, RegexOptions.IgnoreCase);
                if (m.Success)
                {
                    cb.Checked = m.Groups[1].Value.ToLower() == "true";
                }
            }

            // parse max dino levels. First occurrence is for the player, second for the creatures
            var regexMaxLevelup =
                new Regex(@"LevelExperienceRampOverrides.*LevelExperienceRampOverrides ?= ?\(([^\)]+)",
                    RegexOptions.Singleline);
            m = regexMaxLevelup.Match(text);
            if (m.Success)
                nudMaxDomLevels.ValueSave = Regex.Matches(m.Groups[1].Value, "ExperiencePointsForLevel").Count + 1;

            // parse max wild dino levels
            var difficultyValue = -1d;
            if (Regex.IsMatch(text, @"MaxDifficulty ?= ?True", RegexOptions.IgnoreCase))
            {
                difficultyValue = 5;
            }
            else
            {
                m = Regex.Match(text, @"OverrideOfficialDifficulty ?= ?(\d*\.?\d+)");
                if (m.Success && double.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.AllowDecimalPoint,
                    cultureForStrings, out d) && d > 0)
                    difficultyValue = d;
            }

            if (difficultyValue < 0)
            {
                const int officialDifficulty = 5; // base map difficulty value. probably default value for most maps. Some maps (only ASE?) may have 4.
                m = Regex.Match(text, @"DifficultyOffset ?= ?(\d*\.?\d+)");
                if (m.Success && double.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.AllowDecimalPoint,
                        cultureForStrings, out var difficultyOffset)
                    && difficultyOffset > 0)
                    difficultyValue = difficultyOffset * (officialDifficulty - 0.5) + 0.5;
            }

            if (difficultyValue > 0)
                nudMaxWildLevels.ValueSave = (int)(difficultyValue * 30);
            else
                ParseAndSetValue(nudMaxWildLevels, @"ASBMaxWildLevels_Dinos ?= ?(\d+)");
        }

        /// <summary>
        /// Parse the text and set the recognized event settings accordingly.
        /// </summary>
        /// <param name="text">Text containing the settings</param>
        private void ExtractEventSettingsFromText(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;

            // ignore lines that start with a semicolon (comments)
            text = Regex.Replace(text, @"(?:\A|[\r\n]+);[^\r\n]*", string.Empty);

            double d;
            Match m;
            var cultureForStrings = System.Globalization.CultureInfo.GetCultureInfo("en-US");

            ParseAndSetValue(nudTamingSpeedEvent, @"TamingSpeedMultiplier ?= ?(\d*\.?\d+)");
            ParseAndSetValue(nudMatingIntervalEvent, @"MatingIntervalMultiplier ?= ?(\d*\.?\d+)");
            ParseAndSetValue(nudEggHatchSpeedEvent, @"EggHatchSpeedMultiplier ?= ?(\d*\.?\d+)");
            ParseAndSetValue(nudBabyMatureSpeedEvent, @"BabyMatureSpeedMultiplier ?= ?(\d*\.?\d+)");
            ParseAndSetValue(nudBabyImprintAmountEvent, @"BabyImprintAmountMultiplier ?= ?(\d*\.?\d+)");
            ParseAndSetValue(nudBabyCuddleIntervalEvent, @"BabyCuddleIntervalMultiplier ?= ?(\d*\.?\d+)");
            ParseAndSetValue(nudBabyFoodConsumptionSpeedEvent, @"BabyFoodConsumptionSpeedMultiplier ?= ?(\d*\.?\d+)");
            ParseAndSetValue(nudTamedDinoCharacterFoodDrainEvent, @"TamedDinoCharacterFoodDrainMultiplier ?= ?(\d*\.?\d+)");

            bool ParseAndSetValue(Nud nud, string regexPattern)
            {
                m = Regex.Match(text, regexPattern);
                if (m.Success && double.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.AllowDecimalPoint,
                    cultureForStrings, out d))
                {
                    nud.ValueSave = (decimal)d;
                    return true;
                }

                return false;
            }
        }


        /// <summary>
        /// Load server multipliers from a file created by the export gun mod.
        /// </summary>
        private void LoadServerMultipliersFromSavFile(string filePath)
        {
            var esm = ImportExportGun.ReadServerMultipliers(filePath, out _);
            if (esm == null) return;

            const int roundToDigits = 6;
            for (int s = 0; s < Stats.StatsCount; s++)
            {
                _multSetter[s].SetMultiplier(ServerMultipliers.IndexTamingAdd, Math.Round(esm.TameAdd[s], roundToDigits));
                _multSetter[s].SetMultiplier(ServerMultipliers.IndexTamingMult, Math.Round(esm.TameAff[s], roundToDigits));
                _multSetter[s].SetMultiplier(ServerMultipliers.IndexLevelDom, Math.Round(esm.TameLevel[s], roundToDigits));
                _multSetter[s].SetMultiplier(ServerMultipliers.IndexLevelWild, Math.Round(esm.WildLevel[s], roundToDigits));
            }
            // some server files have a different value for wild level torpor increase, but ARK ignores that value.
            // reset that value, so no error message pops up, so user is not confused. Error message only on manual input
            _multSetter[Stats.Torpidity].SetMultiplier(ServerMultipliers.IndexLevelWild, 1);

            nudMaxWildLevels.ValueSaveDouble = Math.Ceiling(esm.MaxWildLevel);
            nudWildLevelStep.ValueSaveDouble = Math.Round(esm.WildLevelStepSize, roundToDigits);
            nudMaxServerLevel.ValueSave = esm.DestroyTamesOverLevelClamp;
            nudTamingSpeed.ValueSaveDouble = Math.Round(esm.TamingSpeedMultiplier, roundToDigits);
            nudDinoCharacterFoodDrain.ValueSaveDouble = Math.Round(esm.DinoCharacterFoodDrainMultiplier, roundToDigits);
            NudWildDinoCharacterFoodDrainMultiplier.ValueSaveDouble = Math.Round(esm.WildDinoCharacterFoodDrainMultiplier, roundToDigits);
            NudWildDinoTorporDrainMultiplier.ValueSaveDouble = Math.Round(esm.WildDinoTorporDrainMultiplier, roundToDigits);
            nudMatingSpeed.ValueSaveDouble = Math.Round(esm.MatingSpeedMultiplier, roundToDigits);
            nudMatingInterval.ValueSaveDouble = Math.Round(esm.MatingIntervalMultiplier, roundToDigits);
            nudEggHatchSpeed.ValueSaveDouble = Math.Round(esm.EggHatchSpeedMultiplier, roundToDigits);
            nudBabyMatureSpeed.ValueSaveDouble = Math.Round(esm.BabyMatureSpeedMultiplier, roundToDigits);
            nudBabyCuddleInterval.ValueSaveDouble = Math.Round(esm.BabyCuddleIntervalMultiplier, roundToDigits);
            nudBabyImprintAmount.ValueSaveDouble = Math.Round(esm.BabyImprintAmountMultiplier, roundToDigits);
            nudBabyImprintingStatScale.ValueSaveDouble = Math.Round(esm.BabyImprintingStatScaleMultiplier, roundToDigits);
            nudBabyFoodConsumptionSpeed.ValueSaveDouble = Math.Round(esm.BabyFoodConsumptionSpeedMultiplier, roundToDigits);
            nudTamedDinoCharacterFoodDrain.ValueSaveDouble = Math.Round(esm.TamedDinoCharacterFoodDrainMultiplier, roundToDigits);
            CbAllowSpeedLeveling.Checked = esm.AllowSpeedLeveling;
            CbAllowFlyerSpeedLeveling.Checked = esm.AllowFlyerSpeedLeveling;
            cbSingleplayerSettings.Checked = esm.UseSingleplayerSettings;
        }

        private void Settings_Disposed(object sender, EventArgs e)
        {
            _tt.RemoveAllAndDispose();
        }

        private void buttonEventToDefault_Click(object sender, EventArgs e)
        {
            nudTamingSpeedEvent.ValueSave = nudTamingSpeed.Value;
            nudDinoCharacterFoodDrainEvent.ValueSave = nudDinoCharacterFoodDrain.Value;
            nudMatingIntervalEvent.ValueSave = nudMatingInterval.Value;
            nudEggHatchSpeedEvent.ValueSave = nudEggHatchSpeed.Value;
            nudBabyMatureSpeedEvent.ValueSave = nudBabyMatureSpeed.Value;
            nudBabyCuddleIntervalEvent.ValueSave = nudBabyCuddleInterval.Value;
            nudBabyImprintAmountEvent.ValueSave = nudBabyImprintAmount.Value;
            nudBabyFoodConsumptionSpeedEvent.ValueSave = nudBabyFoodConsumptionSpeed.Value;
            nudTamedDinoCharacterFoodDrainEvent.ValueSave = nudTamedDinoCharacterFoodDrain.Value;
        }

        private void btAddExportFolder_Click(object sender, EventArgs e)
        {
            ATImportExportedFolderLocation aTImportExportedFolderLocation = EditFolderLocation(new ATImportExportedFolderLocation());
            if (aTImportExportedFolderLocation != null)
            {
                aTExportFolderLocationsBindingSource.Add(aTImportExportedFolderLocation);
            }
        }

        private void dataGridView_FileLocations_CellClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex == -1 || e.RowIndex >= aTImportFileLocationBindingSource.Count)
            {
                return;
            }

            if (e.ColumnIndex == dgvFileLocation_Change.Index)
            {
                var previousLocation = (ATImportFileLocation)aTImportFileLocationBindingSource[e.RowIndex];
                ATImportFileLocation atImportFileLocation = EditFileLocation(previousLocation);
                if (atImportFileLocation != null)
                {
                    // the edit dialog does not know about the import flags, keep them
                    atImportFileLocation.ImportWithQuickImport = previousLocation.ImportWithQuickImport;
                    atImportFileLocation.AutoImport = previousLocation.AutoImport;
                    aTImportFileLocationBindingSource[e.RowIndex] = atImportFileLocation;
                    CheckSaveImportPath(atImportFileLocation.FileLocation);
                }
            }
            else if (e.ColumnIndex == dgvFileLocation_Delete.Index)
            {
                aTImportFileLocationBindingSource.RemoveAt(e.RowIndex);
            }
            else if (e.ColumnIndex == ImportWithQuickImport.Index)
            {
                // the control itself locks the checkbox to readonly, it seems only possible like this
                if (aTImportFileLocationBindingSource[e.RowIndex] is ATImportFileLocation il)
                    il.ImportWithQuickImport = !il.ImportWithQuickImport;
            }
            else if (e.ColumnIndex == AutoImportSavegame.Index)
            {
                if (aTImportFileLocationBindingSource[e.RowIndex] is ATImportFileLocation il)
                    il.AutoImport = !il.AutoImport;
            }
        }

        private void dataGridViewExportFolders_CellClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex == -1 || e.RowIndex >= aTExportFolderLocationsBindingSource.Count)
            {
                return;
            }

            if (e.ColumnIndex == dgvExportFolderChange.Index)
            {
                ATImportExportedFolderLocation aTImportExportedFolderLocation = EditFolderLocation((ATImportExportedFolderLocation)aTExportFolderLocationsBindingSource[e.RowIndex]);
                if (aTImportExportedFolderLocation != null)
                {
                    aTExportFolderLocationsBindingSource[e.RowIndex] = aTImportExportedFolderLocation;
                }
            }
            else if (e.ColumnIndex == dgvExportFolderDelete.Index)
            {
                aTExportFolderLocationsBindingSource.RemoveAt(e.RowIndex);
            }
            else if (e.ColumnIndex == dgvExportMakeDefault.Index)
            {
                if (e.RowIndex != 0)
                {
                    var r = aTExportFolderLocationsBindingSource[e.RowIndex];
                    aTExportFolderLocationsBindingSource.RemoveAt(e.RowIndex);
                    aTExportFolderLocationsBindingSource.Insert(0, r);
                }
            }
        }

        private static ATImportFileLocation EditFileLocation(ATImportFileLocation atImportFileLocation)
        {
            ATImportFileLocation atifl = null;
            using (ATImportFileLocationDialog atImportFileLocationDialog = new ATImportFileLocationDialog(atImportFileLocation))
            {
                if (atImportFileLocationDialog.ShowDialog() == DialogResult.OK &&
                        !string.IsNullOrWhiteSpace(atImportFileLocationDialog.AtImportFileLocation.FileLocation))
                    atifl = atImportFileLocationDialog.AtImportFileLocation;
            }
            return atifl;
        }

        private static ATImportExportedFolderLocation EditFolderLocation(ATImportExportedFolderLocation atExportFolderLocation)
        {
            ATImportExportedFolderLocation atiefl = null;
            using (ATImportExportedFolderLocationDialog aTImportExportedFolderLocationDialog = new ATImportExportedFolderLocationDialog(atExportFolderLocation))
            {
                if (aTImportExportedFolderLocationDialog.ShowDialog() == DialogResult.OK &&
                                        !string.IsNullOrWhiteSpace(aTImportExportedFolderLocationDialog.ATImportExportedFolderLocation.FolderPath))
                    atiefl = aTImportExportedFolderLocationDialog.ATImportExportedFolderLocation;
            }
            return atiefl;
        }

        /// <summary>
        /// Displays the server multiplier presets in a combobox
        /// </summary>
        private void DisplayServerMultiplierPresets()
        {
            cbbStatMultiplierPresets.Items.Clear();
            foreach (var sm in Values.V.serverMultipliersPresets.PresetNameList)
            {
                if (!string.IsNullOrWhiteSpace(sm) && sm != ServerMultipliersPresets.Singleplayer)
                    cbbStatMultiplierPresets.Items.Add(sm);
            }
            if (cbbStatMultiplierPresets.Items.Count > 0)
                cbbStatMultiplierPresets.SelectedIndex = 0;
        }

        private void BtApplyPreset_Click(object sender, EventArgs e)
        {
            ServerMultipliers multiplierPreset = Values.V.serverMultipliersPresets.GetPreset(cbbStatMultiplierPresets.SelectedItem.ToString());
            if (multiplierPreset == null) return;

            // first set multipliers to default/official values, then set different values of preset
            ApplyMultiplierPreset(Values.V.serverMultipliersPresets.GetPreset(ServerMultipliersPresets.Official));
            ApplyMultiplierPreset(multiplierPreset);
        }

        /// <summary>
        /// Applies the multipliers of the preset.
        /// </summary>
        private void ApplyMultiplierPreset(ServerMultipliers sm, bool onlyStatMultipliers = false)
        {
            if (sm == null) return;

            if (!onlyStatMultipliers)
            {
                nudTamingSpeed.ValueSave = (decimal)sm.TamingSpeedMultiplier;
                nudDinoCharacterFoodDrain.ValueSave = (decimal)sm.DinoCharacterFoodDrainMultiplier;
                NudWildDinoCharacterFoodDrainMultiplier.ValueSave = (decimal)sm.WildDinoCharacterFoodDrainMultiplier;
                NudWildDinoTorporDrainMultiplier.ValueSave = (decimal)sm.WildDinoTorporDrainMultiplier;
                nudTamedDinoCharacterFoodDrain.ValueSave = (decimal)sm.TamedDinoCharacterFoodDrainMultiplier;
                nudEggHatchSpeed.ValueSave = (decimal)sm.EggHatchSpeedMultiplier;
                nudBabyMatureSpeed.ValueSave = (decimal)sm.BabyMatureSpeedMultiplier;
                nudBabyImprintingStatScale.ValueSave = (decimal)sm.BabyImprintingStatScaleMultiplier;
                nudBabyCuddleInterval.ValueSave = (decimal)sm.BabyCuddleIntervalMultiplier;
                nudBabyImprintAmount.ValueSave = (decimal)sm.BabyImprintAmountMultiplier;
                nudMatingInterval.ValueSave = (decimal)sm.MatingIntervalMultiplier;
                nudMatingSpeed.ValueSave = (decimal)sm.MatingSpeedMultiplier;
                nudBabyFoodConsumptionSpeed.ValueSave = (decimal)sm.BabyFoodConsumptionSpeedMultiplier;

                CbAllowSpeedLeveling.Checked = sm.AllowSpeedLeveling;
                CbAllowFlyerSpeedLeveling.Checked = sm.AllowFlyerSpeedLeveling;
                cbSingleplayerSettings.Checked = sm.SinglePlayerSettings;
                CbAtlasSettings.Checked = sm.AtlasSettings;
            }

            if (sm.statMultipliers == null) return;
            int loopTo = Math.Min(Stats.StatsCount, sm.statMultipliers.Length);
            for (int s = 0; s < loopTo; s++)
            {
                _multSetter[s].Multipliers = sm.statMultipliers[s];
            }
        }

        private void Settings_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing
                && ActiveControl != buttonOK
                && ActiveControl != buttonCancel
                && Properties.Settings.Default.AskSaveSettingsOnClose)
            {
                switch (MessageBox.Show("Save settings?", "Save settings?", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning))
                {
                    case DialogResult.Yes:
                        SaveSettings();
                        break;
                    case DialogResult.No: break;
                    default:
                        e.Cancel = true;
                        return;
                }
            }
            LastTabPageIndex = (SettingsTabPages)tabControlSettings.SelectedIndex;
        }

        private void cbMoveImportedFileToSubFolder_CheckedChanged(object sender, EventArgs e)
        {
            if (cbMoveImportedFileToSubFolder.Checked)
                cbDeleteAutoImportedFile.Checked = false;
        }

        private void cbDeleteAutoImportedFile_CheckedChanged(object sender, EventArgs e)
        {
            if (cbDeleteAutoImportedFile.Checked)
                cbMoveImportedFileToSubFolder.Checked = false;
        }

        private void btExportMultipliers_Click(object sender, EventArgs e)
        {
            using var dlg = new SaveFileDialog();
            dlg.Filter = "ARK Multiplier File (*.ini)|*.ini";
            dlg.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            dlg.FileName = "ASBMultipliers";
            if (dlg.ShowDialog() != DialogResult.OK) return;
            try
            {
                File.WriteAllText(dlg.FileName, GetMultiplierSettings());
            }
            catch (Exception ex)
            {
                MessageBoxes.ExceptionMessageBox(ex, "Error while writing settings file:", "File writing error");
            }
        }

        private void BtSettingsToClipboard_Click(object sender, EventArgs e)
        {
            if (!ClipboardHandler.SetText(GetMultiplierSettings(), out var error))
                MessageBoxes.ShowMessageBox($"Error while trying to copy data to the clipboard. Error: {error}");
        }

        /// <summary>
        /// Returns the multipliers for the stats, taming and breeding in a string.
        /// </summary>
        private string GetMultiplierSettings()
        {
            var sb = new System.Text.StringBuilder();
            var cultureForStrings = System.Globalization.CultureInfo.GetCultureInfo("en-US");

            // stat multipliers
            for (int s = 0; s < Stats.StatsCount; s++)
            {
                sb.AppendLine($"PerLevelStatsMultiplier_DinoTamed_Add[{s}] = {_multSetter[s].Multipliers[0].ToString(cultureForStrings)}");
                sb.AppendLine($"PerLevelStatsMultiplier_DinoTamed_Affinity[{s}] = {_multSetter[s].Multipliers[1].ToString(cultureForStrings)}");
                sb.AppendLine($"PerLevelStatsMultiplier_DinoTamed[{s}] = {_multSetter[s].Multipliers[2].ToString(cultureForStrings)}");
                sb.AppendLine($"PerLevelStatsMultiplier_DinoWild[{s}] = {_multSetter[s].Multipliers[3].ToString(cultureForStrings)}");
            }

            // breeding multipliers
            sb.AppendLine($"MatingIntervalMultiplier = {nudMatingInterval.Value.ToString(cultureForStrings)}");
            sb.AppendLine($"EggHatchSpeedMultiplier = {nudEggHatchSpeed.Value.ToString(cultureForStrings)}");
            sb.AppendLine($"MatingSpeedMultiplier = {nudMatingSpeed.Value.ToString(cultureForStrings)}");
            sb.AppendLine($"BabyMatureSpeedMultiplier = {nudBabyMatureSpeed.Value.ToString(cultureForStrings)}");
            sb.AppendLine($"BabyImprintingStatScaleMultiplier = {nudBabyImprintingStatScale.Value.ToString(cultureForStrings)}");
            sb.AppendLine($"BabyImprintAmountMultiplier = {nudBabyImprintAmount.Value.ToString(cultureForStrings)}");
            sb.AppendLine($"BabyCuddleIntervalMultiplier = {nudBabyCuddleInterval.Value.ToString(cultureForStrings)}");
            sb.AppendLine($"BabyFoodConsumptionSpeedMultiplier = {nudBabyFoodConsumptionSpeed.Value.ToString(cultureForStrings)}");

            sb.AppendLine($"bUseSingleplayerSettings = {(cbSingleplayerSettings.Checked ? "true" : "false")}");
            sb.AppendLine($"DestroyTamesOverLevelClamp = {nudMaxServerLevel.Value.ToString(cultureForStrings)}");

            // taming multipliers
            sb.AppendLine($"TamingSpeedMultiplier = {nudTamingSpeed.Value.ToString(cultureForStrings)}");
            sb.AppendLine($"DinoCharacterFoodDrainMultiplier = {nudDinoCharacterFoodDrain.Value.ToString(cultureForStrings)}");
            sb.AppendLine($"WildDinoCharacterFoodDrainMultiplier = {NudWildDinoCharacterFoodDrainMultiplier.Value.ToString(cultureForStrings)}");
            sb.AppendLine($"WildDinoTorporDrainMultiplier = {NudWildDinoTorporDrainMultiplier.Value.ToString(cultureForStrings)}");

            //// the settings below are not settings that appear in ARK server config files and are used only in ASB
            // max levels
            sb.AppendLine($"ASBMaxWildLevels_Dinos = {nudMaxWildLevels.Value.ToString(cultureForStrings)}");
            sb.AppendLine($"ASBMaxDomLevels_Dinos = {nudMaxDomLevels.Value.ToString(cultureForStrings)}");
            sb.AppendLine($"ASBMaxGraphLevels = {nudMaxGraphLevel.Value.ToString(cultureForStrings)}");

            // extractor
            sb.AppendLine($"ASBExtractorWildLevelSteps = {(cbConsiderWildLevelSteps.Checked ? nudWildLevelStep.Value.ToString(cultureForStrings) : "1")}");
            sb.AppendLine($"ASBAllowHyperImprinting = {(cbAllowMoreThanHundredImprinting.Checked ? "true" : "false")}");
            sb.AppendLine($"bAllowSpeedLeveling = {(CbAllowSpeedLeveling.Checked ? "true" : "false")}");
            sb.AppendLine($"bAllowFlyerSpeedLeveling = {(CbAllowFlyerSpeedLeveling.Checked ? "true" : "false")}");

            // event multipliers
            sb.AppendLine($"ASBEvent_MatingIntervalMultiplier = {nudMatingIntervalEvent.Value.ToString(cultureForStrings)}");
            sb.AppendLine($"ASBEvent_EggHatchSpeedMultiplier = {nudEggHatchSpeedEvent.Value.ToString(cultureForStrings)}");
            sb.AppendLine($"ASBEvent_BabyMatureSpeedMultiplier = {nudBabyMatureSpeedEvent.Value.ToString(cultureForStrings)}");
            sb.AppendLine($"ASBEvent_BabyCuddleIntervalMultiplier = {nudBabyCuddleIntervalEvent.Value.ToString(cultureForStrings)}");
            sb.AppendLine($"ASBEvent_BabyFoodConsumptionSpeedMultiplier = {nudBabyFoodConsumptionSpeedEvent.Value.ToString(cultureForStrings)}");
            sb.AppendLine($"ASBEvent_TamingSpeedMultiplier = {nudTamingSpeedEvent.Value.ToString(cultureForStrings)}");
            sb.AppendLine($"ASBEvent_DinoCharacterFoodDrainMultiplier = {nudDinoCharacterFoodDrainEvent.Value.ToString(cultureForStrings)}");

            return sb.ToString();
        }

        public enum SettingsTabPages
        {
            Unknown = -1,
            Multipliers = 0,
            General = 1,
            Visuals = 2,
            InfoGraphicPreview = 3,
            SaveImport = 4,
            ExportedImport = 5,
            Timers = 6,
            Overlay = 7,
            Ocr = 8
        }

        private void cbCustomOverlayLocation_CheckedChanged(object sender, EventArgs e)
        {
            pCustomOverlayLocation.Enabled = cbCustomOverlayLocation.Checked;
        }

        private void BtGameNameAse_Click(object sender, EventArgs e)
        {
            tbOCRCaptureApp.Text = DefaultOcrProcessNameAse;
        }

        private void BtGameNameAsa_Click(object sender, EventArgs e)
        {
            tbOCRCaptureApp.Text = DefaultOcrProcessNameAsa;
        }

        private void Localization()
        {
            Loc.ControlText(buttonOK, "OK");
            Loc.ControlText(buttonCancel, "Cancel");
            Loc.ControlText(BtBeepFailure, _tt);
            Loc.ControlText(BtBeepSuccess, _tt);
            Loc.ControlText(BtBeepTop, _tt);
            Loc.ControlText(BtBeepNewTop, _tt);
            Loc.ControlText(BtBeepUpdated, _tt);
            Loc.ControlText(BtBeepNewColor, _tt);
            Loc.ControlText(BtBeepNewRegionColor, _tt);
            Loc.ControlText(BtBeepDesiredColor, _tt);
            Loc.ControlText(BtGetExportFolderAutomatically);
        }

        private void cbSingleplayerSettings_CheckedChanged(object sender, EventArgs e)
        {
            if (cbSingleplayerSettings.Checked)
            {
                if (nudMaxDomLevels.Value != CreatureCollection.MaxDomLevelSinglePlayerDefault)
                    LbDefaultLevelups.Text = $"default: {CreatureCollection.MaxDomLevelSinglePlayerDefault}";
                else LbDefaultLevelups.Text = string.Empty;
            }
            else
            {
                if (nudMaxDomLevels.Value != CreatureCollection.MaxDomLevelDefault)
                    LbDefaultLevelups.Text = $"default: {CreatureCollection.MaxDomLevelDefault}";
                else LbDefaultLevelups.Text = string.Empty;
            }
        }

        private void BtBeepFailure_Click(object sender, EventArgs e) => SoundFeedback.BeepSignal(SoundFeedback.FeedbackSounds.Failure);

        private void BtBeepSuccess_Click(object sender, EventArgs e) => SoundFeedback.BeepSignal(SoundFeedback.FeedbackSounds.Success);

        private void BtBeepTop_Click(object sender, EventArgs e) => SoundFeedback.BeepSignal(SoundFeedback.FeedbackSounds.Good);

        private void BtBeepNewTop_Click(object sender, EventArgs e) => SoundFeedback.BeepSignal(SoundFeedback.FeedbackSounds.Great);

        private void BtBeepUpdated_Click(object sender, EventArgs e) => SoundFeedback.BeepSignal(SoundFeedback.FeedbackSounds.Updated);

        private void BtBeepNewColor_Click(object sender, EventArgs e) => SoundFeedback.BeepSignal(SoundFeedback.FeedbackSounds.NewColor);

        private void BtBeepNewRegionColor_Click(object sender, EventArgs e) => SoundFeedback.BeepSignal(SoundFeedback.FeedbackSounds.NewRegionColor);

        private void BtBeepDesiredColor_Click(object sender, EventArgs e) => SoundFeedback.BeepSignal(SoundFeedback.FeedbackSounds.NewDesiredColor);

        private void BtImportArchiveFolder_Click(object sender, EventArgs e)
        {
            // get folder of first export path
            SelectFolder(BtImportArchiveFolder,
                BtImportArchiveFolder.Tag is string lastFolder && !string.IsNullOrEmpty(lastFolder)
                ? lastFolder
                : aTExportFolderLocationsBindingSource.OfType<ATImportExportedFolderLocation>()
                    .Where(location => !string.IsNullOrWhiteSpace(location.FolderPath))
                    .Select(location => location.FolderPath).FirstOrDefault());
        }

        private void SelectFolder(Button folderButton, string initialFolder = null, bool displayFullPathOnButton = false)
        {
            using var dlg = new FolderBrowserDialog();
            dlg.RootFolder = Environment.SpecialFolder.Desktop;
            if (!string.IsNullOrEmpty(initialFolder) && Directory.Exists(initialFolder))
                dlg.SelectedPath = initialFolder;
            if (dlg.ShowDialog() == DialogResult.OK)
            {
                SetFolderSelectionButton(folderButton, dlg.SelectedPath, displayFullPathOnButton);
            }
        }

        /// <summary>
        /// Sets the Text and Tag of a button to a folder path
        /// </summary>
        private void SetFolderSelectionButton(Button button, string folderPath = null, bool displayFullPathOnButton = false)
        {
            button.Text = string.IsNullOrEmpty(folderPath) ? $"<{Loc.S("na")}>" : displayFullPathOnButton ? folderPath : Path.GetFileName(folderPath);
            button.Tag = folderPath;
            if (!button.AutoEllipsis)
                _tt.SetToolTip(button, folderPath);
        }

        private void BtGetExportFolderAutomatically_Click(object sender, EventArgs e)
        {
            if (ArkInstallationPath.GetListOfExportFolders(out (string path, string steamPlayerName)[] arkExportFolders, out string error))
            {
                var anyFolderExists = false;
                // only add folders if they exist and are not yet in the list
                var exportFolderLocations = aTExportFolderLocationsBindingSource.OfType<ATImportExportedFolderLocation>().ToList();
                foreach (var location in arkExportFolders)
                {
                    if (Directory.Exists(location.path))
                    {
                        anyFolderExists = true;
                        if (exportFolderLocations.All(f => f.FolderPath != location.path))
                            exportFolderLocations.Add(ATImportExportedFolderLocation.CreateFromString(
                                   $"{location.steamPlayerName}||{location.path}"));
                    }
                }

                if (!anyFolderExists) MessageBoxes.ShowMessageBox("No export folders found. Did you already export a creature in game?\nTo do that, walk to a creature, hold the E key and select Options - Export Data.\nThis works only on the Steam and the Epic version of the game.");

                if (!exportFolderLocations.Any()) return;

                // order the entries so that the folder with the newest file is the default
                var orderedList = ArkInstallationPath.OrderByNewestFileInFolders(exportFolderLocations.Select(l => (l.FolderPath, l)));

                aTExportFolderLocationsBindingSource.Clear();

                foreach (var iel in orderedList)
                    aTExportFolderLocationsBindingSource.Add(iel);
            }
            else
            {
                MessageBox.Show(
                    Loc.S("ExportFolderDetectionFailed") + (string.IsNullOrEmpty(error) ? string.Empty : "\n\n" + error),
                    "Folder detection failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>
        /// Opens a colorDialog and sets the BackColor of the button to the according color.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void ColorButtonClick(object sender, EventArgs e)
        {
            if (!(sender is Button bt)) return;

            colorDialog1.Color = bt.BackColor;
            if (colorDialog1.ShowDialog() != DialogResult.OK) return;

            bt.SetBackColorAndAccordingForeColor(colorDialog1.Color);
            ShowInfoGraphicPreview();
        }

        private void BtBackupFolder_Click(object sender, EventArgs e)
        {
            SelectFolder(BtBackupFolder, BtBackupFolder.Tag as string, true);
        }

        private void BtClearBackupFolder_Click(object sender, EventArgs e)
        {
            SetFolderSelectionButton(BtBackupFolder);
        }

        private void CbHighlightAdjustedMultipliers_CheckedChanged(object sender, EventArgs e)
        {
            bool highlight = CbHighlightAdjustedMultipliers.Checked;
            for (int s = 0; s < Stats.StatsCount; s++)
                _multSetter[s].SetHighlighted(highlight);
            nudTamingSpeed.SetExtraHighlightNonDefault(highlight);
            nudDinoCharacterFoodDrain.SetExtraHighlightNonDefault(highlight);
            NudWildDinoTorporDrainMultiplier.SetExtraHighlightNonDefault(highlight);
            nudMatingSpeed.SetExtraHighlightNonDefault(highlight);
            nudMatingInterval.SetExtraHighlightNonDefault(highlight);
            nudEggHatchSpeed.SetExtraHighlightNonDefault(highlight);
            nudBabyMatureSpeed.SetExtraHighlightNonDefault(highlight);
            nudBabyCuddleInterval.SetExtraHighlightNonDefault(highlight);
            nudBabyImprintAmount.SetExtraHighlightNonDefault(highlight);
            nudBabyImprintingStatScale.SetExtraHighlightNonDefault(highlight);
            nudBabyFoodConsumptionSpeed.SetExtraHighlightNonDefault(highlight);
            nudTamedDinoCharacterFoodDrain.SetExtraHighlightNonDefault(highlight);
            HighlightCheckbox(cbSingleplayerSettings);
            HighlightCheckbox(CbAllowSpeedLeveling);
            HighlightCheckbox(CbAllowFlyerSpeedLeveling);
            HighlightCheckbox(CbAtlasSettings);

            void HighlightCheckbox(CheckBox cb, bool defaultUnchecked = true)
            {
                cb.SetBackColorAndAccordingForeColor(highlight && cb.Checked == defaultUnchecked ? Color.FromArgb(220, 120, 20) : Color.Transparent);
            }
        }

        private void BExportSpreadsheetMoveUp_Click(object sender, EventArgs e)
        {
            ExportSpreadSheetMoveItem(-1);
        }

        private void BExportSpreadsheetMoveDown_Click(object sender, EventArgs e)
        {
            ExportSpreadSheetMoveItem(1);
        }

        private void ExportSpreadSheetMoveItem(int moveDifference)
        {
            if (ClbExportSpreadsheetFields.SelectedIndex < 0)
                return;

            // Calculate new index using moveDifference
            var oldIndex = ClbExportSpreadsheetFields.SelectedIndex;
            var newIndex = oldIndex + moveDifference;

            // Checking bounds of the range
            if (newIndex < 0) newIndex = 0;
            if (newIndex >= ClbExportSpreadsheetFields.Items.Count)
                newIndex = ClbExportSpreadsheetFields.Items.Count - 1;

            if (newIndex == oldIndex)
                return;

            var selected = ClbExportSpreadsheetFields.SelectedItem;
            var isChecked = ClbExportSpreadsheetFields.GetItemChecked(oldIndex);

            // Removing removable element
            ClbExportSpreadsheetFields.Items.Remove(selected);
            // Insert it in new position
            ClbExportSpreadsheetFields.Items.Insert(newIndex, selected);
            // Restore selection
            ClbExportSpreadsheetFields.SetSelected(newIndex, true);
            // Restore checked state
            ClbExportSpreadsheetFields.SetItemChecked(newIndex, isChecked);
        }

        private void CbExportTableFieldsAll_CheckedChanged(object sender, EventArgs e)
        {
            var setTo = CbExportTableFieldsAll.Checked;
            var count = ClbExportSpreadsheetFields.Items.Count;
            for (int i = 0; i < count; i++)
            {
                ClbExportSpreadsheetFields.SetItemChecked(i, setTo);
            }
        }

        private readonly DataGridViewCellStyle _styleDefaultEntry = new DataGridViewCellStyle { BackColor = UiColors.Current.Success, ForeColor = Utils.ForeColor(UiColors.Current.Success) };
        private readonly DataGridViewCellStyle _styleFolderNotFound = new DataGridViewCellStyle { BackColor = UiColors.Current.Error, ForeColor = Utils.ForeColor(UiColors.Current.Error) };

        private void HighlightDefaultImportExportFolderEntry()
        {
            var rowCount = dataGridViewExportFolders.RowCount;
            if (rowCount == 0) return;

            dataGridViewExportFolders.Rows[0].DefaultCellStyle = DirectoryExists(0) ? _styleDefaultEntry : _styleFolderNotFound;
            for (int i = 1; i < rowCount; i++)
                dataGridViewExportFolders.Rows[i].DefaultCellStyle = DirectoryExists(i) ? null : _styleFolderNotFound;

            bool DirectoryExists(int r) => dataGridViewExportFolders.Rows[r].Cells[2].Value is string path &&
                                           Directory.Exists(path);
        }

        private void HighlightMissingFilesInImportSaveFileView()
        {
            var rowCount = dataGridView_FileLocations.RowCount;
            for (int i = 0; i < rowCount; i++)
            {
                dataGridView_FileLocations.Rows[i].DefaultCellStyle = dataGridView_FileLocations.Rows[i].Cells[2].Value is string filePath
                    && !filePath.StartsWith("ftp") && !File.Exists(filePath)
                    ? _styleFolderNotFound
                    : null;
            }
        }

        #region InfoGraphic Preview

        private Creature _infoGraphicPreviewCreature;
        private readonly Debouncer _infoGraphicPreviewDebouncer = new Debouncer();

        private void CbInfoGraphicCheckBoxRadioButtonChanged(object sender, EventArgs e) => ShowInfoGraphicPreviewDebounced();

        private void CbbInfoGraphicBackgroundResizing_SelectedIndexChanged(object sender, EventArgs e) => ShowInfoGraphicPreviewDebounced();

        private void ShowInfoGraphicPreviewDebounced(int debounceMs = 300) =>
            _infoGraphicPreviewDebouncer.Debounce(debounceMs, ShowInfoGraphicPreview, Dispatcher.CurrentDispatcher);
        /// <summary>
        /// Shows the classic settings or the modern ones, depending on the selected style.
        /// </summary>
        private void UpdateInfoGraphicStyleControlVisibility()
        {
            var modern = (InfoGraphicStyles)Math.Max(0, CbbInfoGraphicStyle.SelectedIndex) == InfoGraphicStyles.Modern;
            GbInfoGraphicModern.Visible = modern;
            groupBox28.Visible = !modern;
            groupBox32.Visible = !modern;
        }

        private void CbbInfoGraphicStyle_SelectedIndexChanged(object sender, EventArgs e)
        {
            UpdateInfoGraphicStyleControlVisibility();
            ShowInfoGraphicPreviewDebounced(0);
        }

        private void CbbInfoGraphicModern_SelectedIndexChanged(object sender, EventArgs e) =>
            ShowInfoGraphicPreviewDebounced();

        /// <summary>
        /// Custom background of the modern info graphic. Empty means the theme decides, which the
        /// button shows by its caption rather than by a color.
        /// </summary>
        private Color _infoGraphicModernBackColor = Color.Empty;

        private void SetModernBackColorButton(Color color)
        {
            _infoGraphicModernBackColor = color;
            if (color.IsEmpty || color.A == 0)
            {
                BtInfoGraphicModernBackColor.UseVisualStyleBackColor = true;
                BtInfoGraphicModernBackColor.SetBackColorAndAccordingForeColor(Color.Transparent);
                BtInfoGraphicModernBackColor.Text = "From theme";
                return;
            }

            BtInfoGraphicModernBackColor.SetBackColorAndAccordingForeColor(Color.FromArgb(255, color));
            BtInfoGraphicModernBackColor.Text = "Custom";
        }

        private void BtInfoGraphicModernBackColor_Click(object sender, EventArgs e)
        {
            colorDialog1.Color = _infoGraphicModernBackColor.IsEmpty
                ? Color.FromArgb(0x0B, 0x1A, 0x20)
                : _infoGraphicModernBackColor;
            if (colorDialog1.ShowDialog() != DialogResult.OK) return;

            SetModernBackColorButton(colorDialog1.Color);
            ShowInfoGraphicPreviewDebounced(0);
        }

        private void BtInfoGraphicModernResetColors_Click(object sender, EventArgs e)
        {
            BtInfoGraphicModernAccentColor.SetBackColorAndAccordingForeColor(
                ModernInfoGraphicSettings.DefaultAccent);
            SetModernBackColorButton(Color.Empty);
            CbInfoGraphicModernAccentFromCreature.Checked = false;
            ShowInfoGraphicPreviewDebounced(0);
        }

        /// <summary>
        /// Index of a stored setting, limited to the entries the combo box actually has.
        /// </summary>
        private static int ClampIndex(int index, ComboBox cbb) =>
            cbb.Items.Count == 0 ? -1 : Math.Max(0, Math.Min(index, cbb.Items.Count - 1));

        private async Task ShowInfoGraphicPreview()
        {
            if (_infoGraphicPreviewCreature == null)
                CreateInfoGraphicCreature();
            if (_infoGraphicPreviewCreature == null) return;

            if ((InfoGraphicStyles)Math.Max(0, CbbInfoGraphicStyle.SelectedIndex) == InfoGraphicStyles.Modern)
            {
                await ShowModernInfoGraphicPreview();
                return;
            }

            var infoGraphicSettings = new InfoGraphicSettings
            {
                infoGraphicHeight = (int)nudInfoGraphicHeight.Value,
                fontName = CbbInfoGraphicFontName.Text,
                foreColor = Color.FromArgb((int)NudInfoGraphicFgAlpha.Value, BtInfoGraphicForeColor.BackColor),
                backColor = Color.FromArgb((int)NudInfoGraphicBgAlpha.Value, BtInfoGraphicBackColor.BackColor),
                borderColor = Color.FromArgb((int)NudInfoGraphicBorderAlpha.Value, BtInfoGraphicBorderColor.BackColor),
                borderWidth = (int)NudInfoGraphicBorderWidth.Value,
                borderRadius = (float)NudInfoGraphicBorderRadius.Value,
                Padding = [(int)NudInfoGraphicPaddingTop.Value, (int)NudInfoGraphicPaddingRight.Value, (int)NudInfoGraphicPaddingBottom.Value, (int)NudInfoGraphicPaddingLeft.Value],
                colorOutlineText = Color.FromArgb((int)NudInfoGraphicTextOutlineAlpha.Value, BtInfoGraphicTextOutlineColor.BackColor),
                colorOutlineCreature = Color.FromArgb((int)NudInfoGraphicCreatureOutlineAlpha.Value, BtInfoGraphicCreatureOutlineColor.BackColor),
                widthOutlineCreature = (int)NudInfoGraphicCreatureOutlineWidth.Value,
                creatureOutlineBlurring = (float)NudInfoGraphicCreatureOutlineBlurring.Value,
                creatureScaling = (float)NudInfoGraphicCreatureScaling.Value,
                widthOutlineText = (float)NudInfoGraphicTextOutlineWidth.Value,
                displayCreatureName = CbInfoGraphicCreatureName.Checked,
                displayWithDomLevels = RbInfoGraphicDomValues.Checked,
                displaySumWildMutLevels = CbInfoGraphicSumWildMut.Checked,
                displayMutations = CbInfoGraphicMutationCounter.Checked,
                displayGenerations = CbInfoGraphicGenerations.Checked,
                displayStatValues = CbInfoGraphicStatValues.Checked,
                displayMaxWildLevel = CbInfoGraphicDisplayMaxWildLevel.Checked,
                displayExtraRegionNames = CbInfoGraphicAddRegionNames.Checked,
                displayRegionNamesIfNoImage = CbInfoGraphicColorRegionNamesIfNoImage.Checked,
                backgroundImagePath = InfoGraphicBackgroundImagePath,
                BackgroundImageResizing = (InfoGraphicSettings.BackgroundImageResizings)(CbbInfoGraphicBackgroundResizing.SelectedItem ?? InfoGraphicSettings.BackgroundImageResizings.Original),
                ColorBasedOnCreature = CbInfoGraphicColorsByCreature.Checked,
                TintBackgroundImage = CbInfoGraphicTintBackgroundByCreature.Checked
            };

            var bmp = await _infoGraphicPreviewCreature.InfoGraphicAsync(_cc, infoGraphicSettings);

            if (bmp == null) return;
            PbInfoGraphicPreview.SizeMode = PictureBoxSizeMode.Normal;
            PbInfoGraphicPreview.Size = bmp.Size;
            PbInfoGraphicPreview.SetImageAndDisposeOld(bmp);
            HighlightBackgroundOpacityIssue();
        }

        private async Task ShowModernInfoGraphicPreview()
        {
            var modernSettings = new ModernInfoGraphicSettings
            {
                Width = (int)NudInfoGraphicModernWidth.Value,
                Theme = (ModernInfoGraphicSettings.ModernThemes)Math.Max(0, CbbInfoGraphicModernTheme.SelectedIndex),
                FontName = CbbInfoGraphicModernFontName.Text,
                AccentColor = BtInfoGraphicModernAccentColor.BackColor,
                BackgroundColor = _infoGraphicModernBackColor,
                AccentFromCreature = CbInfoGraphicModernAccentFromCreature.Checked,
                BarsByLevelQuality = CbInfoGraphicModernBarsByLevelQuality.Checked,
                ValueDisplay = (ModernInfoGraphicSettings.StatValueDisplays)Math.Max(0, CbbInfoGraphicModernValueDisplay.SelectedIndex),
                RegionNames = (ModernInfoGraphicSettings.ColorRegionNameDisplays)Math.Max(0, CbbInfoGraphicModernRegionNames.SelectedIndex),
                ShowCreatureName = CbInfoGraphicModernShowCreatureName.Checked,
                ShowSpecies = CbInfoGraphicModernShowSpecies.Checked,
                ShowGeneration = CbInfoGraphicModernShowGeneration.Checked,
                ShowMaxWildLevel = CbInfoGraphicModernShowMaxWildLevel.Checked,
                SumWildAndMutatedLevels = CbInfoGraphicModernSumWildMut.Checked,
                ArtworkHalo = CbInfoGraphicModernArtworkHalo.Checked,
                ShowSpeciesSuffixes = CbInfoGraphicModernShowSpeciesSuffixes.Checked,
                ShowStatValues = CbInfoGraphicModernShowStatValues.Checked,
                ShowColors = CbInfoGraphicModernShowColors.Checked,
                ShowMutations = CbInfoGraphicModernShowMutations.Checked,
                TransparentBackground = CbInfoGraphicModernTransparentBackground.Checked
            };

            var bmp = await ModernInfoGraphic.RenderAsync(_infoGraphicPreviewCreature, _cc, modernSettings);
            if (bmp == null) return;

            // the exported card is deliberately larger than the space available here, show it
            // scaled to fit. The saved and copied image always uses the full configured width.
            const int maxPreviewHeight = 330;
            var previewScale = Math.Min(1f, maxPreviewHeight / (float)bmp.Height);
            PbInfoGraphicPreview.SizeMode = PictureBoxSizeMode.Zoom;
            PbInfoGraphicPreview.Size = new Size((int)(bmp.Width * previewScale), (int)(bmp.Height * previewScale));
            PbInfoGraphicPreview.SetImageAndDisposeOld(bmp);
        }

        private void BtNewRandomInfoGraphicCreature_Click(object sender, EventArgs e)
        {
            _infoGraphicPreviewCreature = null;
            ShowInfoGraphicPreview();
        }

        private void CreateInfoGraphicCreature()
        {
            _infoGraphicPreviewCreature = DummyCreatures.CreateCreatures(1)?.FirstOrDefault();
            if (_infoGraphicPreviewCreature == null) return;
            // add some dom levels
            var rand = new Random();
            _infoGraphicPreviewCreature.levelsDom[Stats.Health] = rand.Next(20);
            _infoGraphicPreviewCreature.levelsDom[Stats.Stamina] = rand.Next(20);
            _infoGraphicPreviewCreature.levelsDom[Stats.Weight] = rand.Next(20);
            _infoGraphicPreviewCreature.levelsDom[Stats.MeleeDamageMultiplier] = rand.Next(20);
            if (RbGameAsa.Checked)
            {
                _infoGraphicPreviewCreature.levelsMutated[Stats.Health] = rand.Next(5) * Ark.LevelsAddedPerMutation;
                _infoGraphicPreviewCreature.levelsMutated[Stats.Stamina] = rand.Next(5) * Ark.LevelsAddedPerMutation;
                _infoGraphicPreviewCreature.levelsMutated[Stats.Weight] = rand.Next(5) * Ark.LevelsAddedPerMutation;
                _infoGraphicPreviewCreature.levelsMutated[Stats.MeleeDamageMultiplier] = rand.Next(5) * Ark.LevelsAddedPerMutation;
            }
            _infoGraphicPreviewCreature.mutationsMaternal = _infoGraphicPreviewCreature.levelsMutated.Sum() / Ark.LevelsAddedPerMutation + rand.Next(5);

            _infoGraphicPreviewCreature.RecalculateCreatureValues(_cc.wildLevelStep);
        }

        private void CbbInfoGraphicFontName_SelectedIndexChanged(object sender, EventArgs e) => ShowInfoGraphicPreviewDebounced();

        private void NudInfoGraphicValueChanged(object sender, EventArgs e) => ShowInfoGraphicPreviewDebounced();
        private void NudInfoGraphicCheckedChanged(object sender, EventArgs e) => ShowInfoGraphicPreviewDebounced();

        private void BtInfoGraphicBackgroundImagePath_Click(object sender, EventArgs e)
        {
            var initialFolder = string.IsNullOrEmpty(InfoGraphicBackgroundImagePath)
                ? _lastInfoGraphicBackgroundFolder
                : Path.GetDirectoryName(InfoGraphicBackgroundImagePath);
            using var openFileDialog = new OpenFileDialog();
            openFileDialog.Filter = "Image Files|*.bmp;*.jpg;*.jpeg;*.png|All Files|*.*";
            openFileDialog.Title = "Select Background Image for InfoGraphic";
            if (!string.IsNullOrEmpty(initialFolder))
                openFileDialog.InitialDirectory = initialFolder;

            if (openFileDialog.ShowDialog() != DialogResult.OK) return;

            InfoGraphicBackgroundImagePath = openFileDialog.FileName;
        }

        private void BtInfoGraphicColorTextOutlineAuto_Click(object sender, EventArgs e)
        {
            var dark = Utils.ForeColor(BtInfoGraphicForeColor.BackColor).R < 100;
            var outlineColor = Utils.AdjustColorLight(BtInfoGraphicForeColor.BackColor, dark ? -.8 : .8);
            BtInfoGraphicTextOutlineColor.SetBackColorAndAccordingForeColor(outlineColor);
            if (NudInfoGraphicTextOutlineWidth.Value == 0) NudInfoGraphicTextOutlineWidth.Value = 1;
            else ShowInfoGraphicPreview();
        }

        private void BtInfoGraphicClearBgImg_Click(object sender, EventArgs e) => InfoGraphicBackgroundImagePath = null;

        private string _infoGraphicBackgroundImagePath;

        private string InfoGraphicBackgroundImagePath
        {
            get => _infoGraphicBackgroundImagePath;
            set
            {
                _infoGraphicBackgroundImagePath = value;
                BtInfoGraphicBackgroundImagePath.Text = $"Background image{Environment.NewLine}{(string.IsNullOrEmpty(value) ? "<none>" : Path.GetFileName(value))}";
                if (value != null)
                    _lastInfoGraphicBackgroundFolder = Path.GetDirectoryName(value);
                ShowInfoGraphicPreviewDebounced(50);
            }
        }

        /// <summary>
        /// If an infographic background image is selected and the background color opacity is set to 255, highlight the info that this will hide the image.
        /// </summary>
        private void HighlightBackgroundOpacityIssue()
        {
            var highlight = NudInfoGraphicBgAlpha.Value > 254 && !string.IsNullOrEmpty(InfoGraphicBackgroundImagePath);
            label57.SetBackColorAndAccordingForeColor(highlight ? UiColors.Current.Error : Color.Transparent);
            NudInfoGraphicBgAlpha.BackColor = highlight ? UiColors.Current.Error : SystemColors.Window;
        }

        private void BtInfoGraphicStitchBackgroundColor_Click(object sender, EventArgs e)
        {
            colorDialog1.Color = BtInfoGraphicStitchBackgroundColor.BackColor;
            if (colorDialog1.ShowDialog() != DialogResult.OK) return;
            BtInfoGraphicStitchBackgroundColor.SetBackColorAndAccordingForeColor(colorDialog1.Color);
        }

        #endregion

        private void CbNaturalSorting_CheckedChanged(object sender, EventArgs e)
        {
            var isChecked = ((CheckBox)sender).Checked;
            if (!isChecked)
                CbNaturalSortIgnoreSpaces.Checked = false;
            CbNaturalSortIgnoreSpaces.Enabled = isChecked;
        }

        private void BtImportSettingsSelectFile_Click(object sender, EventArgs e)
        {
            // import settings from text file
            using (var dlg = new OpenFileDialog
            {
                Filter = "ARK Multiplier File (*.ini)|*.ini",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
                CheckFileExists = true
            })
            {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                ExtractSettingsFromFile(dlg.FileName);
            }
        }

        private void CbAllowSpeedLeveling_CheckedChanged(object sender, EventArgs e)
        {
            if (!CbAllowSpeedLeveling.Checked)
                CbAllowFlyerSpeedLeveling.Checked = false;
        }

        private void CbAllowFlyerSpeedLeveling_CheckedChanged(object sender, EventArgs e)
        {
            if (CbAllowFlyerSpeedLeveling.Checked && RbGameAsa.Checked)
                CbAllowSpeedLeveling.Checked = true;
        }

        private void BtAutoImportLocalSettings_Click(object sender, EventArgs e)
        {
            // detect the game.ini and gameUserSettings.ini in the local installation and ask which to import

            if (!ArkInstallationPath.GetLocalArkConfigPaths(out (string, Ark.Game)[] localConfigPaths, out var error))
            {
                MessageBoxes.ShowMessageBox(
                    "The local Ark installation config files couldn't be found, currently auto import is only supported for the Steam edition.\nYou can try to import the files by manually drag&drop them onto the settings window\n\n"
                    + error, "Config auto import error");
                return;
            }

            localConfigPaths = localConfigPaths.OrderBy(c => c.Item2 == Ark.Game.Ase).ToArray(); // display ASA first

            // ask which configs to import
            var importIndex = Utils.ShowListInput(localConfigPaths.Select(c => $"{c.Item2}: {c.Item1.Replace("\\", "\\ ")}").ToArray(), // adding zero width spaces to allow word wrapping
                "Select one of the configs to import.", "Auto import configs", 40);
            if (importIndex == -1) return;

            CbAtlasSettings.Checked = false;
            // first import gameUserSettings.ini, then game.ini since gameUserSettings can contain wrong allowSpeedLeveling settings
            ExtractSettingsFromFile(Path.Combine(localConfigPaths[importIndex].Item1, "gameUserSettings.ini"), true);
            ExtractSettingsFromFile(Path.Combine(localConfigPaths[importIndex].Item1, "game.ini"), true);

            if (localConfigPaths[importIndex].Item2 == Ark.Game.Asa) RbGameAsa.Checked = true;
            else RbGameAse.Checked = true;
        }

        private async void BtRemoteServerSettingsUri_Click(object sender, EventArgs e)
        {
            var uri = TbRemoteServerSettingsUri.Text;
            if (string.IsNullOrEmpty(uri))
            {
                MessageBoxes.ShowMessageBox("No url for a server settings file given. Enter the url to the text box near the button you just clicked.");
                return;
            }

            if (_cancellationTokenSource != null)
            {
                _cancellationTokenSource.Cancel();
                return;
            }

            try
            {
                var httpClient = WebService.GetHttpClient;
                _cancellationTokenSource = new CancellationTokenSource();
                BtRemoteServerSettingsUri.Text = "Cancel loading";
                string settingsText = null;
                using (var result = await httpClient.GetAsync(uri, _cancellationTokenSource.Token))
                {
                    if (!result.IsSuccessStatusCode)
                    {
                        MessageBoxes.ShowMessageBox(
                            $"Error when trying to load settings from{Environment.NewLine}{uri}{Environment.NewLine}StatusCode {(int)result.StatusCode}: {result.ReasonPhrase}");
                        return;
                    }

                    settingsText = await result.Content.ReadAsStringAsync();
                }

                if (string.IsNullOrEmpty(settingsText))
                {
                    MessageBoxes.ShowMessageBox(
                        $"The specified source{Environment.NewLine}{uri}{Environment.NewLine}contains not text, nothing was imported.");
                    return;
                }

                if (MessageBox.Show($"Apply the settings of the downloaded file?{Environment.NewLine}{uri}",
                        "Use downloaded settings?",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                {
                    ExtractSettingsFromText(settingsText, true);
                }

            }
            catch (InvalidOperationException ex)
            {
                MessageBoxes.ShowMessageBox(
                    $"The given url{Environment.NewLine}{uri}{Environment.NewLine}is not valid.{Environment.NewLine}{ex.Message}",
                    "Invalid url");
            }
            catch (TaskCanceledException ex)
            {
                if (_cancellationTokenSource?.IsCancellationRequested == true)
                {
                    // request canceled by user
                    return;
                }
                MessageBoxes.ShowMessageBox(
                    $"The given url{Environment.NewLine}{uri}{Environment.NewLine}didn't respond fast enough (timeout), maybe the url is incorrect.{Environment.NewLine}{ex.Message}",
                    "Timeout when loading server settings");
            }
            catch (Exception ex)
            {
                MessageBoxes.ExceptionMessageBox(ex, "Server settings file couldn't be loaded.");
            }
            finally
            {
                _cancellationTokenSource?.Dispose();
                _cancellationTokenSource = null;
                BtRemoteServerSettingsUri.Text = "Load remote settings";
            }
        }

        private void RbGameAsa_CheckedChanged(object sender, EventArgs e)
        {
            var isAsa = RbGameAsa.Checked;
            CbAllowSpeedLeveling.Visible = isAsa;
            if (isAsa && CbAllowFlyerSpeedLeveling.Checked)
                CbAllowSpeedLeveling.Checked = true;
        }

        private void BtnUpdateOfficialEventValues_Click(object sender, EventArgs e)
        {
            var gameType = CbbOfficialMultipliers.Text;

            try
            {
                var url = gameType == "ASA Arkpocalypse" ? "https://cdn2.arkdedicated.com/asa/arkpocalypse_dynamicconfig.ini"
                  : gameType == "ASA Smalltribes" ? "https://cdn2.arkdedicated.com/asa/smalltribes_dynamicconfig.ini"
                  : gameType == "ASA Official" ? "https://cdn2.arkdedicated.com/asa/dynamicconfig.ini"
                  : throw new Exception($"Unexpected official multipliers option {gameType}");

                var httpClient = WebService.GetHttpClient;

                var settingsText = httpClient.GetStringAsync(url).Result;
                ExtractEventSettingsFromText(settingsText);
            }
            catch (Exception ex)
            {
                MessageBoxes.ExceptionMessageBox(ex, "Server settings file couldn't be loaded.");
            }
        }

        private void BtOpenLevelColorOptions_Click(object sender, EventArgs e)
        {
            StatsOptionsForm.ShowWindow(this, Form1.StatsOptionsLevelColors, Form1.StatsOptionsConsiderTopStats, Form1.ColorOptionsWantedRegions);
        }

        private void BtOverlayPatternEdit_Click(object sender, EventArgs e)
        {
            if (_infoGraphicPreviewCreature == null)
                CreateInfoGraphicCreature();

            using (var pe = new PatternEditor(_infoGraphicPreviewCreature, null, null, null,
                       null, "Overlay pattern", Properties.Settings.Default.OverlayImportPattern, null, 0))
            {
                if (pe.ShowDialog() == DialogResult.OK)
                {
                    Properties.Settings.Default.OverlayImportPattern = pe.NamePattern;
                    Properties.Settings.Default.PatternNameToClipboardAfterManualApplication = pe.PatternNameToClipboardAfterManualApplication;
                }

                (Properties.Settings.Default.PatternEditorFormRectangle, _) = Utils.GetWindowRectangle(pe);
                Properties.Settings.Default.PatternEditorSplitterDistance = pe.SplitterDistance;
            }
        }

        private void propertyGrid1_Click(object sender, EventArgs e)
        {
            // PropertyGrid handles editing via its built-in color editor
        }

        private void LoadPaletteForSelectedKey()
        {
            if (CbbPaletteKey.SelectedItem is not string key) return;
            propertyGrid1.SelectedObject = UiColors.LoadSavedOrDefault(key);
            ApplyPreviewTheme();
        }

        private void BtnResetPalette_Click(object sender, EventArgs e)
        {
            if (CbbPaletteKey.SelectedItem is not string key) return;
            if (!UiColors.TryParsePaletteKey(key, out var colorMode, out var isDark)) return;
            propertyGrid1.SelectedObject = UiColors.GetDefaultPalette(colorMode, isDark);
        }

        private void PropertyGrid1_SelectedGridItemChanged(object sender, SelectedGridItemChangedEventArgs e)
        {
            UpdateColorPreview(e.NewSelection);
        }

        private void PropertyGrid1_PropertyValueChanged(object s, PropertyValueChangedEventArgs e)
        {
            UpdateColorPreview(propertyGrid1.SelectedGridItem);
        }

        private void UpdateColorPreview(GridItem item)
        {
            bool editingDark = CbbPaletteKey.SelectedItem is string pk && pk.EndsWith("_Dark", StringComparison.Ordinal);
            var themeBg = editingDark ? Color.FromArgb(30, 30, 30) : Color.FromArgb(240, 240, 240);
            var themeFg = editingDark ? Color.White : Color.Black;
            LblPreviewName.ForeColor = themeFg;

            if (item?.Value is float lightnessDelta && item.PropertyDescriptor?.Name.Contains("DeltaLightness") == true)
            {
                var defaultLevelColors = Form1.StatsOptionsLevelColors.GetDefaultOption();

                LblPreviewName.Text = item.Label;
                LblPreviewAsBackground.SetBackColorAndAccordingForeColor(Utils.AdjustColorLight(defaultLevelColors.GetLevelColor(0), lightnessDelta));
                LblPreviewAsBackground.Text = "0";
                LblPreviewAsForeground.SetBackColorAndAccordingForeColor(Utils.AdjustColorLight(defaultLevelColors.GetLevelColor(255), lightnessDelta));
                LblPreviewAsForeground.Text = "255";
                LblPreviewRgb.Text = string.Empty;
                return;
            }

            if (item?.Value is not Color color)
            {
                LblPreviewName.Text = "(select a color)";
                LblPreviewAsBackground.BackColor = themeBg;
                LblPreviewAsBackground.ForeColor = themeFg;
                LblPreviewAsForeground.BackColor = themeBg;
                LblPreviewAsForeground.ForeColor = themeFg;
                LblPreviewRgb.Text = string.Empty;
                return;
            }

            LblPreviewName.Text = item.Label;
            LblPreviewRgb.Text = $"R: {color.R}  G: {color.G}  B: {color.B}  (#{color.R:X2}{color.G:X2}{color.B:X2})";
            LblPreviewRgb.ForeColor = themeFg;

            // As background: auto-contrast text on the selected color
            LblPreviewAsBackground.SetBackColorAndAccordingForeColor(color);
            LblPreviewAsBackground.Text = $"\"{item.Label}\" as background";

            // As foreground: the selected color as text on the target theme's background
            LblPreviewAsForeground.BackColor = themeBg;
            LblPreviewAsForeground.ForeColor = color;
            LblPreviewAsForeground.Text = $"\"{item.Label}\" as text on {(editingDark ? "dark" : "light")} theme";
        }

        /// <summary>
        /// Applies the theme (light/dark) derived from the selected palette key
        /// to the entire preview GroupBox and its children.
        /// </summary>
        private void ApplyPreviewTheme()
        {
            bool editingDark = CbbPaletteKey.SelectedItem is string pk && pk.EndsWith("_Dark", StringComparison.Ordinal);
            var themeBg = editingDark ? Color.FromArgb(30, 30, 30) : Color.FromArgb(240, 240, 240);
            var themeFg = editingDark ? Color.White : Color.Black;

            GbColorPreview.BackColor = themeBg;
            GbColorPreview.ForeColor = themeFg;

            // Re-apply the current grid selection so sample labels pick up the new theme
            UpdateColorPreview(propertyGrid1.SelectedGridItem);
        }
    }
}
