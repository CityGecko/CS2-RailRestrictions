// Rail Restrictions for Cities: Skylines II
// Copyright (C) 2026 CityGecko
// Licensed under the GNU General Public License v3 or later. See LICENSE.

using System.Collections.Generic;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Game.Tools;
using Unity.Entities;
using Unity.Jobs;

namespace RailRestrictions.Systems
{
    /// <summary>
    /// The game's selection tool does not pick networks (only in developer debug mode), so the mod has its
    /// own tool. It only hits train tracks. Hover outlines the whole stretch (junction to junction) in the
    /// colour of its CURRENT setting (0.1.1 showed the next one, which was confusing); left click switches
    /// the stretch Both -> Passenger only -> Cargo only -> Both and the colour changes at once; right click
    /// (or the shortcut again) leaves the tool. Stations and outside connections show red.
    /// </summary>
    public partial class RailRestrictionToolSystem : ToolBaseSystem
    {
        public const string ToolId = "RailRestrictionTool";

        private TrackRestrictionSystem m_Restrictions;
        private readonly List<Entity> m_Hover = new List<Entity>();

        public override string toolID => ToolId;

        /// <summary>Stretch under the cursor and how it is drawn (read by RailOverlaySystem).</summary>
        public IReadOnlyList<Entity> HoverStretch => m_Hover;
        public bool HoverProtected { get; private set; }
        public RailAccess HoverCurrent { get; private set; }

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Restrictions = World.GetOrCreateSystemManaged<TrackRestrictionSystem>();
        }

        public override PrefabBase GetPrefab() => null;

        public override bool TrySetPrefab(PrefabBase prefab) => false;

        public override void InitializeRaycast()
        {
            base.InitializeRaycast();
            m_ToolRaycastSystem.typeMask = TypeMask.Net;
            m_ToolRaycastSystem.netLayerMask = Layer.TrainTrack;
            m_ToolRaycastSystem.collisionMask = CollisionMask.OnGround | CollisionMask.Overground;
        }

        protected override void OnStartRunning()
        {
            base.OnStartRunning();
            applyAction.shouldBeEnabled = true;
            cancelAction.shouldBeEnabled = true;
            m_Hover.Clear();
            Mod.log.Info("Track tool on");
        }

        protected override void OnStopRunning()
        {
            m_Hover.Clear();
            base.OnStopRunning();
            Mod.log.Info("Track tool off");
        }

        public bool IsActive => m_ToolSystem.activeTool == this;

        /// <summary>Shortcut / options button: switch the tool on or off.</summary>
        public void Toggle()
        {
            m_ToolSystem.activeTool = m_ToolSystem.activeTool == this ? (ToolBaseSystem)m_DefaultToolSystem : this;
        }

        protected override JobHandle OnUpdate(JobHandle inputDeps)
        {
            if (cancelAction.WasPressedThisFrame())
            {
                m_ToolSystem.activeTool = m_DefaultToolSystem;
                return inputDeps;
            }

            m_Hover.Clear();
            HoverProtected = false;
            // Some roads carry the train track layer without a train lane (Karl 13.12.): ignore them.
            if (!GetRaycastResult(out Entity hit, out RaycastHit _) || !EntityManager.HasComponent<Edge>(hit)
                || !m_Restrictions.HasTrainTrack(hit))
            {
                return inputDeps;
            }

            if (m_Restrictions.IsProtected(hit))
            {
                HoverProtected = true;
                m_Hover.Add(hit);
                return inputDeps;
            }

            List<Entity> stretch = m_Restrictions.CollectStretch(hit);
            m_Hover.AddRange(stretch);

            RailAccess current = m_Restrictions.Segments.TryGetValue(hit, out RailAccess set) ? set : RailAccess.Both;
            if (applyAction.WasPressedThisFrame())
            {
                current = Next(current);
                Mod.log.Info($"Track tool click: {m_Restrictions.SetAccess(hit, current)}");
            }

            HoverCurrent = current;

            return inputDeps;
        }

        private static RailAccess Next(RailAccess current)
        {
            switch (current)
            {
                case RailAccess.Both: return RailAccess.PassengerOnly;
                case RailAccess.PassengerOnly: return RailAccess.CargoOnly;
                default: return RailAccess.Both;
            }
        }
    }
}
