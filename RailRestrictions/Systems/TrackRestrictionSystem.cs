// Rail Restrictions for Cities: Skylines II
// Copyright (C) 2026 CityGecko
// Licensed under the GNU General Public License v3 or later. See LICENSE.

using Colossal.Entities;
using Colossal.Mathematics;
using System.Collections.Generic;
using Colossal.Serialization.Entities;
using Game;
using Game.Common;
using Game.Pathfind;
using Game.Prefabs;
using Game.Tools;
using Game.Vehicles;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RailRestrictions.Systems
{
    /// <summary>
    /// Keeps the restriction bits on the pathfinding edges of restricted train track segments.
    /// The base game writes track edges in LanesModifiedSystem (ModificationEnd); this system runs after
    /// it (and before RoutePathSystem) and queues an UpdateAction with the same edge plus our bit. The
    /// pathfind queue applies modifications in the order they were queued, so ours wins.
    ///
    /// Saved with the city: the system is serialized by the game (IDefaultSerializable, like CitySystem
    /// or RoutePathSystem). Entities are remapped by the game on load. Without the mod the block is skipped
    /// and the city loads as base game (all tracks for all trains).
    /// </summary>
    public partial class TrackRestrictionSystem : GameSystemBase, IDefaultSerializable, ISerializable
    {
        // Version of the saved data. 1 = count, then (segment, access byte) per restricted segment.
        private const int kDataVersion = 1;

        private readonly Dictionary<Entity, RailAccess> m_Segments = new Dictionary<Entity, RailAccess>();
        private readonly HashSet<Entity> m_Dirty = new HashSet<Entity>();

        private PathfindQueueSystem m_PathfindQueueSystem;
        private EntityQuery m_ChangedTrackLanes;
        private EntityQuery m_Trains;
        private EntityQuery m_RouteSegments;
        private EntityQuery m_OutsideLinks;
        private EntityQuery m_CreatedEdges;
        private EntityQuery m_ChangedOutsideLinks;

        // Off-map links between outside connections: currently written blocked or not (null = not yet).
        private bool? m_OutsideLinksBlocked;
        private int m_OutsideLinkCount;
        private bool m_AfterLoad;
        private bool m_RecheckFailedLines;
        private int m_LoadedSegments;

        private long m_EdgesWritten;
        private long m_Reroutes;

        public IReadOnlyDictionary<Entity, RailAccess> Segments => m_Segments;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_PathfindQueueSystem = World.GetOrCreateSystemManaged<PathfindQueueSystem>();

            m_ChangedTrackLanes = GetEntityQuery(new EntityQueryDesc
            {
                All = new[]
                {
                    ComponentType.ReadOnly<Game.Net.Lane>(),
                    ComponentType.ReadOnly<Game.Net.TrackLane>(),
                    ComponentType.ReadOnly<Owner>(),
                },
                Any = new[] { ComponentType.ReadOnly<Created>(), ComponentType.ReadOnly<Updated>() },
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() },
            });

            // Train controllers (the entity that owns the path).
            m_Trains = GetEntityQuery(new EntityQueryDesc
            {
                All = new[]
                {
                    ComponentType.ReadWrite<PathOwner>(),
                    ComponentType.ReadOnly<Game.Vehicles.TrainCurrentLane>(),
                },
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() },
            });

            // Segments the game just built (new, replacing or splitting an old one).
            m_CreatedEdges = GetEntityQuery(new EntityQueryDesc
            {
                All = new[]
                {
                    ComponentType.ReadOnly<Game.Net.Edge>(),
                    ComponentType.ReadOnly<Game.Net.Curve>(),
                    ComponentType.ReadOnly<Created>(),
                },
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() },
            });

            // The game's off-map links between outside connections (OutsideConnectionSystem): connection
            // lanes flagged Outside | Distance | Track. The flags are checked in code.
            m_OutsideLinks = GetEntityQuery(new EntityQueryDesc
            {
                All = new[]
                {
                    ComponentType.ReadOnly<Game.Net.Lane>(),
                    ComponentType.ReadOnly<Game.Net.ConnectionLane>(),
                    ComponentType.ReadOnly<Game.Net.Curve>(),
                },
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() },
            });
            m_ChangedOutsideLinks = GetEntityQuery(new EntityQueryDesc
            {
                All = new[]
                {
                    ComponentType.ReadOnly<Game.Net.Lane>(),
                    ComponentType.ReadOnly<Game.Net.ConnectionLane>(),
                    ComponentType.ReadOnly<Game.Net.Curve>(),
                },
                Any = new[] { ComponentType.ReadOnly<Created>(), ComponentType.ReadOnly<Updated>() },
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() },
            });

            m_RouteSegments = GetEntityQuery(new EntityQueryDesc
            {
                All = new[]
                {
                    ComponentType.ReadOnly<Game.Routes.Segment>(),
                    ComponentType.ReadWrite<Game.Routes.PathTargets>(),
                    ComponentType.ReadOnly<Owner>(),
                },
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() },
            });
        }

        protected override void OnGameLoadingComplete(Purpose purpose, GameMode mode)
        {
            base.OnGameLoadingComplete(purpose, mode);
            m_EdgesWritten = 0;
            m_Reroutes = 0;
            m_OutsideLinksBlocked = null;

            // Restrictions loaded from the save (Deserialize): write their edges again. The pathfinding graph
            // is built from the lanes on load and knows nothing of our bits.
            m_Dirty.Clear();
            m_LoadedSegments = m_Segments.Count;
            foreach (Entity segment in m_Segments.Keys)
            {
                m_Dirty.Add(segment);
            }

            m_AfterLoad = true;
            m_RecheckFailedLines = true;
            if (m_Segments.Count != 0)
            {
                Mod.log.Info($"City loaded: {m_Segments.Count} restricted segment(s) from the save");
            }
        }

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
        {
            writer.Write(kDataVersion);
            var saved = new List<KeyValuePair<Entity, RailAccess>>();
            foreach (KeyValuePair<Entity, RailAccess> entry in m_Segments)
            {
                if (entry.Value != RailAccess.Both && EntityManager.Exists(entry.Key) && !EntityManager.HasComponent<Deleted>(entry.Key))
                {
                    saved.Add(entry);
                }
            }

            writer.Write(saved.Count);
            foreach (KeyValuePair<Entity, RailAccess> entry in saved)
            {
                writer.Write(entry.Key);
                writer.Write((byte)entry.Value);
            }

            Mod.log.Info($"Saved {saved.Count} restricted segment(s)");
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            m_Segments.Clear();
            m_Dirty.Clear();
            reader.Read(out int version);
            if (version < 1 || version > kDataVersion)
            {
                Mod.log.Warn($"Unknown saved data version {version}, restrictions not loaded");
                return;
            }

            reader.Read(out int count);
            int dropped = 0;
            for (int i = 0; i < count; i++)
            {
                reader.Read(out Entity segment);
                reader.Read(out byte access);
                if (segment == Entity.Null || access == 0 || access > (byte)RailAccess.CargoOnly)
                {
                    dropped++;
                    continue;
                }

                m_Segments[segment] = (RailAccess)access;
            }

            Mod.log.Info($"Loaded {m_Segments.Count} restricted segment(s){(dropped != 0 ? $", {dropped} dropped (segment gone)" : string.Empty)}");
        }

        public void SetDefaults(Context context)
        {
            // New city or a save without Rail Restrictions data.
            m_Segments.Clear();
            m_Dirty.Clear();
        }

        /// <summary>Sets who may use a segment. Returns a text for the log / the user.</summary>
        public string SetAccess(Entity segment, RailAccess access)
        {
            if (segment == Entity.Null || !EntityManager.Exists(segment))
            {
                return "nothing selected";
            }

            if (!EntityManager.HasComponent<Game.Net.Edge>(segment))
            {
                return $"{segment} is not a network segment";
            }

            if (CountTrainLanes(segment) == 0)
            {
                return $"{segment} has no train track";
            }

            if (IsProtected(segment))
            {
                return $"{segment} belongs to a station or an outside connection and cannot be changed";
            }

            // Always the whole stretch from junction to junction, never a single piece.
            List<Entity> stretch = CollectStretch(segment);
            foreach (Entity piece in stretch)
            {
                if (access == RailAccess.Both)
                {
                    m_Segments.Remove(piece);
                }
                else
                {
                    m_Segments[piece] = access;
                }

                m_Dirty.Add(piece);
            }

            return $"{segment}: {access} (stretch of {stretch.Count} segment(s))";
        }

        /// <summary>
        /// The segment plus its neighbours up to the next junction or track end. Only train track segments
        /// count: a node is a junction when it connects more or fewer than two of them, so a level crossing
        /// with a road (two track segments + roads) does not end the stretch, a switch does.
        /// </summary>
        public List<Entity> CollectStretch(Entity start)
        {
            var result = new List<Entity> { start };
            var seen = new HashSet<Entity> { start };
            var open = new Stack<Entity>();
            open.Push(start);

            while (open.Count != 0)
            {
                Game.Net.Edge edge = EntityManager.GetComponentData<Game.Net.Edge>(open.Pop());
                foreach (Entity node in new[] { edge.m_Start, edge.m_End })
                {
                    Entity next = NextThroughNode(node, seen);
                    if (next != Entity.Null && seen.Add(next))
                    {
                        result.Add(next);
                        open.Push(next);
                    }
                }
            }

            return result;
        }

        /// <summary>The other train segment at a node with exactly two train segments, else Entity.Null.</summary>
        private Entity NextThroughNode(Entity node, HashSet<Entity> seen)
        {
            if (node == Entity.Null || !EntityManager.HasBuffer<Game.Net.ConnectedEdge>(node))
            {
                return Entity.Null;
            }

            DynamicBuffer<Game.Net.ConnectedEdge> edges = EntityManager.GetBuffer<Game.Net.ConnectedEdge>(node, true);
            int trainEdges = 0;
            Entity other = Entity.Null;
            for (int i = 0; i < edges.Length; i++)
            {
                Entity candidate = edges[i].m_Edge;
                if (EntityManager.HasComponent<Deleted>(candidate) || EntityManager.HasComponent<Temp>(candidate)
                    || CountTrainLanes(candidate) == 0)
                {
                    continue;
                }

                trainEdges++;
                if (!seen.Contains(candidate))
                {
                    other = candidate;
                }
            }

            // A station or outside connection track ends the stretch and is never changed itself.
            return trainEdges == 2 && other != Entity.Null && !IsProtected(other) ? other : Entity.Null;
        }

        /// <summary>
        /// Tracks that must keep base game access: tracks of buildings (stations, depots, cargo terminals;
        /// a building's own network pieces have an Owner) and outside connection tracks.
        /// </summary>
        public bool IsProtected(Entity segment)
        {
            return EntityManager.HasComponent<Owner>(segment) || IsOutsideEdge(segment);
        }

        private bool IsOutsideEdge(Entity segment)
        {
            if (EntityManager.HasComponent<Game.Net.OutsideConnection>(segment))
            {
                return true;
            }

            Game.Net.Edge edge = EntityManager.GetComponentData<Game.Net.Edge>(segment);
            return IsOutsideNode(edge.m_Start) || IsOutsideNode(edge.m_End);
        }

        public bool IsOutsideNode(Entity node) =>
            node != Entity.Null && EntityManager.HasComponent<Game.Net.OutsideConnection>(node);

        public void ClearAll()
        {
            foreach (Entity segment in m_Segments.Keys)
            {
                m_Dirty.Add(segment);
            }

            m_Segments.Clear();
        }

        public string Status() =>
            $"segments restricted: {m_Segments.Count}, edge updates written: {m_EdgesWritten}, reroutes: {m_Reroutes}; " +
            $"detours via outside connections {(m_OutsideLinksBlocked == true ? "blocked" : "allowed")} ({m_OutsideLinkCount} off-map link(s))";

        protected override void OnUpdate()
        {
            UpdateOutsideLinks();

            // Lines saved with a failed route (e.g. by 0.3.0 before the turnaround fix) are not
            // recalculated by the game on load: once after load, when the off-map links are written.
            if (m_RecheckFailedLines && m_OutsideLinksBlocked != null && !m_OutsideLinks.IsEmptyIgnoreFilter)
            {
                m_RecheckFailedLines = false;
                RecalculateFailedTrainLines();
            }

            if (m_Dirty.Count == 0 && m_Segments.Count == 0)
            {
                m_AfterLoad = false;
                return;
            }

            // Rebuilt track keeps its setting (replace, split by a new switch, combine).
            if (m_Segments.Count != 0 && !m_CreatedEdges.IsEmptyIgnoreFilter)
            {
                CarryOverToRebuiltSegments();
                FillInsertedSegments();
            }

            // Network changed: a restriction on a track that is protected now is lifted.
            if (m_Segments.Count != 0 && !m_ChangedTrackLanes.IsEmptyIgnoreFilter)
            {
                LiftNowProtected();
            }

            var lanes = new List<(Entity lane, RailAccess access)>();
            // Lanes that are restricted now: trains planning to drive over them must look for a new path.
            var newlyRestricted = new HashSet<Entity>();
            // All lanes whose setting changed (also back to Both): train lines over them recalculate.
            var changedLanes = new HashSet<Entity>();

            // 1. Segments whose setting changed: all their train lanes, also back to Both (= base game edge).
            foreach (Entity segment in m_Dirty)
            {
                if (!EntityManager.Exists(segment) || !EntityManager.HasBuffer<Game.Net.SubLane>(segment))
                {
                    continue;
                }

                m_Segments.TryGetValue(segment, out RailAccess access);
                DynamicBuffer<Game.Net.SubLane> subLanes = EntityManager.GetBuffer<Game.Net.SubLane>(segment, true);
                for (int i = 0; i < subLanes.Length; i++)
                {
                    if (IsTrainLane(subLanes[i].m_SubLane))
                    {
                        lanes.Add((subLanes[i].m_SubLane, access));
                        changedLanes.Add(subLanes[i].m_SubLane);
                        if (access != RailAccess.Both)
                        {
                            newlyRestricted.Add(subLanes[i].m_SubLane);
                        }
                    }
                }
            }

            m_Dirty.Clear();

            // 2. Lanes the game just rewrote (segment updated, neighbour built, ...): put the bit back.
            if (m_Segments.Count != 0 && !m_ChangedTrackLanes.IsEmptyIgnoreFilter)
            {
                using (NativeArray<Entity> changed = m_ChangedTrackLanes.ToEntityArray(Allocator.Temp))
                {
                    foreach (Entity lane in changed)
                    {
                        Entity owner = EntityManager.GetComponentData<Owner>(lane).m_Owner;
                        if (m_Segments.TryGetValue(owner, out RailAccess access) && IsTrainLane(lane))
                        {
                            lanes.Add((lane, access));
                        }
                    }
                }
            }

            // Forget segments that were removed.
            if (m_Segments.Count != 0)
            {
                List<Entity> gone = null;
                foreach (Entity segment in m_Segments.Keys)
                {
                    if (!EntityManager.Exists(segment) || EntityManager.HasComponent<Deleted>(segment))
                    {
                        (gone ?? (gone = new List<Entity>())).Add(segment);
                    }
                }

                if (gone != null)
                {
                    foreach (Entity segment in gone)
                    {
                        m_Segments.Remove(segment);
                    }

                    Mod.log.Info($"{gone.Count} old restricted segment(s) left the network (rebuilt pieces on the same spot took over their setting, see above)");
                }
            }

            if (lanes.Count != 0)
            {
                WriteEdges(lanes);
            }

            if (m_AfterLoad)
            {
                // Saved paths of trains and lines were made with these restrictions: nothing to reroute.
                m_AfterLoad = false;
                if (m_LoadedSegments != 0)
                {
                    Mod.log.Info($"After load: {lanes.Count} restricted lane edge(s) written for {m_LoadedSegments} segment(s)");
                }

                return;
            }

            if (newlyRestricted.Count != 0)
            {
                Reroute();
            }

            if (changedLanes.Count != 0)
            {
                RecalculateTrainLines(changedLanes);
            }
        }

        /// <summary>
        /// When track is rebuilt the game often deletes the segment and creates new ones:
        /// - Replace (e.g. a change the game cannot apply in place): the new segment's Temp.m_Original was the
        ///   old one, but that is gone once applied;
        /// - Split by a new switch or junction: GenerateEdgesSystem deliberately clears m_Original of the
        ///   pieces (line 1309, the original gets a node in the middle);
        /// - Combine (node removed): one segment replaces two.
        /// So it is done by position: a new train segment that lies on restricted segments deleted in the same
        /// update takes over their setting. Checked at 5 points along the new segment (ground plan, 3 m): when
        /// most of them lie on deleted restricted track, the most frequent setting is taken over.
        /// Upgrades that keep the segment (e.g. catenary) need nothing, the entity stays the same.
        /// </summary>
        // Points along a new segment checked against deleted restricted track (ground plan); the majority decides.
        private static readonly float[] Samples = { 0.1f, 0.3f, 0.5f, 0.7f, 0.9f };
        private const float CarryOverTolerance = 3f;

        private void CarryOverToRebuiltSegments()
        {
            var deleted = new List<(Bezier4x3 curve, RailAccess access)>();
            foreach (KeyValuePair<Entity, RailAccess> entry in m_Segments)
            {
                if (EntityManager.Exists(entry.Key) && EntityManager.HasComponent<Deleted>(entry.Key)
                    && EntityManager.TryGetComponent(entry.Key, out Game.Net.Curve curve))
                {
                    deleted.Add((curve.m_Bezier, entry.Value));
                }
            }

            if (deleted.Count == 0)
            {
                return;
            }

            int carried = 0;
            using (NativeArray<Entity> created = m_CreatedEdges.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity segment in created)
                {
                    if (m_Segments.ContainsKey(segment) || CountTrainLanes(segment) == 0 || IsProtected(segment))
                    {
                        continue;
                    }

                    Bezier4x3 bezier = EntityManager.GetComponentData<Game.Net.Curve>(segment).m_Bezier;
                    int passenger = 0, cargo = 0;
                    foreach (float t in Samples)
                    {
                        float3 point = MathUtils.Position(bezier, t);
                        foreach ((Bezier4x3 curve, RailAccess oldAccess) in deleted)
                        {
                            if (MathUtils.Distance(curve.xz, point.xz, out float _) < CarryOverTolerance)
                            {
                                if (oldAccess == RailAccess.CargoOnly)
                                {
                                    cargo++;
                                }
                                else
                                {
                                    passenger++;
                                }

                                break;
                            }
                        }
                    }

                    // A short piece with a switch or crossing at both ends (two tracks crossing at nodes close
                    // together) must stay open, else the crossing track is cut (test Karl 13.12.).
                    if (passenger + cargo != 0 && IsCrossingPiece(segment))
                    {
                        Mod.log.Info($"Track rebuilt: {segment} is a short piece between two switches/crossings, stays Both");
                        continue;
                    }

                    int matched = passenger + cargo;
                    if (matched * 2 <= Samples.Length)
                    {
                        if (matched != 0)
                        {
                            Mod.log.Info($"Track rebuilt: {segment} lies only partly on deleted restricted track ({matched} of {Samples.Length} points), stays Both");
                        }

                        continue;
                    }

                    RailAccess access = cargo > passenger ? RailAccess.CargoOnly : RailAccess.PassengerOnly;
                    m_Segments[segment] = access;
                    m_Dirty.Add(segment);
                    carried++;
                }
            }

            if (carried != 0)
            {
                Mod.log.Info($"Track rebuilt: restriction carried over to {carried} new segment(s)");
            }
        }

        /// <summary>
        /// Decision Karl 13.12.: new track inserted into a restricted stretch without a switch (e.g. a
        /// deleted piece rebuilt as a detour) takes over the setting when the stretch is restricted the
        /// same way on both sides. Walks from each end of the new segment through other new segments to
        /// the first existing segment; at a switch or a track end there is no side, the piece stays Both.
        /// Track branching off at a new switch therefore stays Both.
        /// </summary>
        private void FillInsertedSegments()
        {
            var created = new HashSet<Entity>();
            using (NativeArray<Entity> entities = m_CreatedEdges.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity segment in entities)
                {
                    if (CountTrainLanes(segment) != 0)
                    {
                        created.Add(segment);
                    }
                }
            }

            int filled = 0;
            foreach (Entity segment in created)
            {
                if (m_Segments.ContainsKey(segment) || IsProtected(segment))
                {
                    continue;
                }

                Game.Net.Edge edge = EntityManager.GetComponentData<Game.Net.Edge>(segment);
                RailAccess start = SideAccess(segment, edge.m_Start, created);
                RailAccess end = SideAccess(segment, edge.m_End, created);
                if (start == RailAccess.Both || start != end)
                {
                    continue;
                }

                m_Segments[segment] = start;
                m_Dirty.Add(segment);
                filled++;
            }

            if (filled != 0)
            {
                Mod.log.Info($"Track inserted into a restricted stretch: {filled} new segment(s) take over its setting");
            }
        }

        private const float CrossingPieceMaxLength = 60f;

        /// <summary>Short segment whose both ends are junctions (more or fewer than two train segments).</summary>
        public bool IsCrossingPiece(Entity segment)
        {
            if (EntityManager.GetComponentData<Game.Net.Curve>(segment).m_Length > CrossingPieceMaxLength)
            {
                return false;
            }

            Game.Net.Edge edge = EntityManager.GetComponentData<Game.Net.Edge>(segment);
            return TrainEdgeCount(edge.m_Start) > 2 && TrainEdgeCount(edge.m_End) > 2;
        }

        public int TrainEdgeCount(Entity node)
        {
            if (node == Entity.Null || !EntityManager.HasBuffer<Game.Net.ConnectedEdge>(node))
            {
                return 0;
            }

            int count = 0;
            DynamicBuffer<Game.Net.ConnectedEdge> edges = EntityManager.GetBuffer<Game.Net.ConnectedEdge>(node, true);
            for (int i = 0; i < edges.Length; i++)
            {
                Entity candidate = edges[i].m_Edge;
                if (!EntityManager.HasComponent<Deleted>(candidate) && !EntityManager.HasComponent<Temp>(candidate)
                    && CountTrainLanes(candidate) != 0)
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>Setting of the first existing (not new) segment beyond this node, along the stretch.</summary>
        private RailAccess SideAccess(Entity from, Entity node, HashSet<Entity> created)
        {
            var seen = new HashSet<Entity> { from };
            while (true)
            {
                Entity next = NextThroughNode(node, seen);
                if (next == Entity.Null || !seen.Add(next))
                {
                    return RailAccess.Both;
                }

                if (!created.Contains(next))
                {
                    // An old segment, or a rebuilt piece that took over its setting this update.
                    return m_Segments.TryGetValue(next, out RailAccess access) ? access : RailAccess.Both;
                }

                if (m_Segments.TryGetValue(next, out RailAccess carried))
                {
                    return carried;
                }

                Game.Net.Edge edge = EntityManager.GetComponentData<Game.Net.Edge>(next);
                node = edge.m_Start == node ? edge.m_End : edge.m_Start;
            }
        }

        /// <summary>A restricted segment that became protected later (e.g. an outside connection was built at its
        /// end, so it is now the outside connection track itself) loses its restriction.</summary>
        private void LiftNowProtected()
        {
            var lift = new List<Entity>();
            foreach (Entity segment in m_Segments.Keys)
            {
                if (EntityManager.Exists(segment) && !EntityManager.HasComponent<Deleted>(segment)
                    && EntityManager.HasComponent<Game.Net.Edge>(segment) && IsProtected(segment))
                {
                    lift.Add(segment);
                }
            }

            foreach (Entity segment in lift)
            {
                m_Segments.Remove(segment);
                m_Dirty.Add(segment);
            }

            if (lift.Count != 0)
            {
                Mod.log.Info($"{lift.Count} restricted segment(s) are now an outside connection or station track, restriction lifted");
            }
        }

        /// <summary>
        /// Option "Block detours via outside connections" (decision Karl 13.12.): the off-map links get both
        /// train bits, so tagged train requests (trains, lines, depot searches) cannot leave the map at one
        /// outside connection and come back at another. Lines ending at an outside connection still work, and
        /// through traffic (untagged) is not affected. Written again when the game rewrites a link.
        /// </summary>
        private void UpdateOutsideLinks()
        {
            bool block = Mod.Settings == null || Mod.Settings.BlockOutsideDetours;
            List<Entity> links;
            if (m_OutsideLinksBlocked != block)
            {
                links = CollectOutsideLinks(m_OutsideLinks);
                m_OutsideLinkCount = links.Count;
                bool firstRun = m_OutsideLinksBlocked == null;
                m_OutsideLinksBlocked = block;
                if (links.Count == 0 || (firstRun && !block))
                {
                    return;
                }

                WriteOutsideLinks(links, block);
                Mod.log.Info($"Detours via outside connections {(block ? "blocked" : "allowed")}: {links.Count} off-map link(s) written");
                RecalculateTrainLines(new HashSet<Entity>(links));
                return;
            }

            if (block && !m_ChangedOutsideLinks.IsEmptyIgnoreFilter)
            {
                links = CollectOutsideLinks(m_ChangedOutsideLinks);
                if (links.Count != 0)
                {
                    WriteOutsideLinks(links, true);
                    m_OutsideLinkCount = CollectOutsideLinks(m_OutsideLinks).Count;
                    RecalculateTrainLines(new HashSet<Entity>(links));
                }
            }
        }

        // Off-map links shorter than this join the tracks of one outside connection: trains of a line
        // that ends there turn around through it (base game). Not a detour, never blocked.
        public const float TurnaroundMaxDistance = 200f;

        /// <summary>An off-map link between two different outside connections (Outside | Distance | Track, far apart).</summary>
        public bool IsDetourLink(Entity lane)
        {
            if (!EntityManager.TryGetComponent(lane, out Game.Net.ConnectionLane connection)
                || !EntityManager.TryGetComponent(lane, out Game.Net.Curve curve))
            {
                return false;
            }

            const Game.Net.ConnectionLaneFlags offMap = Game.Net.ConnectionLaneFlags.Outside | Game.Net.ConnectionLaneFlags.Distance | Game.Net.ConnectionLaneFlags.Track;
            if ((connection.m_Flags & offMap) != offMap)
            {
                return false;
            }

            float distance = math.distance(curve.m_Bezier.a.xz, curve.m_Bezier.d.xz);
            return distance >= TurnaroundMaxDistance;
        }

        private List<Entity> CollectOutsideLinks(EntityQuery query)
        {
            var result = new List<Entity>();
            using (NativeArray<Entity> lanes = query.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity lane in lanes)
                {
                    Game.Net.ConnectionLaneFlags flags = EntityManager.GetComponentData<Game.Net.ConnectionLane>(lane).m_Flags;
                    if (IsDetourLink(lane))
                    {
                        result.Add(lane);
                    }
                }
            }

            return result;
        }

        private void WriteOutsideLinks(List<Entity> links, bool block)
        {
            var action = new UpdateAction(links.Count, Allocator.Persistent);
            for (int i = 0; i < links.Count; i++)
            {
                Entity lane = links[i];
                Game.Net.Lane laneData = EntityManager.GetComponentData<Game.Net.Lane>(lane);
                Game.Net.Curve curve = EntityManager.GetComponentData<Game.Net.Curve>(lane);
                Game.Net.ConnectionLane connection = EntityManager.GetComponentData<Game.Net.ConnectionLane>(lane);
                Entity prefab = EntityManager.GetComponentData<PrefabRef>(lane).m_Prefab;
                Entity pathfindPrefab = EntityManager.GetComponentData<NetLaneData>(prefab).m_PathfindPrefab;
                PathfindConnectionData connectionPathfind = EntityManager.GetComponentData<PathfindConnectionData>(pathfindPrefab);
                if (!EntityManager.TryGetComponent(lane, out Game.Net.GarageLane garage))
                {
                    garage.m_VehicleCapacity = ushort.MaxValue;
                }

                EntityManager.TryGetComponent(lane, out Game.Net.OutsideConnection outside);

                // Same edge as the base game (LanesModifiedSystem), plus both train bits when blocked.
                PathSpecification spec = PathUtils.GetSpecification(curve, connection, garage, outside, connectionPathfind);
                if (block)
                {
                    spec.m_RestrictedVehicles |= RailBits.All;
                }

                action.m_UpdateData[i] = new UpdateActionData
                {
                    m_Owner = lane,
                    m_StartNode = laneData.m_StartNode,
                    m_MiddleNode = laneData.m_MiddleNode,
                    m_EndNode = laneData.m_EndNode,
                    m_Specification = spec,
                    m_Location = PathUtils.GetLocationSpecification(curve),
                };
            }

            m_PathfindQueueSystem.Enqueue(action, default);
            m_EdgesWritten += links.Count;
        }

        private void WriteEdges(List<(Entity lane, RailAccess access)> lanes)
        {
            var action = new UpdateAction(lanes.Count, Allocator.Persistent);
            for (int i = 0; i < lanes.Count; i++)
            {
                Entity lane = lanes[i].lane;
                Game.Net.Lane laneData = EntityManager.GetComponentData<Game.Net.Lane>(lane);
                Game.Net.Curve curve = EntityManager.GetComponentData<Game.Net.Curve>(lane);
                Game.Net.TrackLane trackLane = EntityManager.GetComponentData<Game.Net.TrackLane>(lane);
                Entity prefab = EntityManager.GetComponentData<PrefabRef>(lane).m_Prefab;
                Entity pathfindPrefab = EntityManager.GetComponentData<NetLaneData>(prefab).m_PathfindPrefab;
                PathfindTrackData trackPathfind = EntityManager.GetComponentData<PathfindTrackData>(pathfindPrefab);

                // Same edge as the base game (LanesModifiedSystem), plus the kinds of train refused here.
                PathSpecification spec = PathUtils.GetTrackDriveSpecification(curve, trackLane, trackPathfind);
                spec.m_RestrictedVehicles |= RailBits.Refused(lanes[i].access);

                action.m_UpdateData[i] = new UpdateActionData
                {
                    m_Owner = lane,
                    m_StartNode = laneData.m_StartNode,
                    m_MiddleNode = laneData.m_MiddleNode,
                    m_EndNode = laneData.m_EndNode,
                    m_Specification = spec,
                    m_Location = PathUtils.GetLocationSpecification(curve),
                };
            }

            m_PathfindQueueSystem.Enqueue(action, default);
            m_EdgesWritten += lanes.Count;
        }

        /// <summary>
        /// After a change: only trains whose planned way (path elements and the lanes they have already
        /// reserved ahead) runs over a newly restricted lane look for a new path. Queued after the edge
        /// update, so the new path already sees it. Train lines are NOT touched: 0.1.2 marked every train
        /// line segment as Updated, which did not recalculate the line but made waiting and riding
        /// passengers lose their way (citizens walking along the tracks in the first test).
        /// </summary>
        private void Reroute()
        {
            int checkedTrains = 0;
            int rerouted = 0;
            int leaving = 0;
            using (NativeArray<Entity> entities = m_Trains.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity train in entities)
                {
                    checkedTrains++;
                    PathOwner pathOwner = EntityManager.GetComponentData<PathOwner>(train);
                    CarTypes kind = KindOf(train);
                    if ((pathOwner.m_State & (PathFlags.Pending | PathFlags.Obsolete)) != 0 || !PathRefused(train, kind, out Entity _))
                    {
                        continue;
                    }

                    // Not destructive (wish Karl 13.12.): a train standing on track that is now refused for it
                    // keeps its path and drives on; a new path from there would fail and remove the train.
                    if (IsOnRefusedLane(train, kind))
                    {
                        leaving++;
                        continue;
                    }

                    pathOwner.m_State |= PathFlags.Obsolete;
                    EntityManager.SetComponentData(train, pathOwner);
                    rerouted++;
                }
            }

            m_Reroutes++;
            Mod.log.Info($"Reroute: {rerouted} of {checkedTrains} train(s) had a path over refused track and look for a new one; {leaving} on refused track drive on");
        }

        /// <summary>
        /// RoutePathSystem only recalculates a line segment when its start or end lane changed (it compares
        /// PathTargets), Updated alone is not enough. Clearing the stored start lane plus Updated forces it.
        /// Done for train line segments whose path runs over a changed lane, and for segments without a path
        /// (failed before, may work again). A failed segment shows the game's own warning at the stop.
        /// </summary>
        private void RecalculateFailedTrainLines()
        {
            int count = 0;
            int stale = 0;
            using (NativeArray<Entity> entities = m_RouteSegments.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity segment in entities)
                {
                    Entity route = EntityManager.GetComponentData<Owner>(segment).m_Owner;
                    if (!EntityManager.TryGetComponent(route, out PrefabRef routePrefab)
                        || !EntityManager.TryGetComponent(routePrefab.m_Prefab, out TransportLineData line)
                        || line.m_TransportType != TransportType.Train)
                    {
                        continue;
                    }

                    bool failed = EntityManager.TryGetComponent(segment, out PathInformation info) && info.m_Distance < 0f;

                    // A saved route over track that is restricted for this line (Karl 14.12.: route from
                    // before the restriction, made by an older version) is not recalculated by the game:
                    // the line kept running over the restriction and the checks saw no problem.
                    bool overRestriction = false;
                    if (!failed && EntityManager.HasBuffer<PathElement>(segment))
                    {
                        CarTypes kind = line.m_CargoTransport ? RailBits.CargoTrain : RailBits.PassengerTrain;
                        DynamicBuffer<PathElement> path = EntityManager.GetBuffer<PathElement>(segment, true);
                        for (int i = 0; i < path.Length && !overRestriction; i++)
                        {
                            overRestriction = LaneRefuses(path[i].m_Target, kind);
                        }
                    }

                    if (!failed && !overRestriction)
                    {
                        continue;
                    }

                    if (overRestriction)
                    {
                        stale++;
                    }

                    Game.Routes.PathTargets targets = EntityManager.GetComponentData<Game.Routes.PathTargets>(segment);
                    targets.m_StartLane = Entity.Null;
                    EntityManager.SetComponentData(segment, targets);
                    if (!EntityManager.HasComponent<Updated>(segment))
                    {
                        EntityManager.AddComponent<Updated>(segment);
                    }

                    count++;
                }
            }

            if (count != 0)
            {
                Mod.log.Info($"After load: {count} train line segment(s) recalculate their route ({count - stale} failed, {stale} over track restricted for them)");
            }
        }

        private void RecalculateTrainLines(HashSet<Entity> changedLanes)
        {
            int count = 0;
            using (NativeArray<Entity> entities = m_RouteSegments.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity segment in entities)
                {
                    Entity route = EntityManager.GetComponentData<Owner>(segment).m_Owner;
                    if (!EntityManager.TryGetComponent(route, out PrefabRef routePrefab)
                        || !EntityManager.TryGetComponent(routePrefab.m_Prefab, out TransportLineData line)
                        || line.m_TransportType != TransportType.Train
                        || !EntityManager.HasBuffer<PathElement>(segment))
                    {
                        continue;
                    }

                    DynamicBuffer<PathElement> path = EntityManager.GetBuffer<PathElement>(segment, true);
                    bool affected = path.Length == 0;
                    for (int i = 0; i < path.Length && !affected; i++)
                    {
                        affected = changedLanes.Contains(path[i].m_Target);
                    }

                    if (!affected)
                    {
                        continue;
                    }

                    Game.Routes.PathTargets targets = EntityManager.GetComponentData<Game.Routes.PathTargets>(segment);
                    targets.m_StartLane = Entity.Null;
                    EntityManager.SetComponentData(segment, targets);
                    if (!EntityManager.HasComponent<Updated>(segment))
                    {
                        EntityManager.AddComponent<Updated>(segment);
                    }

                    count++;
                }
            }

            if (count != 0)
            {
                Mod.log.Info($"{count} train line segment(s) over the changed track recalculate their route");
            }
        }

        public CarTypes KindOf(Entity train) =>
            EntityManager.HasComponent<Game.Vehicles.CargoTransport>(train) ? RailBits.CargoTrain : RailBits.PassengerTrain;

        /// <summary>True when the train stands on a lane refused for its kind (front or rear bogie).</summary>
        public bool IsOnRefusedLane(Entity train, CarTypes kind)
        {
            if (!EntityManager.TryGetComponent(train, out Game.Vehicles.TrainCurrentLane current))
            {
                return false;
            }

            return LaneRefuses(current.m_Front.m_Lane, kind) || LaneRefuses(current.m_Rear.m_Lane, kind);
        }

        /// <summary>True when the train's planned way (path elements and lanes reserved ahead) runs over a lane
        /// whose segment refuses this kind of train.</summary>
        public bool PathRefused(Entity train, CarTypes kind, out Entity refusedLane)
        {
            refusedLane = Entity.Null;
            if (EntityManager.HasBuffer<PathElement>(train))
            {
                DynamicBuffer<PathElement> path = EntityManager.GetBuffer<PathElement>(train, true);
                for (int i = 0; i < path.Length; i++)
                {
                    if (LaneRefuses(path[i].m_Target, kind))
                    {
                        refusedLane = path[i].m_Target;
                        return true;
                    }
                }
            }

            if (EntityManager.HasBuffer<Game.Vehicles.TrainNavigationLane>(train))
            {
                DynamicBuffer<Game.Vehicles.TrainNavigationLane> ahead = EntityManager.GetBuffer<Game.Vehicles.TrainNavigationLane>(train, true);
                for (int i = 0; i < ahead.Length; i++)
                {
                    if (LaneRefuses(ahead[i].m_Lane, kind))
                    {
                        refusedLane = ahead[i].m_Lane;
                        return true;
                    }
                }
            }

            return false;
        }

        public bool LaneRefuses(Entity lane, CarTypes kind) =>
            lane != Entity.Null
            && EntityManager.TryGetComponent(lane, out Owner owner)
            && m_Segments.TryGetValue(owner.m_Owner, out RailAccess access)
            && (RailBits.Refused(access) & kind) != 0;

        public bool HasTrainTrack(Entity segment) => CountTrainLanes(segment) != 0;

        private int CountTrainLanes(Entity segment)
        {
            if (!EntityManager.HasBuffer<Game.Net.SubLane>(segment))
            {
                return 0;
            }

            int count = 0;
            DynamicBuffer<Game.Net.SubLane> subLanes = EntityManager.GetBuffer<Game.Net.SubLane>(segment, true);
            for (int i = 0; i < subLanes.Length; i++)
            {
                if (IsTrainLane(subLanes[i].m_SubLane))
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>A track lane of type Train (not tram/subway), not shared with cars.</summary>
        public bool IsTrainLane(Entity lane)
        {
            if (!EntityManager.HasComponent<Game.Net.TrackLane>(lane)
                || EntityManager.HasComponent<Game.Net.CarLane>(lane)
                || !EntityManager.HasComponent<Game.Net.Lane>(lane)
                || !EntityManager.TryGetComponent(lane, out PrefabRef prefab))
            {
                return false;
            }

            return EntityManager.TryGetComponent(prefab.m_Prefab, out TrackLaneData data)
                && (data.m_TrackTypes & Game.Net.TrackTypes.Train) != 0;
        }
    }
}
