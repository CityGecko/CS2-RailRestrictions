// Rail Restrictions for Cities: Skylines II
// Copyright (C) 2026 CityGecko
// Licensed under the GNU General Public License v3 or later. See LICENSE.

using Colossal.IO.AssetDatabase;
using Colossal.Logging;
using Game;
using Game.Modding;
using Game.Input;
using Game.SceneFlow;
using Unity.Entities;
using UnityEngine.InputSystem;

namespace RailRestrictions
{
    public class Mod : IMod
    {
        public const string ModName = "Rail Restrictions";

        public const string GitHubUrl = "https://github.com/CityGecko/CS2-RailRestrictions";

        /// <summary>Number of the mod's page on Paradox Mods (also ModId in PublishConfiguration.xml). Empty until the first release.</summary>
        public static readonly string ParadoxModsId = string.Empty;

        /// <summary>Like 0.3.0, set in the project file.</summary>
        public static string Version => typeof(Mod).Assembly.GetName().Version.ToString(3);

        public static ILog log = LogManager.GetLogger(nameof(RailRestrictions)).SetShowsErrorsInUI(false);

        public static Setting Settings { get; private set; }

        private ProxyAction m_ToggleTool;

        public void OnLoad(UpdateSystem updateSystem)
        {
            log.Info($"{ModName} {Version} loading");

            string modFolder = null;
            if (GameManager.instance.modManager.TryGetExecutableAsset(this, out var asset))
            {
                modFolder = System.IO.Path.GetDirectoryName(asset.path);
            }

            Settings = new Setting(this);
            Settings.RegisterInOptionsUI();
            if (modFolder != null)
            {
                Localization.Register(modFolder, Settings);
            }
            else
            {
                log.Warn("Mod folder not found - no texts");
            }
            AssetDatabase.global.LoadSettings(nameof(RailRestrictions), Settings, new Setting(this));

            // Shortcut for the mod window plus track tool (default Shift+T, can be changed in the options).
            Settings.RegisterKeyBindings();
            m_ToggleTool = Settings.GetAction(Setting.kToggleToolAction);
            m_ToggleTool.shouldBeEnabled = true;
            m_ToggleTool.onInteraction += OnToggleTool;

            // The mod's own track tool (the game's selection does not pick networks).
            updateSystem.UpdateAt<Systems.RailRestrictionToolSystem>(SystemUpdatePhase.ToolUpdate);

            // Track edges: after the game has written them (LanesModifiedSystem), before train lines
            // recalculate their route (RoutePathSystem), so the line already sees the change.
            updateSystem.UpdateBefore<Systems.TrackRestrictionSystem, Game.Routes.RoutePathSystem>(SystemUpdatePhase.ModificationEnd);
            // After the game wrote the lane edges (also when the graph is built on load), so our update wins.
            updateSystem.UpdateAfter<Systems.TrackRestrictionSystem, Game.Pathfind.LanesModifiedSystem>(SystemUpdatePhase.ModificationEnd);
            // Path requests: tell the pathfinder the kind of train before the queue starts the request.
            // After PathfindSetupSystem (its new actions are started by PathfindQueueSystem at the start of
            // the next frame) and after the simulation (direct queue entries made there).
            updateSystem.UpdateAfter<Systems.TrainPathTagSystem, Game.Simulation.PathfindSetupSystem>(SystemUpdatePhase.MainLoop);
            updateSystem.UpdateAfter<Systems.TrainPathTagSystem, Game.Simulation.SimulationSystem>(SystemUpdatePhase.LateUpdate);
            updateSystem.UpdateAfter<Systems.PathGuardSystem, Game.Simulation.SimulationSystem>(SystemUpdatePhase.LateUpdate);
            // Coloured lines over restricted tracks.
            updateSystem.UpdateBefore<Systems.RailOverlaySystem, Game.Rendering.OverlayRenderSystem>(SystemUpdatePhase.Rendering);
            // Status in the log (button, or once a minute if switched on).
            updateSystem.UpdateAt<Systems.StatusSystem>(SystemUpdatePhase.MainLoop);
            updateSystem.UpdateAt<Systems.RailCheckSystem>(SystemUpdatePhase.MainLoop);
            // Warning icons on the map; taken off right before saving so they never end up in a save.
            updateSystem.UpdateAfter<Systems.RailIconSystem, Systems.RailCheckSystem>(SystemUpdatePhase.MainLoop);
            updateSystem.UpdateBefore<Systems.RailIconPrefabSystem, Game.Prefabs.PrefabSystem>(SystemUpdatePhase.MainLoop);
            updateSystem.UpdateBefore<Systems.RailIconSaveSystem, Game.Serialization.BeginPrefabSerializationSystem>(SystemUpdatePhase.Serialize);
            updateSystem.UpdateAt<Systems.RailUISystem>(SystemUpdatePhase.UIUpdate);
        }

        private static void OnToggleTool(ProxyAction action, InputActionPhase phase)
        {
            if (phase == InputActionPhase.Performed && GameManager.instance.gameMode.IsGame())
            {
                World.DefaultGameObjectInjectionWorld?
                    .GetExistingSystemManaged<Systems.RailUISystem>()?
                    .ToggleWindowAndTool();
            }
        }

        public void OnDispose()
        {
            log.Info(nameof(OnDispose));
            if (m_ToggleTool != null)
            {
                m_ToggleTool.onInteraction -= OnToggleTool;
                m_ToggleTool.shouldBeEnabled = false;
                m_ToggleTool = null;
            }

            Localization.Unregister();

            if (Settings != null)
            {
                Settings.UnregisterInOptionsUI();
                Settings = null;
            }
        }
    }
}
