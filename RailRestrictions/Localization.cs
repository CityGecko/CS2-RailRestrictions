// Rail Restrictions for Cities: Skylines II
// Copyright (C) 2026 CityGecko
// Licensed under the GNU General Public License v3 or later. See LICENSE.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Colossal;
using Colossal.Localization;
using Game.SceneFlow;

namespace RailRestrictions
{
    /// <summary>
    /// Texts come from Translations\*.csv next to the mod DLL, same format as No Big Truck evo (shared
    /// Crowdin project): "KEY","text"[,"context"] per line, en-EN.csv is the English source, the other files
    /// are named by Crowdin locale (de-DE.csv, zh-CN.csv). Each file is registered for the matching game
    /// language; missing texts fall back to English (en-US). Every text is also registered as
    /// "RailRestrictions.KEY" for the mod window and the check messages.
    /// </summary>
    public static class Localization
    {
        private const string SourceFile = "en-EN.csv";
        private const string GameFallback = "en-US";

        private static readonly List<(string locale, IDictionarySource source)> s_Registered = new List<(string, IDictionarySource)>();
        private static Dictionary<string, string> s_KeyToLocaleId;
        private static string s_Folder;

        /// <summary>Prefix of the IDs every CSV text is also registered under (mod window, check messages).</summary>
        public const string Prefix = "RailRestrictions.";

        /// <summary>CSV key -> locale ID of the options page entry. "KEY#x" uses the text of KEY.</summary>
        private static Dictionary<string, string> BuildKeyMap(Setting s)
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["TAB_MAIN"] = s.GetOptionTabLocaleID(Setting.kSection),
                ["OPTIONS_VERSION"] = s.GetOptionLabelLocaleID(nameof(Setting.ModVersion)),
                ["OPTIONS_VERSION_DESC"] = s.GetOptionDescLocaleID(nameof(Setting.ModVersion)),
                ["OPTION_GITHUB"] = s.GetOptionLabelLocaleID(nameof(Setting.OpenGitHub)),
                ["OPTION_GITHUB_DESC"] = s.GetOptionDescLocaleID(nameof(Setting.OpenGitHub)),
                ["OPTION_PARADOX_MODS"] = s.GetOptionLabelLocaleID(nameof(Setting.OpenParadoxMods)),
                ["OPTION_PARADOX_MODS_DESC"] = s.GetOptionDescLocaleID(nameof(Setting.OpenParadoxMods)),
                ["GROUP_TOOL"] = s.GetOptionGroupLocaleID(Setting.kToolGroup),
                ["GROUP_ROUTING"] = s.GetOptionGroupLocaleID(Setting.kRoutingGroup),
                ["GROUP_CHECKS"] = s.GetOptionGroupLocaleID(Setting.kChecksGroup),
                ["GROUP_DISPLAY"] = s.GetOptionGroupLocaleID(Setting.kDisplayGroup),
                ["GROUP_RESET"] = s.GetOptionGroupLocaleID(Setting.kResetGroup),
                ["GROUP_TEST"] = s.GetOptionGroupLocaleID(Setting.kTestGroup),
                ["GROUP_CHECKS#tab"] = s.GetOptionTabLocaleID(Setting.kChecksTab),
                ["UI_DISPLAY_COLORS#tab"] = s.GetOptionTabLocaleID(Setting.kDisplayTab),
                ["GROUP_TEST#tab"] = s.GetOptionTabLocaleID(Setting.kTestTab),
                ["HOW_TAB"] = s.GetOptionTabLocaleID(Setting.kHowTab),
                ["HELP_TOOL_TITLE#how"] = s.GetOptionGroupLocaleID(Setting.kHowToolGroup),
                ["HELP_PROBLEMS_TITLE#how"] = s.GetOptionGroupLocaleID(Setting.kHowProblemsGroup),
                ["HOW_NOTES_TITLE"] = s.GetOptionGroupLocaleID(Setting.kHowNotesGroup),
                ["HOW_WHAT"] = s.GetOptionLabelLocaleID(nameof(Setting.HowWhat)),
                ["HOW_OPEN"] = s.GetOptionLabelLocaleID(nameof(Setting.HowOpen)),
                ["HELP_TOOL#how"] = s.GetOptionLabelLocaleID(nameof(Setting.HowTool)),
                ["HOW_PROTECTED"] = s.GetOptionLabelLocaleID(nameof(Setting.HowProtected)),
                ["HOW_ROUTES"] = s.GetOptionLabelLocaleID(nameof(Setting.HowRoutes)),
                ["HELP_PROBLEMS#how"] = s.GetOptionLabelLocaleID(nameof(Setting.HowProblems)),
                ["HOW_ICONS"] = s.GetOptionLabelLocaleID(nameof(Setting.HowIcons)),
                ["HELP_JUMP#how"] = s.GetOptionLabelLocaleID(nameof(Setting.HowJump)),
                ["HELP_FIX#how"] = s.GetOptionLabelLocaleID(nameof(Setting.HowFix)),
                ["HOW_SAVE"] = s.GetOptionLabelLocaleID(nameof(Setting.HowSave)),
                ["BLOCK_DETOURS"] = s.GetOptionLabelLocaleID(nameof(Setting.BlockOutsideDetours)),
                ["BLOCK_DETOURS_DESC"] = s.GetOptionDescLocaleID(nameof(Setting.BlockOutsideDetours)),
                ["FINDINGS"] = s.GetOptionLabelLocaleID(nameof(Setting.SelectedFinding)),
                ["FINDINGS_DESC"] = s.GetOptionDescLocaleID(nameof(Setting.SelectedFinding)),
                ["SHOW_ICONS"] = s.GetOptionLabelLocaleID(nameof(Setting.ShowWarningIcons)),
                ["SHOW_ICONS_DESC"] = s.GetOptionDescLocaleID(nameof(Setting.ShowWarningIcons)),
                ["SHOW_INFO_ICONS"] = s.GetOptionLabelLocaleID(nameof(Setting.ShowInfoIcons)),
                ["SHOW_INFO_ICONS_DESC"] = s.GetOptionDescLocaleID(nameof(Setting.ShowInfoIcons)),
                ["ICON_TITLE"] = $"Notifications.TITLE[{Systems.RailIconSystem.PrefabName}]",
                ["ICON_DESC"] = $"Notifications.DESCRIPTION[{Systems.RailIconSystem.PrefabName}]",
                ["ICON_INFO_TITLE"] = $"Notifications.TITLE[{Systems.RailIconSystem.InfoPrefabName}]",
                ["ICON_INFO_DESC"] = $"Notifications.DESCRIPTION[{Systems.RailIconSystem.InfoPrefabName}]",
                ["JUMP_TO#option"] = s.GetOptionLabelLocaleID(nameof(Setting.JumpToFinding)),
                ["JUMP_TO_FINDING_DESC"] = s.GetOptionDescLocaleID(nameof(Setting.JumpToFinding)),
                ["CHECK_NOW#option"] = s.GetOptionLabelLocaleID(nameof(Setting.CheckNow)),
                ["CHECK_NOW_DESC"] = s.GetOptionDescLocaleID(nameof(Setting.CheckNow)),
                ["TOGGLE_BINDING"] = s.GetOptionLabelLocaleID(nameof(Setting.ToggleToolBinding)),
                ["TOGGLE_BINDING_DESC"] = s.GetOptionDescLocaleID(nameof(Setting.ToggleToolBinding)),
                ["TOGGLE_BINDING#key"] = s.GetBindingKeyLocaleID(Setting.kToggleToolAction),
                ["OPEN_TOOL"] = s.GetOptionLabelLocaleID(nameof(Setting.OpenTool)),
                ["OPEN_TOOL_DESC"] = s.GetOptionDescLocaleID(nameof(Setting.OpenTool)),
                ["BUTTON_LOCATION"] = s.GetOptionLabelLocaleID(nameof(Setting.ButtonLocation)),
                ["BUTTON_LOCATION_DESC"] = s.GetOptionDescLocaleID(nameof(Setting.ButtonLocation)),
                ["BUTTON_LOCATION_TOPLEFT"] = s.GetEnumValueLocaleID(ButtonLocation.TopLeft),
                ["BUTTON_LOCATION_UNIVERSAL"] = s.GetEnumValueLocaleID(ButtonLocation.UniversalMenu),
                ["SHOW_OVERLAY"] = s.GetOptionLabelLocaleID(nameof(Setting.ShowOverlay)),
                ["SHOW_OVERLAY_DESC"] = s.GetOptionDescLocaleID(nameof(Setting.ShowOverlay)),
                ["PASSENGER_COLOR"] = s.GetOptionLabelLocaleID(nameof(Setting.PassengerColor)),
                ["PASSENGER_COLOR_DESC"] = s.GetOptionDescLocaleID(nameof(Setting.PassengerColor)),
                ["PASSENGER_CUSTOM"] = s.GetOptionLabelLocaleID(nameof(Setting.PassengerCustomColor)),
                ["CUSTOM_COLOR_DESC_PASSENGER"] = s.GetOptionDescLocaleID(nameof(Setting.PassengerCustomColor)),
                ["PASSENGER_OPACITY"] = s.GetOptionLabelLocaleID(nameof(Setting.PassengerOpacity)),
                ["OPACITY_DESC#passenger"] = s.GetOptionDescLocaleID(nameof(Setting.PassengerOpacity)),
                ["CARGO_COLOR"] = s.GetOptionLabelLocaleID(nameof(Setting.CargoColor)),
                ["CARGO_COLOR_DESC"] = s.GetOptionDescLocaleID(nameof(Setting.CargoColor)),
                ["CARGO_CUSTOM"] = s.GetOptionLabelLocaleID(nameof(Setting.CargoCustomColor)),
                ["CUSTOM_COLOR_DESC_CARGO"] = s.GetOptionDescLocaleID(nameof(Setting.CargoCustomColor)),
                ["CARGO_OPACITY"] = s.GetOptionLabelLocaleID(nameof(Setting.CargoOpacity)),
                ["OPACITY_DESC#cargo"] = s.GetOptionDescLocaleID(nameof(Setting.CargoOpacity)),
                ["LINE_WIDTH"] = s.GetOptionLabelLocaleID(nameof(Setting.LineWidth)),
                ["LINE_WIDTH_DESC"] = s.GetOptionDescLocaleID(nameof(Setting.LineWidth)),
                ["RESET_ALL"] = s.GetOptionLabelLocaleID(nameof(Setting.ResetAll)),
                ["RESET_ALL_DESC"] = s.GetOptionDescLocaleID(nameof(Setting.ResetAll)),
                ["RESET_ALL_WARNING"] = s.GetOptionWarningLocaleID(nameof(Setting.ResetAll)),
                ["OPEN_LOG_FOLDER"] = s.GetOptionLabelLocaleID(nameof(Setting.OpenLogFolder)),
                ["OPEN_LOG_FOLDER_DESC"] = s.GetOptionDescLocaleID(nameof(Setting.OpenLogFolder)),
                ["OPEN_LOG_FILE"] = s.GetOptionLabelLocaleID(nameof(Setting.OpenLogFile)),
                ["OPEN_LOG_FILE_DESC"] = s.GetOptionDescLocaleID(nameof(Setting.OpenLogFile)),
                ["LOG_STATUS"] = s.GetOptionLabelLocaleID(nameof(Setting.LogStatus)),
                ["LOG_STATUS_DESC"] = s.GetOptionDescLocaleID(nameof(Setting.LogStatus)),
                ["LOG_EVERY_MINUTE"] = s.GetOptionLabelLocaleID(nameof(Setting.LogEveryMinute)),
                ["LOG_EVERY_MINUTE_DESC"] = s.GetOptionDescLocaleID(nameof(Setting.LogEveryMinute)),
            };

            foreach (OverlayColor color in (OverlayColor[])Enum.GetValues(typeof(OverlayColor)))
            {
                map["COLOR_" + color.ToString().ToUpperInvariant()] = s.GetEnumValueLocaleID(color);
            }

            return map;
        }

        private static Dictionary<string, string> s_English = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>Text in the game's language (falls back to English, then to the key).</summary>
        public static string Get(string key)
        {
            var dictionary = GameManager.instance?.localizationManager?.activeDictionary;
            if (dictionary != null && dictionary.TryGetValue(Prefix + key, out string text) && !string.IsNullOrEmpty(text))
            {
                return text;
            }

            return English(key);
        }

        /// <summary>English text (log).</summary>
        public static string English(string key) => s_English.TryGetValue(key, out string text) ? text : key;

        public static void Register(string modFolder, Setting setting)
        {
            s_Folder = Path.Combine(modFolder, "Translations");
            s_KeyToLocaleId = BuildKeyMap(setting);
            s_KeyToLocaleId["@MOD_NAME"] = setting.GetSettingsLocaleID();
            s_KeyToLocaleId["@MAP_NAME"] = setting.GetBindingMapLocaleID();

            LocalizationManager manager = GameManager.instance.localizationManager;
            RegisterAll(manager);
            manager.onSupportedLocalesChanged += OnLocalesChanged;
        }

        public static void Unregister()
        {
            LocalizationManager manager = GameManager.instance?.localizationManager;
            if (manager == null)
            {
                return;
            }

            manager.onSupportedLocalesChanged -= OnLocalesChanged;
            foreach (var (locale, source) in s_Registered)
            {
                manager.RemoveSource(locale, source);
            }

            s_Registered.Clear();
        }

        private static void OnLocalesChanged() => RegisterAll(GameManager.instance.localizationManager);

        private static void RegisterAll(LocalizationManager manager)
        {
            try
            {
                Dictionary<string, string> files = Directory.Exists(s_Folder)
                    ? Directory.GetFiles(s_Folder, "*.csv").ToDictionary(f => Path.GetFileNameWithoutExtension(f), f => f, StringComparer.OrdinalIgnoreCase)
                    : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

                if (!files.TryGetValue(Path.GetFileNameWithoutExtension(SourceFile), out string english))
                {
                    Mod.log.Warn($"Translations: {SourceFile} not found in {s_Folder} - texts missing");
                    return;
                }

                var table = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (List<string> row in ReadCsv(File.ReadAllText(english, Encoding.UTF8)))
                {
                    if (row.Count >= 2)
                    {
                        table[row[0]] = row[1];
                    }
                }

                s_English = table;

                var used = new List<string>();
                foreach (string locale in manager.GetSupportedLocales())
                {
                    if (s_Registered.Any(r => r.locale == locale))
                    {
                        continue;
                    }

                    string file = locale == GameFallback ? english : FindFile(locale, files);
                    if (file == null)
                    {
                        continue;
                    }

                    var source = new CsvSource(file, s_KeyToLocaleId);
                    manager.AddSource(locale, source);
                    s_Registered.Add((locale, source));
                    used.Add($"{locale}<-{Path.GetFileName(file)}");
                }

                if (used.Count > 0)
                {
                    Mod.log.Info("Translations: " + string.Join(", ", used));
                }
            }
            catch (Exception ex)
            {
                Mod.log.Error(ex, "Translations could not be registered");
            }
        }

        /// <summary>Game locale (en-US, de-DE, zh-HANS ...) -> Crowdin file (en-EN, de-DE, zh-CN ...).</summary>
        private static string FindFile(string gameLocale, Dictionary<string, string> files)
        {
            if (files.TryGetValue(gameLocale, out string exact))
            {
                return exact;
            }

            string lower = gameLocale.ToLowerInvariant();
            if (lower.StartsWith("zh-hans", StringComparison.Ordinal) && files.TryGetValue("zh-CN", out string hans)) return hans;
            if (lower.StartsWith("zh-hant", StringComparison.Ordinal) && files.TryGetValue("zh-TW", out string hant)) return hant;

            // Same language, other country (pt-BR <- pt-PT). English variants use the source via fallback.
            string language = lower.Split('-')[0];
            if (language == "en" || language == "zh")
            {
                return null;
            }

            return files.Where(f => f.Key.ToLowerInvariant().Split('-')[0] == language).Select(f => f.Value).FirstOrDefault();
        }

        private sealed class CsvSource : IDictionarySource
        {
            private readonly string m_File;
            private readonly Dictionary<string, string> m_KeyMap;

            public CsvSource(string file, Dictionary<string, string> keyMap)
            {
                m_File = file;
                m_KeyMap = keyMap;
            }

            public IEnumerable<KeyValuePair<string, string>> ReadEntries(IList<IDictionaryEntryError> errors, Dictionary<string, int> indexCounts)
            {
                var entries = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    { m_KeyMap["@MOD_NAME"], Mod.ModName },
                    { m_KeyMap["@MAP_NAME"], Mod.ModName },
                };

                try
                {
                    foreach (List<string> row in ReadCsv(File.ReadAllText(m_File, Encoding.UTF8)))
                    {
                        if (row.Count < 2 || string.IsNullOrEmpty(row[1]))
                        {
                            continue;
                        }

                        entries[Prefix + row[0]] = row[1];

                        // A map key "KEY#variant" uses the text of KEY (one text for several entries).
                        foreach (KeyValuePair<string, string> map in m_KeyMap)
                        {
                            int hash = map.Key.IndexOf('#');
                            string csvKey = hash < 0 ? map.Key : map.Key.Substring(0, hash);
                            if (csvKey == row[0])
                            {
                                entries[map.Value] = row[1];
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Mod.log.Error(ex, $"Translations: cannot read {m_File}");
                }

                return entries;
            }

            public void Unload()
            {
            }

            public override string ToString() => $"RailRestrictions {Path.GetFileName(m_File)}";
        }

        /// <summary>Minimal CSV reader: quoted fields, "" inside quotes, commas and line breaks in quotes.</summary>
        private static IEnumerable<List<string>> ReadCsv(string text)
        {
            var row = new List<string>();
            var field = new StringBuilder();
            bool quoted = false;
            int i = text.Length > 0 && text[0] == '﻿' ? 1 : 0;
            for (; i < text.Length; i++)
            {
                char c = text[i];
                if (quoted)
                {
                    if (c == '"')
                    {
                        if (i + 1 < text.Length && text[i + 1] == '"')
                        {
                            field.Append('"');
                            i++;
                        }
                        else
                        {
                            quoted = false;
                        }
                    }
                    else if (c != '\r')
                    {
                        // Line breaks inside quotes are kept as \n; a \r from a CRLF checkout is dropped.
                        field.Append(c);
                    }
                }
                else if (c == '"')
                {
                    quoted = true;
                }
                else if (c == ',')
                {
                    row.Add(field.ToString());
                    field.Clear();
                }
                else if (c == '\n' || c == '\r')
                {
                    if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                    {
                        i++;
                    }

                    row.Add(field.ToString());
                    field.Clear();
                    if (row.Count > 1 || row[0].Length > 0)
                    {
                        yield return row;
                    }

                    row = new List<string>();
                }
                else
                {
                    field.Append(c);
                }
            }

            if (field.Length > 0 || row.Count > 0)
            {
                row.Add(field.ToString());
                yield return row;
            }
        }
    }
}
