// Rail Restrictions for Cities: Skylines II
// Copyright (C) 2026 CityGecko
// Licensed under the GNU General Public License v3 or later. See LICENSE.

using System;
using Colossal.UI.Binding;
using Game;
using Game.UI;
using Unity.Entities;
using UnityEngine;

namespace RailRestrictions.Systems
{
    /// <summary>
    /// Bindings for the mod window (UI module in /UI, group "railRestrictions"): open/close, track tool,
    /// list of check findings with jump-to, overlay colours. The window replaces the options for daily use;
    /// the options keep all settings.
    /// </summary>
    public partial class RailUISystem : UISystemBase
    {
        public const string kGroup = "railRestrictions";

        private RailCheckSystem m_Checks;
        private TrackRestrictionSystem m_Restrictions;
        private RailRestrictionToolSystem m_Tool;

        private ValueBinding<bool> m_PanelOpen;
        private ValueBinding<bool> m_ToolActive;
        private ValueBinding<int> m_RestrictedCount;
        private RawValueBinding m_Findings;
        private RawValueBinding m_Colors;
        private ValueBinding<string> m_Highlight;
        private ValueBinding<int> m_ButtonLocation;
        private RailIconSystem m_Icons;
        private Game.Tools.ToolSystem m_ToolSystem;
        private int m_HighlightTick;

        private int m_FindingsVersion = -1;
        private string m_ColorsKey;

        public override GameMode gameMode => GameMode.Game;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Checks = World.GetOrCreateSystemManaged<RailCheckSystem>();
            m_Restrictions = World.GetOrCreateSystemManaged<TrackRestrictionSystem>();
            m_Tool = World.GetOrCreateSystemManaged<RailRestrictionToolSystem>();
            m_Icons = World.GetOrCreateSystemManaged<RailIconSystem>();
            m_ToolSystem = World.GetOrCreateSystemManaged<Game.Tools.ToolSystem>();

            AddBinding(m_PanelOpen = new ValueBinding<bool>(kGroup, "panelOpen", false));
            AddBinding(m_ToolActive = new ValueBinding<bool>(kGroup, "toolActive", false));
            AddBinding(m_RestrictedCount = new ValueBinding<int>(kGroup, "restrictedCount", 0));
            AddBinding(m_Findings = new RawValueBinding(kGroup, "findings", WriteFindings));
            AddBinding(m_Colors = new RawValueBinding(kGroup, "colors", WriteColors));
            AddBinding(m_Highlight = new ValueBinding<string>(kGroup, "highlight", string.Empty));
            AddBinding(m_ButtonLocation = new ValueBinding<int>(kGroup, "buttonLocation", (int)(Mod.Settings?.ButtonLocation ?? ButtonLocation.TopLeft)));

            AddBinding(new TriggerBinding(kGroup, "togglePanel", () => m_PanelOpen.Update(!m_PanelOpen.value)));
            AddBinding(new TriggerBinding(kGroup, "toggleTool", () => m_Tool.Toggle()));
            AddBinding(new TriggerBinding(kGroup, "checkNow", () => m_Checks.Run(true)));
            AddBinding(new TriggerBinding<int>(kGroup, "jumpTo", index => m_Checks.JumpTo(index)));
            AddBinding(new TriggerBinding<string, string>(kGroup, "setColor", SetColor));
            AddBinding(new TriggerBinding<string, int>(kGroup, "setOpacity", SetOpacity));
            AddBinding(new TriggerBinding<int>(kGroup, "setLineWidth", tenths => Change(s => s.LineWidth = Mathf.Clamp(tenths, 10, 80) / 10f)));
            AddBinding(new TriggerBinding<bool>(kGroup, "setShowOverlay", value => Change(s => s.ShowOverlay = value)));
        }

        /// <summary>
        /// Shortcut (Karl 13.12.): opens the window and switches the track tool on; pressed again, closes
        /// both. The window button only opens or closes the window.
        /// </summary>
        public void ToggleWindowAndTool()
        {
            bool open = !m_PanelOpen.value;
            m_PanelOpen.Update(open);
            if (open != m_Tool.IsActive)
            {
                m_Tool.Toggle();
            }
        }

        protected override void OnUpdate()
        {
            CheckIconClick();
            m_ToolActive.Update(m_Tool.IsActive);
            m_RestrictedCount.Update(m_Restrictions.Segments.Count);
            m_ButtonLocation.Update((int)(Mod.Settings?.ButtonLocation ?? ButtonLocation.TopLeft));
            if (m_Checks.Version != m_FindingsVersion)
            {
                m_FindingsVersion = m_Checks.Version;
                m_Findings.Update();
            }

            string key = ColorsKey();
            if (key != m_ColorsKey)
            {
                m_ColorsKey = key;
                m_Colors.Update();
            }
        }

        /// <summary>
        /// A click on one of our map icons (Karl 14.12.): the game selects the icon's owner. Opens the window
        /// with the problem list and marks the finding; the selection is cleared (nothing else to show).
        /// </summary>
        private void CheckIconClick()
        {
            Entity selected = m_ToolSystem.selected;
            if (selected == Entity.Null || !EntityManager.Exists(selected) || !EntityManager.HasComponent<RailIconOwner>(selected))
            {
                return;
            }

            m_ToolSystem.selected = Entity.Null;
            if (!m_Icons.TryGetFindingKey(selected, out string key))
            {
                return;
            }

            var findings = m_Checks.Findings;
            for (int i = 0; i < findings.Count; i++)
            {
                if (findings[i].Key == key)
                {
                    m_PanelOpen.Update(true);
                    m_Highlight.Update($"{i}:{++m_HighlightTick}");
                    return;
                }
            }
        }

        private void WriteFindings(IJsonWriter writer)
        {
            var findings = m_Checks.Findings;
            writer.ArrayBegin(findings.Count);
            for (int i = 0; i < findings.Count; i++)
            {
                writer.TypeBegin("railRestrictions.Finding");
                writer.PropertyName("index");
                writer.Write(i);
                writer.PropertyName("text");
                writer.Write(findings[i].Text);
                writer.PropertyName("warning");
                writer.Write(findings[i].Warning);
                writer.PropertyName("places");
                writer.Write(findings[i].Places.Count);
                writer.PropertyName("next");
                writer.Write(findings[i].Next);
                writer.TypeEnd();
            }

            writer.ArrayEnd();
        }

        private static string ColorsKey()
        {
            Setting s = Mod.Settings;
            return s == null ? string.Empty
                : $"{s.PassengerColor}|{s.PassengerCustomColor}|{s.PassengerOpacity}|{s.CargoColor}|{s.CargoCustomColor}|{s.CargoOpacity}|{s.LineWidth}|{s.ShowOverlay}";
        }

        private void WriteColors(IJsonWriter writer)
        {
            Setting s = Mod.Settings;
            writer.TypeBegin("railRestrictions.Colors");
            writer.PropertyName("passenger");
            WriteKind(writer, s == null ? OverlayColor.Green : s.PassengerColor, s?.PassengerCustomColor, s?.PassengerOpacity ?? 75, RailOverlaySystem.DefaultPassenger);
            writer.PropertyName("cargo");
            WriteKind(writer, s == null ? OverlayColor.Blue : s.CargoColor, s?.CargoCustomColor, s?.CargoOpacity ?? 75, RailOverlaySystem.DefaultCargo);
            writer.PropertyName("lineWidth");
            writer.Write(Mathf.RoundToInt((s?.LineWidth ?? 4f) * 10f));
            writer.PropertyName("showOverlay");
            writer.Write(s?.ShowOverlay ?? true);
            writer.PropertyName("presets");
            var presets = (OverlayColor[])Enum.GetValues(typeof(OverlayColor));
            writer.ArrayBegin(presets.Length - 1);
            foreach (OverlayColor preset in presets)
            {
                if (preset == OverlayColor.Custom)
                {
                    continue;
                }

                writer.Write("#" + ColorUtility.ToHtmlStringRGB(RailOverlaySystem.Resolve(preset, null, Color.white)));
            }

            writer.ArrayEnd();
            writer.TypeEnd();
        }

        private static void WriteKind(IJsonWriter writer, OverlayColor choice, string custom, int opacity, Color fallback)
        {
            writer.TypeBegin("railRestrictions.KindColor");
            writer.PropertyName("hex");
            writer.Write("#" + ColorUtility.ToHtmlStringRGB(RailOverlaySystem.Resolve(choice, custom, fallback)));
            writer.PropertyName("opacity");
            writer.Write(opacity);
            writer.TypeEnd();
        }

        /// <summary>A colour from the window: a preset hex selects the preset, any other hex is Custom.</summary>
        private void SetColor(string kind, string hex)
        {
            hex = (hex ?? string.Empty).Trim();
            if (!hex.StartsWith("#"))
            {
                hex = "#" + hex;
            }

            if (!ColorUtility.TryParseHtmlString(hex, out Color parsed))
            {
                return;
            }

            string normal = "#" + ColorUtility.ToHtmlStringRGB(parsed);
            OverlayColor choice = OverlayColor.Custom;
            foreach (OverlayColor preset in (OverlayColor[])Enum.GetValues(typeof(OverlayColor)))
            {
                if (preset != OverlayColor.Custom && "#" + ColorUtility.ToHtmlStringRGB(RailOverlaySystem.Resolve(preset, null, Color.white)) == normal)
                {
                    choice = preset;
                }
            }

            Change(s =>
            {
                if (kind == "cargo")
                {
                    s.CargoColor = choice;
                    s.CargoCustomColor = normal;
                }
                else
                {
                    s.PassengerColor = choice;
                    s.PassengerCustomColor = normal;
                }
            });
        }

        private void SetOpacity(string kind, int percent)
        {
            percent = Mathf.Clamp(percent, 10, 100);
            Change(s =>
            {
                if (kind == "cargo")
                {
                    s.CargoOpacity = percent;
                }
                else
                {
                    s.PassengerOpacity = percent;
                }
            });
        }

        private static void Change(Action<Setting> change)
        {
            if (Mod.Settings == null)
            {
                return;
            }

            change(Mod.Settings);
            Mod.Settings.ApplyAndSave();
        }
    }
}
