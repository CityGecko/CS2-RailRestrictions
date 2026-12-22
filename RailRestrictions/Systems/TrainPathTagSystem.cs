// Rail Restrictions for Cities: Skylines II
// Copyright (C) 2026 CityGecko
// Licensed under the GNU General Public License v3 or later. See LICENSE.

using System.Collections;
using System.Reflection;
using Colossal.Entities;
using Colossal.Serialization.Entities;
using Game;
using Game.Common;
using Game.Pathfind;
using Game.Prefabs;
using Game.Vehicles;
using Unity.Entities;

namespace RailRestrictions.Systems
{
    /// <summary>
    /// Tells the pathfinder which kind of train asks: sets our bit in m_Parameters.m_VehicleTypes of every
    /// track path request before the pathfinder starts it. The owner decides the kind:
    /// - a train (TransportTrainAISystem, also trains from outside connections): CargoTransport = cargo,
    ///   otherwise passenger;
    /// - a train line segment (RoutePathSystem, the line route between stops): TransportLineData;
    /// - a line asking for a train (TransportVehicleDispatchSystem, depot search): the request's line.
    ///
    /// Where requests wait (0.1.0 looked only at the queue and was always too late):
    /// - Vehicles and dispatch go through PathfindSetupSystem. Its OnUpdate (MainLoop) builds the actions
    ///   in the private list m_ActionList; at the start of the next frame PathfindQueueSystem calls
    ///   CompleteSetup() and starts them at once. So this system runs right after PathfindSetupSystem
    ///   and reads that list.
    /// - Direct queue entries (RoutePathSystem in ModificationEnd, some simulation systems in LateUpdate)
    ///   wait in PathfindQueueSystem's list until its next OnUpdate. Checked in both runs: after
    ///   PathfindSetupSystem (MainLoop) and after SimulationSystem (LateUpdate).
    /// Base game trains leave m_VehicleTypes empty, so this changes nothing where no edge is restricted.
    /// </summary>
    public partial class TrainPathTagSystem : GameSystemBase
    {
        private PathfindQueueSystem m_PathfindQueueSystem;
        private TrackRestrictionSystem m_Restrictions;
        private Game.Simulation.PathfindSetupSystem m_PathfindSetupSystem;
        private FieldInfo m_SetupActionListField;
        private FieldInfo m_SetupItemActionField;
        private FieldInfo m_SetupItemOwnerField;
        private bool m_SetupHookBroken;

        public long Runs { get; private set; }
        public long SeenSetup { get; private set; }
        public long SeenQueued { get; private set; }

        public long TaggedPassengerTrains { get; private set; }
        public long TaggedCargoTrains { get; private set; }
        public long TaggedPassengerLines { get; private set; }
        public long TaggedCargoLines { get; private set; }
        public long TaggedPassengerDispatch { get; private set; }
        public long TaggedCargoDispatch { get; private set; }
        public long UntaggedTrack { get; private set; }
        public long ThroughTraffic { get; private set; }
        public long LeavingTrains { get; private set; }
        public long NotReady { get; private set; }

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Restrictions = World.GetOrCreateSystemManaged<TrackRestrictionSystem>();
            m_PathfindQueueSystem = World.GetOrCreateSystemManaged<PathfindQueueSystem>();
            m_PathfindSetupSystem = World.GetOrCreateSystemManaged<Game.Simulation.PathfindSetupSystem>();

            const BindingFlags any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            m_SetupActionListField = typeof(Game.Simulation.PathfindSetupSystem).GetField("m_ActionList", any);
            System.Type itemType = typeof(Game.Simulation.PathfindSetupSystem).GetNestedType("ActionListItem", BindingFlags.NonPublic | BindingFlags.Public);
            m_SetupItemActionField = itemType?.GetField("m_Action", any);
            m_SetupItemOwnerField = itemType?.GetField("m_Owner", any);
            if (m_SetupActionListField == null || m_SetupItemActionField == null || m_SetupItemOwnerField == null)
            {
                m_SetupHookBroken = true;
                Mod.log.Error("PathfindSetupSystem.m_ActionList not found (game update?): trains and depot searches are NOT restricted");
            }
        }

        protected override void OnGameLoadingComplete(Purpose purpose, GameMode mode)
        {
            base.OnGameLoadingComplete(purpose, mode);
            TaggedPassengerTrains = TaggedCargoTrains = TaggedPassengerLines = TaggedCargoLines = 0;
            TaggedPassengerDispatch = TaggedCargoDispatch = 0;
            UntaggedTrack = NotReady = 0;
            SeenSetup = SeenQueued = 0;
        }

        public string Status() =>
            $"path requests tagged: passenger trains {TaggedPassengerTrains}, cargo trains {TaggedCargoTrains}, " +
            $"passenger lines {TaggedPassengerLines}, cargo lines {TaggedCargoLines}, " +
            $"depot searches passenger {TaggedPassengerDispatch}, cargo {TaggedCargoDispatch}; through traffic (kind unknown) {ThroughTraffic}, trains leaving refused track {LeavingTrains}, other track requests {UntaggedTrack}, " +
            $"not ready {NotReady}; runs {Runs}, requests seen in setup {SeenSetup}, in queue {SeenQueued}" +
            (m_SetupHookBroken ? " - SETUP HOOK BROKEN" : string.Empty);

        protected override void OnUpdate()
        {
            Runs++;
            TagSetupActions();
            TagQueuedActions();
        }

        /// <summary>Actions PathfindSetupSystem built this frame; started by PathfindQueueSystem next frame.</summary>
        private void TagSetupActions()
        {
            if (m_SetupHookBroken || !(m_SetupActionListField.GetValue(m_PathfindSetupSystem) is IList list))
            {
                return;
            }

            for (int i = 0; i < list.Count; i++)
            {
                object item = list[i];
                SeenSetup++;
                // PathfindAction keeps its data in a NativeReference: the copy points to the same memory.
                var action = (PathfindAction)m_SetupItemActionField.GetValue(item);
                Tag(ref action.data, (Entity)m_SetupItemOwnerField.GetValue(item));
            }
        }

        /// <summary>Actions queued directly (not through the setup), still waiting in PathfindQueueSystem.</summary>
        private void TagQueuedActions()
        {
            PathfindQueueSystem.ActionList<PathfindAction> list = m_PathfindQueueSystem.GetPathfindActions();
            if (list?.m_Items == null)
            {
                return;
            }

            for (int i = list.m_NextIndex; i < list.m_Items.Count; i++)
            {
                PathfindQueueSystem.ActionListItem<PathfindAction> item = list.m_Items[i];
                if ((item.m_Flags & PathFlags.Pending) == 0)
                {
                    continue;
                }

                SeenQueued++;
                if (!item.m_Dependencies.IsCompleted)
                {
                    // Still being prepared by a job; looked at again in the next run.
                    NotReady++;
                    continue;
                }

                Tag(ref item.m_Action.data, item.m_Owner);
            }
        }

        private void Tag(ref PathfindActionData data, Entity owner)
        {
            if ((data.m_Parameters.m_Methods & PathMethod.Track) == 0
                || (data.m_Parameters.m_VehicleTypes & RailBits.All) != 0)
            {
                return;
            }

            data.m_Parameters.m_VehicleTypes |= Classify(owner);
        }

        private CarTypes Classify(Entity owner)
        {
            if (owner == Entity.Null || !EntityManager.Exists(owner))
            {
                UntaggedTrack++;
                return CarTypes.None;
            }

            if (EntityManager.HasComponent<Train>(owner))
            {
                // A train standing on track that is refused for it (restriction set while it was there) is
                // not tagged, so it can still drive out; tagged, it finds no path and the game removes it.
                if (m_Restrictions.IsOnRefusedLane(owner, m_Restrictions.KindOf(owner)))
                {
                    LeavingTrains++;
                    return CarTypes.None;
                }

                if (EntityManager.HasComponent<Game.Vehicles.CargoTransport>(owner))
                {
                    TaggedCargoTrains++;
                    return RailBits.CargoTrain;
                }

                TaggedPassengerTrains++;
                return RailBits.PassengerTrain;
            }

            // Line route between stops (RoutePathSystem): owner = route segment, its owner = the line.
            if (EntityManager.HasComponent<Game.Routes.Segment>(owner)
                && EntityManager.TryGetComponent(owner, out Owner route)
                && TryGetTrainLine(route.m_Owner, out bool cargoLine))
            {
                if (cargoLine)
                {
                    TaggedCargoLines++;
                    return RailBits.CargoTrain;
                }

                TaggedPassengerLines++;
                return RailBits.PassengerTrain;
            }

            // A line asks for a new train (TransportVehicleDispatchSystem): owner = the request. Tagged, the
            // search only finds depots that reach the line over allowed track; with none, no train is sent.
            if (EntityManager.TryGetComponent(owner, out Game.Simulation.TransportVehicleRequest request)
                && TryGetTrainLine(request.m_Route, out bool cargoRequest))
            {
                if (cargoRequest)
                {
                    TaggedCargoDispatch++;
                    return RailBits.CargoTrain;
                }

                TaggedPassengerDispatch++;
                return RailBits.PassengerTrain;
            }

            // Through train between outside connections: the kind is picked at random only after the path
            // is found, so it cannot be tagged here. PathGuardSystem checks the train once it exists.
            if (EntityManager.HasComponent<Game.Simulation.RandomTrafficRequest>(owner))
            {
                ThroughTraffic++;
                return CarTypes.None;
            }

            UntaggedTrack++;
            return CarTypes.None;
        }

        private bool TryGetTrainLine(Entity route, out bool cargo)
        {
            cargo = false;
            if (route == Entity.Null
                || !EntityManager.TryGetComponent(route, out PrefabRef routePrefab)
                || !EntityManager.TryGetComponent(routePrefab.m_Prefab, out TransportLineData line)
                || line.m_TransportType != TransportType.Train)
            {
                return false;
            }

            cargo = line.m_CargoTransport;
            return true;
        }
    }
}
