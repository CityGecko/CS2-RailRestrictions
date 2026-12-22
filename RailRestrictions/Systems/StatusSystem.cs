// Rail Restrictions for Cities: Skylines II
// Copyright (C) 2026 CityGecko
// Licensed under the GNU General Public License v3 or later. See LICENSE.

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
    /// For bug reports: writes what the mod did and how many trains exist to RailRestrictions.log,
    /// on the button and (option) once a minute. Trains that find no path are deleted by the game in
    /// some cases, so the train count is the number to watch.
    /// </summary>
    public partial class StatusSystem : GameSystemBase
    {
        private EntityQuery m_Trains;
        private TrackRestrictionSystem m_Restrictions;
        private TrainPathTagSystem m_Tags;
        private PathGuardSystem m_Guard;
        private float m_NextLog;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Restrictions = World.GetOrCreateSystemManaged<TrackRestrictionSystem>();
            m_Tags = World.GetOrCreateSystemManaged<TrainPathTagSystem>();
            m_Guard = World.GetOrCreateSystemManaged<PathGuardSystem>();
            m_Trains = GetEntityQuery(new EntityQueryDesc
            {
                All = new[]
                {
                    ComponentType.ReadOnly<Train>(),
                    ComponentType.ReadOnly<PathOwner>(),
                    ComponentType.ReadOnly<TrainCurrentLane>(),
                },
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() },
            });
        }

        protected override void OnUpdate()
        {
            if (Mod.Settings == null || !Mod.Settings.LogEveryMinute)
            {
                return;
            }

            float now = UnityEngine.Time.realtimeSinceStartup;
            if (now < m_NextLog)
            {
                return;
            }

            m_NextLog = now + 60f;
            if (!m_Trains.IsEmptyIgnoreFilter || m_Restrictions.Segments.Count != 0)
            {
                Log("minute");
            }
        }

        public void Log(string reason)
        {
            int passenger = 0, cargo = 0, failed = 0;
            using (NativeArray<Entity> trains = m_Trains.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity train in trains)
                {
                    if (EntityManager.HasComponent<CargoTransport>(train))
                    {
                        cargo++;
                    }
                    else
                    {
                        passenger++;
                    }

                    if ((EntityManager.GetComponentData<PathOwner>(train).m_State & PathFlags.Failed) != 0)
                    {
                        failed++;
                    }
                }
            }

            Mod.log.Info($"Status ({reason}): {m_Restrictions.Status()}");
            Mod.log.Info($"  {m_Tags.Status()}");
            Mod.log.Info($"  trains (all track types): passenger {passenger}, cargo {cargo}, path failed {failed}");
            Mod.log.Info($"  path guard: through trains sent on a new path {m_Guard.Corrected}, other trains {m_Guard.CorrectedTagged} (should stay 0)");
        }
    }
}
