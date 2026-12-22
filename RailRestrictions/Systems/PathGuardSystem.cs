// Rail Restrictions for Cities: Skylines II
// Copyright (C) 2026 CityGecko
// Licensed under the GNU General Public License v3 or later. See LICENSE.

using System.Collections.Generic;
using Game;
using Game.Common;
using Game.Pathfind;
using Game.Tools;
using Game.Vehicles;
using Unity.Collections;
using Unity.Entities;

namespace RailRestrictions.Systems
{
    /// <summary>
    /// Safety net for paths the tagging cannot classify. Main case (test 13.12.): through trains between
    /// two outside connections. TrafficSpawnerAISystem first finds a path for a RandomTrafficRequest
    /// (owner = the request, train kind still unknown), then creates the train and picks cargo or
    /// passenger at random (50/50), copying the finished path into it. So a cargo train could drive over
    /// Passenger only track.
    /// This system looks at every train when it is first seen and whenever it got a new path (PathFlags.
    /// Updated): if the path runs over a lane refused for its kind, the path is marked obsolete. The train
    /// then asks again with itself as owner, which TrainPathTagSystem tags correctly. No allowed way:
    /// the game deletes the through train (as for any dummy traffic without path).
    /// Runs in LateUpdate after SimulationSystem, where new trains have just been created.
    /// </summary>
    public partial class PathGuardSystem : GameSystemBase
    {
        private TrackRestrictionSystem m_Restrictions;
        private EntityQuery m_Trains;
        private readonly HashSet<Entity> m_Seen = new HashSet<Entity>();
        private int m_Frame;

        public long Corrected { get; private set; }
        public long CorrectedTagged { get; private set; }

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Restrictions = World.GetOrCreateSystemManaged<TrackRestrictionSystem>();
            m_Trains = GetEntityQuery(new EntityQueryDesc
            {
                All = new[]
                {
                    ComponentType.ReadOnly<Train>(),
                    ComponentType.ReadWrite<PathOwner>(),
                    ComponentType.ReadOnly<TrainCurrentLane>(),
                },
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() },
            });
        }

        protected override void OnUpdate()
        {
            if (m_Restrictions.Segments.Count == 0)
            {
                m_Seen.Clear();
                return;
            }

            using (NativeArray<Entity> trains = m_Trains.ToEntityArray(Allocator.Temp))
            {
                // Forget trains that are gone, now and then.
                if (++m_Frame % 600 == 0)
                {
                    var alive = new HashSet<Entity>(trains);
                    m_Seen.IntersectWith(alive);
                }

                foreach (Entity train in trains)
                {
                    PathOwner pathOwner = EntityManager.GetComponentData<PathOwner>(train);
                    bool firstSeen = m_Seen.Add(train);
                    if (!firstSeen && (pathOwner.m_State & PathFlags.Updated) == 0)
                    {
                        continue;
                    }

                    if ((pathOwner.m_State & (PathFlags.Pending | PathFlags.Obsolete)) != 0)
                    {
                        continue;
                    }

                    // Standing on refused track: it is driving out on an untagged path (TrainPathTagSystem).
                    if (m_Restrictions.IsOnRefusedLane(train, m_Restrictions.KindOf(train)))
                    {
                        continue;
                    }

                    bool cargo = EntityManager.HasComponent<CargoTransport>(train);
                    if (!m_Restrictions.PathRefused(train, cargo ? RailBits.CargoTrain : RailBits.PassengerTrain, out Entity lane))
                    {
                        continue;
                    }

                    pathOwner.m_State |= PathFlags.Obsolete;
                    EntityManager.SetComponentData(train, pathOwner);
                    bool dummy = IsDummy(train);
                    if (dummy)
                    {
                        Corrected++;
                    }
                    else
                    {
                        // A train the tagging should have handled: worth a look in the log.
                        CorrectedTagged++;
                    }

                    if (!dummy && CorrectedTagged <= 50)
                    {
                        Mod.log.Info($"Path guard: {(cargo ? "cargo" : "passenger")} train {train} had a path over refused lane {lane}, looks for a new one");
                    }
                }
            }
        }

        private bool IsDummy(Entity train)
        {
            if (EntityManager.HasComponent<CargoTransport>(train))
            {
                return (EntityManager.GetComponentData<CargoTransport>(train).m_State & CargoTransportFlags.DummyTraffic) != 0;
            }

            return EntityManager.HasComponent<PublicTransport>(train)
                && (EntityManager.GetComponentData<PublicTransport>(train).m_State & PublicTransportFlags.DummyTraffic) != 0;
        }
    }
}
