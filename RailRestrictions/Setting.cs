// Rail Restrictions for Cities: Skylines II
// Copyright (C) 2026 CityGecko
// Licensed under the GNU General Public License v3 or later. See LICENSE.

using Colossal.IO.AssetDatabase;
using Game.Modding;
using Game.Settings;
using Game.Input;
using Game.UI;
using Game.UI.Localization;
using Game.UI.Widgets;
using RailRestrictions.Systems;
using Unity.Entities;

namespace RailRestrictions
{
    /// <summary>Colours of the overlay line; Custom uses the hex value from the text field.</summary>
    public enum OverlayColor
    {
        Green,
        Blue,
        Cyan,
        Yellow,
        Orange,
        Purple,
        Magenta,
        White,
        Grey,
        Custom,
    }

    /// <summary>Where the mod's button is shown.</summary>
    public enum ButtonLocation
    {
        TopLeft,
        UniversalMenu,
    }

    [FileLocation(nameof(RailRestrictions))]
    [SettingsUIGroupOrder(kVersionGroup, kToolGroup, kRoutingGroup, kHowIntroGroup, kHowToolGroup, kHowProblemsGroup, kHowNotesGroup, kChecksGroup, kDisplayGroup, kResetGroup, kTestGroup)]
    [SettingsUITabOrder(kSection, kHowTab, kChecksTab, kDisplayTab, kTestTab)]
    [SettingsUIShowGroupName(kToolGroup, kRoutingGroup, kResetGroup, kHowToolGroup, kHowProblemsGroup, kHowNotesGroup)]
    [SettingsUIKeyboardAction(kToggleToolAction, ActionType.Button, usages: new[] { Usages.kDefaultUsage, Usages.kToolUsage })]
    public class Setting : ModSetting
    {
        public const string kSection = "Main";
        public const string kHowTab = "HowTab";
        public const string kChecksTab = "ChecksTab";
        public const string kDisplayTab = "DisplayTab";
        public const string kTestTab = "TestTab";
        public const string kVersionGroup = "Version";
        public const string kToolGroup = "Tool";
        public const string kRoutingGroup = "Routing";
        public const string kHowIntroGroup = "HowIntro";
        public const string kHowToolGroup = "HowTool";
        public const string kHowProblemsGroup = "HowProblems";
        public const string kHowNotesGroup = "HowNotes";
        public const string kChecksGroup = "Checks";
        public const string kDisplayGroup = "Display";
        public const string kResetGroup = "Reset";
        public const string kTestGroup = "Test";
        public const string kToggleToolAction = "ToggleTrackTool";
        private const string kLinkButtons = "LinkButtons";

        public Setting(IMod mod) : base(mod)
        {
            SetDefaults();
        }

        [SettingsUISection(kSection, kVersionGroup)]
        public string ModVersion => Mod.Version;

        [SettingsUIButton]
        [SettingsUIButtonGroup(kLinkButtons)]
        [SettingsUISection(kSection, kVersionGroup)]
        public bool OpenGitHub { set => UnityEngine.Application.OpenURL(Mod.GitHubUrl); }

        [SettingsUIButton]
        [SettingsUIButtonGroup(kLinkButtons)]
        [SettingsUIHideByCondition(typeof(Setting), nameof(HasNoParadoxModsPage))]
        [SettingsUISection(kSection, kVersionGroup)]
        public bool OpenParadoxMods { set => UnityEngine.Application.OpenURL($"https://mods.paradoxplaza.com/mods/{Mod.ParadoxModsId}/Windows"); }

        /// <summary>No button before the mod has a page.</summary>
        public bool HasNoParadoxModsPage() => Mod.ParadoxModsId.Length == 0;

        [SettingsUIKeyboardBinding(BindingKeyboard.T, kToggleToolAction, shift: true)]
        [SettingsUISection(kSection, kToolGroup)]
        public ProxyBinding ToggleToolBinding { get; set; }

        [SettingsUIButton]
        [SettingsUISection(kSection, kToolGroup)]
        public bool OpenTool { set => Get<RailRestrictionToolSystem>()?.Toggle(); }

        [SettingsUISection(kSection, kToolGroup)]
        public ButtonLocation ButtonLocation { get; set; }

        [SettingsUISection(kSection, kRoutingGroup)]
        public bool BlockOutsideDetours { get; set; }

        // Tab "How it works": one paragraph each, the text is the label (see Localization).

        [SettingsUIMultilineText]
        [SettingsUISection(kHowTab, kHowIntroGroup)]
        public string HowWhat => string.Empty;

        [SettingsUIMultilineText]
        [SettingsUISection(kHowTab, kHowToolGroup)]
        public string HowOpen => string.Empty;

        [SettingsUIMultilineText]
        [SettingsUISection(kHowTab, kHowToolGroup)]
        public string HowTool => string.Empty;

        [SettingsUIMultilineText]
        [SettingsUISection(kHowTab, kHowToolGroup)]
        public string HowProtected => string.Empty;

        [SettingsUIMultilineText]
        [SettingsUISection(kHowTab, kHowToolGroup)]
        public string HowRoutes => string.Empty;

        [SettingsUIMultilineText]
        [SettingsUISection(kHowTab, kHowProblemsGroup)]
        public string HowProblems => string.Empty;

        [SettingsUIMultilineText]
        [SettingsUISection(kHowTab, kHowProblemsGroup)]
        public string HowIcons => string.Empty;

        [SettingsUIMultilineText]
        [SettingsUISection(kHowTab, kHowProblemsGroup)]
        public string HowJump => string.Empty;

        [SettingsUIMultilineText]
        [SettingsUISection(kHowTab, kHowProblemsGroup)]
        public string HowFix => string.Empty;

        [SettingsUIMultilineText]
        [SettingsUISection(kHowTab, kHowNotesGroup)]
        public string HowSave => string.Empty;

        [SettingsUIDropdown(typeof(Setting), nameof(GetFindingItems))]
        [SettingsUIValueVersion(typeof(Setting), nameof(GetFindingsVersion))]
        [SettingsUISection(kChecksTab, kChecksGroup)]
        public int SelectedFinding { get; set; }

        [SettingsUISection(kChecksTab, kChecksGroup)]
        public bool ShowWarningIcons { get; set; }

        [SettingsUISection(kChecksTab, kChecksGroup)]
        [SettingsUIDisableByCondition(typeof(Setting), nameof(ShowWarningIcons), true)]
        public bool ShowInfoIcons { get; set; }

        [SettingsUIButton]
        [SettingsUISection(kChecksTab, kChecksGroup)]
        public bool JumpToFinding { set => Get<RailCheckSystem>()?.JumpTo(SelectedFinding); }

        [SettingsUIButton]
        [SettingsUISection(kChecksTab, kChecksGroup)]
        public bool CheckNow { set => Get<RailCheckSystem>()?.Run(true); }

        public DropdownItem<int>[] GetFindingItems()
        {
            var findings = Get<RailCheckSystem>()?.Findings;
            if (findings == null || findings.Count == 0)
            {
                return new[] { new DropdownItem<int> { value = 0, displayName = LocalizedString.Value(Localization.Get("NO_PROBLEMS_FOUND")) } };
            }

            var items = new DropdownItem<int>[findings.Count];
            for (int i = 0; i < findings.Count; i++)
            {
                items[i] = new DropdownItem<int>
                {
                    value = i,
                    displayName = LocalizedString.Value($"{Localization.Get(findings[i].Warning ? "WARNING" : "INFO")}: {findings[i].Text}"),
                };
            }

            return items;
        }

        public int GetFindingsVersion() => Get<RailCheckSystem>()?.Version ?? 0;

        [SettingsUISection(kDisplayTab, kDisplayGroup)]
        public bool ShowOverlay { get; set; }

        [SettingsUISection(kDisplayTab, kDisplayGroup)]
        public OverlayColor PassengerColor { get; set; }

        [SettingsUITextInput]
        [SettingsUIHideByCondition(typeof(Setting), nameof(PassengerNotCustom))]
        [SettingsUISection(kDisplayTab, kDisplayGroup)]
        public string PassengerCustomColor { get; set; }

        [SettingsUISlider(min = 10, max = 100, step = 5, unit = Unit.kPercentage)]
        [SettingsUISection(kDisplayTab, kDisplayGroup)]
        public int PassengerOpacity { get; set; }

        [SettingsUISection(kDisplayTab, kDisplayGroup)]
        public OverlayColor CargoColor { get; set; }

        [SettingsUITextInput]
        [SettingsUIHideByCondition(typeof(Setting), nameof(CargoNotCustom))]
        [SettingsUISection(kDisplayTab, kDisplayGroup)]
        public string CargoCustomColor { get; set; }

        [SettingsUISlider(min = 10, max = 100, step = 5, unit = Unit.kPercentage)]
        [SettingsUISection(kDisplayTab, kDisplayGroup)]
        public int CargoOpacity { get; set; }

        [SettingsUISlider(min = 1, max = 8, step = 0.5f, unit = Unit.kLength)]
        [SettingsUISection(kDisplayTab, kDisplayGroup)]
        public float LineWidth { get; set; }

        public bool PassengerNotCustom() => PassengerColor != OverlayColor.Custom;

        public bool CargoNotCustom() => CargoColor != OverlayColor.Custom;

        [SettingsUIButton]
        [SettingsUIConfirmation]
        [SettingsUISection(kSection, kResetGroup)]
        public bool ResetAll
        {
            set
            {
                TrackRestrictionSystem system = Get<TrackRestrictionSystem>();
                if (system != null)
                {
                    int count = system.Segments.Count;
                    system.ClearAll();
                    Mod.log.Info($"Reset all: {count} segment(s) back to Both");
                }
            }
        }

        /// <summary>Folder with the game's and the mods' logs (RailRestrictions.log among them).</summary>
        public static string LogFolder => System.IO.Path.Combine(UnityEngine.Application.persistentDataPath, "Logs");

        [SettingsUIButton]
        [SettingsUISection(kTestTab, kTestGroup)]
        public bool OpenLogFolder { set => Open(LogFolder); }

        [SettingsUIButton]
        [SettingsUISection(kTestTab, kTestGroup)]
        public bool OpenLogFile { set => Open(System.IO.Path.Combine(LogFolder, nameof(RailRestrictions) + ".log")); }

        private static void Open(string path)
        {
            try
            {
                System.Diagnostics.Process.Start(path);
            }
            catch (System.Exception ex)
            {
                Mod.log.Error(ex, $"Cannot open {path}");
            }
        }

        [SettingsUIButton]
        [SettingsUISection(kTestTab, kTestGroup)]
        public bool LogStatus { set => Get<StatusSystem>()?.Log("button"); }

        [SettingsUISection(kTestTab, kTestGroup)]
        public bool LogEveryMinute { get; set; }

        public override void SetDefaults()
        {
            ButtonLocation = ButtonLocation.TopLeft;
            BlockOutsideDetours = true;
            ShowWarningIcons = true;
            ShowInfoIcons = true;
            ShowOverlay = true;
            PassengerColor = OverlayColor.Green;
            PassengerCustomColor = "#33D940";
            PassengerOpacity = 75;
            CargoColor = OverlayColor.Blue;
            CargoCustomColor = "#3373FF";
            CargoOpacity = 75;
            LineWidth = 4f;
            LogEveryMinute = false;
        }

        private static T Get<T>() where T : SystemBase =>
            World.DefaultGameObjectInjectionWorld?.GetExistingSystemManaged<T>();
    }
}
