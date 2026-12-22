// Rail Restrictions for Cities: Skylines II
// Copyright (C) 2026 CityGecko
// Licensed under the GNU General Public License v3 or later. See LICENSE.

using System;
using System.Collections.Generic;
using Colossal.Entities;
using Game;
using Game.Common;
using Game.Pathfind;
using Game.Prefabs;
using Game.Rendering;
using Game.Routes;
using Game.Tools;
using Game.UI;
using Game.Vehicles;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RailRestrictions.Systems
{
    /// <summary>One problem found by the checks, with a place to jump to.</summary>
    public sealed class RailFinding
    {
        public string Key;
        public Message Message;
        public float3 Position;
        public bool Warning;

        /// <summary>
        /// All restricted stretches on the best way, one point each (Karl 14.12.: show every cause, not only
        /// the first). Empty when the finding has a single place (<see cref="Position"/>).
        /// </summary>
        public List<float3> Places = new List<float3>();

        /// <summary>Which place "Jump to" shows next (0-based).</summary>
        public int Next;

        /// <summary>In the game's language.</summary>
        public string Text => Message.Text;
    }

    /// <summary>
    /// Checks the train network for problems caused by restrictions (Karl 13.12.: messages with jump-to).
    /// Builds a graph of all train track lanes (lanes join where they share a path node) twice: without
    /// restrictions and for each kind of train with its refused lanes left out. Off-map links between
    /// outside connections are connection lanes and never part of the graph. Direction is ignored (no
    /// false alarms on single track with passing loops). A problem is reported only when the network
    /// without restrictions would work, so restrictions are the cause.
    ///
    /// - Outside connection: no station of a kind and no other outside connection reachable.
    /// - Train line: no depot and no outside connection reachable for the line's kind.
    /// - Train line: a section without a route (the game's "pathfinding failed").
    /// - Train line: a section that leaves the map at one outside connection and comes back at another.
    /// - Short restricted piece between two junctions that cuts a crossing track of the refused kind.
    /// </summary>
    public partial class RailCheckSystem : GameSystemBase
    {
        private const float IntervalSeconds = 10f;

        private TrackRestrictionSystem m_Restrictions;
        private NameSystem m_NameSystem;
        private EntityQuery m_TrainLanes;
        private EntityQuery m_Routes;
        private EntityQuery m_OutsideObjects;
        private EntityQuery m_ConnectionLanes;

        private List<RailFinding> m_Findings = new List<RailFinding>();
        private Dictionary<string, int> m_JumpSteps = new Dictionary<string, int>();
        private HashSet<string> m_LoggedKeys = new HashSet<string>();
        private float m_NextRun;
        private int m_Version;

        public IReadOnlyList<RailFinding> Findings => m_Findings;

        /// <summary>Changes whenever the list changes (dropdown in the options refreshes).</summary>
        public int Version => m_Version;

        /// <summary>Messages are resolved when shown: a new version makes the window read them again.</summary>
        private void OnLanguageChanged() => m_Version++;

        protected override void OnDestroy()
        {
            var manager = Game.SceneFlow.GameManager.instance?.localizationManager;
            if (manager != null)
            {
                manager.onActiveDictionaryChanged -= OnLanguageChanged;
            }

            base.OnDestroy();
        }

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Restrictions = World.GetOrCreateSystemManaged<TrackRestrictionSystem>();
            m_NameSystem = World.GetOrCreateSystemManaged<NameSystem>();
            Game.SceneFlow.GameManager.instance.localizationManager.onActiveDictionaryChanged += OnLanguageChanged;

            m_TrainLanes = GetEntityQuery(new EntityQueryDesc
            {
                All = new[]
                {
                    ComponentType.ReadOnly<Game.Net.Lane>(),
                    ComponentType.ReadOnly<Game.Net.TrackLane>(),
                    ComponentType.ReadOnly<Owner>(),
                },
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() },
            });

            m_ConnectionLanes = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Game.Net.Lane>(), ComponentType.ReadOnly<Game.Net.ConnectionLane>(), ComponentType.ReadOnly<Game.Net.Curve>() },
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() },
            });

            m_OutsideObjects = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Game.Objects.OutsideConnection>(), ComponentType.ReadOnly<Game.Objects.Transform>() },
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() },
            });

            m_Routes = GetEntityQuery(new EntityQueryDesc
            {
                All = new[]
                {
                    ComponentType.ReadOnly<Route>(),
                    ComponentType.ReadOnly<TransportLine>(),
                    ComponentType.ReadOnly<RouteWaypoint>(),
                    ComponentType.ReadOnly<RouteSegment>(),
                    ComponentType.ReadOnly<PrefabRef>(),
                },
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() },
            });
        }

        protected override void OnGamePreload(Colossal.Serialization.Entities.Purpose purpose, GameMode mode)
        {
            base.OnGamePreload(purpose, mode);
            m_NextRun = float.MaxValue;
        }

        protected override void OnGameLoadingComplete(Colossal.Serialization.Entities.Purpose purpose, GameMode mode)
        {
            base.OnGameLoadingComplete(purpose, mode);
            m_Findings = new List<RailFinding>();
            m_LoggedKeys.Clear();
            m_Version++;
            m_NextRun = UnityEngine.Time.realtimeSinceStartup + IntervalSeconds;
        }

        protected override void OnUpdate()
        {
            if (UnityEngine.Time.realtimeSinceStartup < m_NextRun)
            {
                return;
            }

            m_NextRun = UnityEngine.Time.realtimeSinceStartup + IntervalSeconds;
            Run(false);
        }

        /// <summary>Runs all checks now; logs new findings (all when forced).</summary>
        public void Run(bool force)
        {
            List<RailFinding> findings;
            try
            {
                findings = Check();
            }
            catch (Exception e)
            {
                Mod.log.Error(e, "Checks failed");
                return;
            }

            var keys = new HashSet<string>();
            bool changed = findings.Count != m_Findings.Count;
            var before = new Dictionary<string, RailFinding>();
            foreach (RailFinding old in m_Findings)
            {
                before[old.Key] = old;
            }

            var steps = new Dictionary<string, int>();
            foreach (RailFinding finding in findings)
            {
                keys.Add(finding.Key);

                // Keep where "Jump to" is in the list of places, and notice moved places (icons follow).
                if (m_JumpSteps.TryGetValue(finding.Key, out int next) && finding.Places.Count > 1)
                {
                    finding.Next = next % finding.Places.Count;
                    steps[finding.Key] = finding.Next;
                }

                if (before.TryGetValue(finding.Key, out RailFinding previous) && !SamePlaces(previous, finding))
                {
                    changed = true;
                }

                if (force || !m_LoggedKeys.Contains(finding.Key))
                {
                    Mod.log.Info($"Check: {(finding.Warning ? "WARNING" : "info")}: {finding.Message.English}");
                    changed = true;
                }
            }

            foreach (string key in m_LoggedKeys)
            {
                if (!keys.Contains(key))
                {
                    changed = true;
                    break;
                }
            }

            if (force || (changed && findings.Count == 0 && m_LoggedKeys.Count != 0))
            {
                Mod.log.Info($"Checks: {findings.Count} finding(s)");
            }

            m_LoggedKeys = keys;
            m_JumpSteps = steps;
            m_Findings = findings;
            if (changed)
            {
                m_Version++;
            }
        }

        /// <summary>Moves the camera to the finding.</summary>
        private static bool SamePlaces(RailFinding a, RailFinding b)
        {
            if (!a.Position.Equals(b.Position) || a.Places.Count != b.Places.Count)
            {
                return false;
            }

            for (int i = 0; i < a.Places.Count; i++)
            {
                if (!a.Places[i].Equals(b.Places[i]))
                {
                    return false;
                }
            }

            return true;
        }

        public void JumpTo(int index)
        {
            if (index < 0 || index >= m_Findings.Count)
            {
                return;
            }

            CameraUpdateSystem camera = World.GetExistingSystemManaged<CameraUpdateSystem>();
            if (camera == null || camera.gamePlayController == null)
            {
                return;
            }

            if (camera.orbitCameraController != null && (object)camera.activeCameraController == camera.orbitCameraController)
            {
                camera.orbitCameraController.followedEntity = Entity.Null;
                camera.gamePlayController.TryMatchPosition(camera.orbitCameraController);
                camera.activeCameraController = camera.gamePlayController;
            }

            RailFinding finding = m_Findings[index];
            float3 target = finding.Position;
            string step = string.Empty;
            if (finding.Places.Count > 1)
            {
                int n = finding.Next % finding.Places.Count;
                target = finding.Places[n];
                step = $" ({n + 1} of {finding.Places.Count})";
                finding.Next = n + 1;
                m_JumpSteps[finding.Key] = finding.Next;
                m_Version++;
            }

            camera.gamePlayController.pivot = target;
            Mod.log.Info($"Jump to{step} ({target.x:0}, {target.z:0}): {finding.Message.English}");
        }

        // ---------------------------------------------------------------- graph

        private enum Place : byte
        {
            None,
            PassengerStation,
            CargoStation,
            Depot,
            Outside,
        }

        /// <summary>Union-find over path nodes.</summary>
        private sealed class Graph
        {
            private readonly Dictionary<PathNode, int> m_Index = new Dictionary<PathNode, int>();
            private readonly List<int> m_Parent = new List<int>();

            public int Node(PathNode node)
            {
                if (!m_Index.TryGetValue(node, out int index))
                {
                    index = m_Parent.Count;
                    m_Index.Add(node, index);
                    m_Parent.Add(index);
                }

                return index;
            }

            public int Find(PathNode node) => Root(Node(node));

            public void Join(PathNode a, PathNode b)
            {
                int ra = Root(Node(a));
                int rb = Root(Node(b));
                if (ra != rb)
                {
                    m_Parent[ra] = rb;
                }
            }

            private int Root(int i)
            {
                while (m_Parent[i] != i)
                {
                    m_Parent[i] = m_Parent[m_Parent[i]];
                    i = m_Parent[i];
                }

                return i;
            }
        }

        private struct LaneInfo
        {
            public Entity Lane;
            public Entity Segment;
            public Game.Net.Lane Nodes;
            public Place Place;
            public Entity Outside;
            public bool Twoway;
            public float Length;
            public bool OffMap;
        }

        private sealed class Network
        {
            public Graph Free = new Graph();
            public Graph Passenger = new Graph();
            public Graph Cargo = new Graph();
            public List<LaneInfo> Lanes = new List<LaneInfo>();
            public Dictionary<Entity, int> LaneIndex = new Dictionary<Entity, int>();

            // Directed: lanes leaving a path node (forward from start, backward from end when two-way).
            public Dictionary<PathNode, List<int>> Leaving = new Dictionary<PathNode, List<int>>();

            // Lanes by their middle node (stops attach there).
            public Dictionary<PathNode, List<int>> ByMiddle = new Dictionary<PathNode, List<int>>();

            public Graph For(CarTypes kind) => kind == RailBits.CargoTrain ? Cargo : Passenger;
        }

        private Network Build()
        {
            var net = new Network();
            using (NativeArray<Entity> lanes = m_TrainLanes.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity lane in lanes)
                {
                    if (!m_Restrictions.IsTrainLane(lane))
                    {
                        continue;
                    }

                    Game.Net.Lane nodes = EntityManager.GetComponentData<Game.Net.Lane>(lane);
                    Entity segment = EntityManager.GetComponentData<Owner>(lane).m_Owner;
                    var info = new LaneInfo { Lane = lane, Segment = segment, Nodes = nodes };
                    Classify(ref info);
                    net.LaneIndex[lane] = net.Lanes.Count;
                    info.Twoway = (EntityManager.GetComponentData<Game.Net.TrackLane>(lane).m_Flags & Game.Net.TrackLaneFlags.Twoway) != 0;
                    info.Length = EntityManager.TryGetComponent(lane, out Game.Net.Curve laneCurve) ? math.max(0.1f, laneCurve.m_Length) : 1f;
                    int laneIndex = net.Lanes.Count;
                    net.Lanes.Add(info);
                    Add(net.Leaving, nodes.m_StartNode, laneIndex);
                    if (info.Twoway)
                    {
                        Add(net.Leaving, nodes.m_EndNode, laneIndex);
                    }

                    Add(net.ByMiddle, nodes.m_MiddleNode.StripCurvePos(), laneIndex);

                    Join(net.Free, nodes);
                    if (!m_Restrictions.LaneRefuses(lane, RailBits.PassengerTrain))
                    {
                        Join(net.Passenger, nodes);
                    }
                    else
                    {
                        Touch(net.Passenger, nodes);
                    }

                    if (!m_Restrictions.LaneRefuses(lane, RailBits.CargoTrain))
                    {
                        Join(net.Cargo, nodes);
                    }
                    else
                    {
                        Touch(net.Cargo, nodes);
                    }
                }
            }

            // Off-map links, only for the directed search (the union-find parts stay inside the city):
            // turnarounds at one outside connection always, links between outside connections when
            // detours are allowed. Trains of a line ending at an outside connection turn there.
            bool detoursAllowed = Mod.Settings != null && !Mod.Settings.BlockOutsideDetours;
            using (NativeArray<Entity> links = m_ConnectionLanes.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity link in links)
                {
                    const Game.Net.ConnectionLaneFlags offMap = Game.Net.ConnectionLaneFlags.Outside | Game.Net.ConnectionLaneFlags.Distance | Game.Net.ConnectionLaneFlags.Track;
                    if ((EntityManager.GetComponentData<Game.Net.ConnectionLane>(link).m_Flags & offMap) != offMap)
                    {
                        continue;
                    }

                    if (m_Restrictions.IsDetourLink(link) && !detoursAllowed)
                    {
                        continue;
                    }

                    Game.Net.Lane nodes = EntityManager.GetComponentData<Game.Net.Lane>(link);
                    int index = net.Lanes.Count;
                    net.Lanes.Add(new LaneInfo { Lane = link, Segment = Entity.Null, Nodes = nodes, Twoway = true, Length = 1f, OffMap = true });
                    Add(net.Leaving, nodes.m_StartNode, index);
                    Add(net.Leaving, nodes.m_EndNode, index);
                }
            }

            return net;
        }

        private static void Add(Dictionary<PathNode, List<int>> map, PathNode node, int lane)
        {
            if (!map.TryGetValue(node, out List<int> list))
            {
                map[node] = list = new List<int>();
            }

            list.Add(lane);
        }

        /// <summary>
        /// Directed search like the pathfinder: one-way lanes only from start to end. The train may leave
        /// the start stop in both directions (it can reverse at a stop). Returns the nodes reached.
        /// kind = 0: no restrictions.
        /// </summary>
        private HashSet<PathNode> Reach(Network net, PathNode[] stop, CarTypes kind)
        {
            var reached = new HashSet<PathNode>();
            var queue = new Queue<PathNode>();
            foreach (PathNode node in stop)
            {
                Enqueue(reached, queue, node);
            }

            foreach (int lane in StopLanes(net, stop))
            {
                if (kind == 0 || !m_Restrictions.LaneRefuses(net.Lanes[lane].Lane, kind))
                {
                    Enqueue(reached, queue, net.Lanes[lane].Nodes.m_StartNode);
                    Enqueue(reached, queue, net.Lanes[lane].Nodes.m_EndNode);
                }
            }

            while (queue.Count != 0)
            {
                PathNode node = queue.Dequeue();
                if (!net.Leaving.TryGetValue(node, out List<int> lanes))
                {
                    continue;
                }

                foreach (int index in lanes)
                {
                    LaneInfo lane = net.Lanes[index];
                    if (kind != 0 && m_Restrictions.LaneRefuses(lane.Lane, kind))
                    {
                        continue;
                    }

                    Enqueue(reached, queue, lane.Nodes.m_StartNode.Equals(node) ? lane.Nodes.m_EndNode : lane.Nodes.m_StartNode);
                }
            }

            return reached;
        }

        /// <summary>
        /// Dijkstra over the directed track where a refused lane costs very much: finds the way that needs
        /// the fewest restrictions lifted (the cause, Karl 13.12.), and returns its refused segments in
        /// driving order.
        /// </summary>
        private int RefusedOnBestWay(Network net, PathNode[] from, PathNode[] to, CarTypes kind, List<Entity> refusedSegments)
        {
            var targets = new HashSet<PathNode>(to);
            foreach (int index in StopLanes(net, to))
            {
                targets.Add(net.Lanes[index].Nodes.m_StartNode);
                if (net.Lanes[index].Twoway)
                {
                    targets.Add(net.Lanes[index].Nodes.m_EndNode);
                }
            }

            var starts = new List<PathNode>(from);
            foreach (int index in StopLanes(net, from))
            {
                starts.Add(net.Lanes[index].Nodes.m_StartNode);
                starts.Add(net.Lanes[index].Nodes.m_EndNode);
            }

            return RefusedOnBestWay(net, starts, targets, kind, refusedSegments);
        }

        private int RefusedOnBestWay(Network net, List<PathNode> from, HashSet<PathNode> targets, CarTypes kind, List<Entity> refusedSegments)
        {
            var distance = new Dictionary<PathNode, float>();
            var via = new Dictionary<PathNode, (PathNode prev, int lane)>();
            var open = new SortedSet<(float d, ulong id, PathNode node)>(Comparer<(float d, ulong id, PathNode node)>.Create((x, y) =>
                x.d != y.d ? x.d.CompareTo(y.d) : x.id.CompareTo(y.id)));
            ulong counter = 0;

            void Push(PathNode node, float d, PathNode prev, int lane)
            {
                if (distance.TryGetValue(node, out float known) && known <= d)
                {
                    return;
                }

                distance[node] = d;
                if (lane >= 0)
                {
                    via[node] = (prev, lane);
                }

                open.Add((d, counter++, node));
            }

            foreach (PathNode node in from)
            {
                Push(node, 0f, default, -1);
            }

            PathNode found = default;
            bool reached = false;
            while (open.Count != 0)
            {
                var item = open.Min;
                open.Remove(item);
                if (item.d > distance[item.node])
                {
                    continue;
                }

                if (targets.Contains(item.node))
                {
                    found = item.node;
                    reached = true;
                    break;
                }

                if (!net.Leaving.TryGetValue(item.node, out List<int> lanes))
                {
                    continue;
                }

                foreach (int index in lanes)
                {
                    LaneInfo lane = net.Lanes[index];
                    PathNode next = lane.Nodes.m_StartNode.Equals(item.node) ? lane.Nodes.m_EndNode : lane.Nodes.m_StartNode;
                    // A refused lane costs like 1000 km: the way crossing the fewest restrictions wins.
                    float cost = lane.Length + (m_Restrictions.LaneRefuses(lane.Lane, kind) ? 1000000f : 0f);
                    Push(next, item.d + cost, item.node, index);
                }
            }

            if (!reached)
            {
                return 0;
            }

            // Walk back and collect the refused segments, from the start on.
            PathNode current = found;
            for (int guard = 0; guard < 100000 && via.TryGetValue(current, out var step); guard++)
            {
                Entity owner = net.Lanes[step.lane].Segment;
                if (owner != Entity.Null && m_Restrictions.LaneRefuses(net.Lanes[step.lane].Lane, kind) && !refusedSegments.Contains(owner))
                {
                    refusedSegments.Insert(0, owner);
                }

                current = step.prev;
            }

            return refusedSegments.Count;
        }

        private static void Enqueue(HashSet<PathNode> reached, Queue<PathNode> queue, PathNode node)
        {
            if (reached.Add(node))
            {
                queue.Enqueue(node);
            }
        }

        /// <summary>Track lanes a stop lane is attached to (at their middle node, or sharing a node).</summary>
        private static List<int> StopLanes(Network net, PathNode[] stop)
        {
            var result = new List<int>();
            foreach (PathNode node in stop)
            {
                if (net.ByMiddle.TryGetValue(node.StripCurvePos(), out List<int> lanes))
                {
                    result.AddRange(lanes);
                }

                if (net.Leaving.TryGetValue(node, out lanes))
                {
                    result.AddRange(lanes);
                }
            }

            return result;
        }

        /// <summary>True when the reached nodes let a train enter one of the target stop's lanes.</summary>
        private static bool Enters(Network net, HashSet<PathNode> reached, PathNode[] stop)
        {
            foreach (PathNode node in stop)
            {
                if (reached.Contains(node))
                {
                    return true;
                }
            }

            foreach (int index in StopLanes(net, stop))
            {
                LaneInfo lane = net.Lanes[index];
                if (reached.Contains(lane.Nodes.m_StartNode) || (lane.Twoway && reached.Contains(lane.Nodes.m_EndNode)))
                {
                    return true;
                }
            }

            return false;
        }

        // Stop and connection lanes attach to a track lane at its middle node (with a curve position).
        private static void Join(Graph graph, Game.Net.Lane nodes)
        {
            graph.Join(nodes.m_StartNode, nodes.m_EndNode);
            graph.Join(nodes.m_StartNode, nodes.m_MiddleNode.StripCurvePos());
        }

        private static void Touch(Graph graph, Game.Net.Lane nodes)
        {
            graph.Node(nodes.m_StartNode);
            graph.Node(nodes.m_EndNode);
            graph.Node(nodes.m_MiddleNode.StripCurvePos());
        }

        /// <summary>What the lane belongs to: station, depot, outside connection (by its owner chain).</summary>
        private void Classify(ref LaneInfo info)
        {
            Entity segment = info.Segment;
            if (EntityManager.HasComponent<Game.Net.Edge>(segment))
            {
                Game.Net.Edge edge = EntityManager.GetComponentData<Game.Net.Edge>(segment);
                if (m_Restrictions.IsOutsideNode(edge.m_Start) || m_Restrictions.IsOutsideNode(edge.m_End))
                {
                    info.Place = Place.Outside;
                    info.Outside = m_Restrictions.IsOutsideNode(edge.m_Start) ? edge.m_Start : edge.m_End;
                    return;
                }
            }
            else if (m_Restrictions.IsOutsideNode(segment))
            {
                info.Place = Place.Outside;
                info.Outside = segment;
                return;
            }

            Entity top = segment;
            for (int i = 0; i < 4 && EntityManager.TryGetComponent(top, out Owner owner) && owner.m_Owner != Entity.Null; i++)
            {
                top = owner.m_Owner;
            }

            if (EntityManager.HasComponent<Game.Buildings.CargoTransportStation>(top))
            {
                info.Place = Place.CargoStation;
            }
            else if (EntityManager.HasComponent<Game.Buildings.TransportStation>(top))
            {
                info.Place = Place.PassengerStation;
            }
            else if (EntityManager.HasComponent<Game.Buildings.TransportDepot>(top)
                && EntityManager.TryGetComponent(top, out PrefabRef prefab)
                && EntityManager.TryGetComponent(prefab.m_Prefab, out TransportDepotData depot)
                && depot.m_TransportType == TransportType.Train)
            {
                info.Place = Place.Depot;
            }
        }

        // ---------------------------------------------------------------- checks

        private List<RailFinding> Check()
        {
            var findings = new List<RailFinding>();
            if (m_Restrictions.Segments.Count == 0 && (Mod.Settings == null || Mod.Settings.BlockOutsideDetours))
            {
                return findings;
            }

            Network net = Build();
            if (m_Restrictions.Segments.Count != 0)
            {
                CheckOutsideConnections(net, findings);
                CheckCrossingPieces(findings);
            }

            CheckLines(net, findings);
            return findings;
        }

        private void CheckOutsideConnections(Network net, List<RailFinding> findings)
        {
            // Roots per graph that contain a place of the given kind.
            var outsideLanes = new Dictionary<Entity, List<LaneInfo>>();
            foreach (LaneInfo lane in net.Lanes)
            {
                if (lane.Place == Place.Outside)
                {
                    if (!outsideLanes.TryGetValue(lane.Outside, out List<LaneInfo> list))
                    {
                        outsideLanes[lane.Outside] = list = new List<LaneInfo>();
                    }

                    list.Add(lane);
                }
            }

            foreach (KeyValuePair<Entity, List<LaneInfo>> pair in outsideLanes)
            {
                foreach (CarTypes kind in new[] { RailBits.PassengerTrain, RailBits.CargoTrain })
                {
                    Place station = kind == RailBits.CargoTrain ? Place.CargoStation : Place.PassengerStation;
                    if (!Reaches(net, net.Free, pair.Key, pair.Value, station)
                        || Reaches(net, net.For(kind), pair.Key, pair.Value, station))
                    {
                        continue;
                    }

                    Entity node = pair.Key;
                    float3 position = EntityManager.GetComponentData<Game.Net.Node>(node).m_Position;
                    Message where = Message.Of("JUMP_OUTSIDE");
                    var cause = new List<Entity>();
                    var places = new List<float3>();
                    OutsideCause(net, node, pair.Value, station, kind, cause);
                    int stretches = StretchPlaces(cause, places);
                    if (places.Count != 0)
                    {
                        // Every restricted stretch on the way in gets an icon; Jump to steps through them (Karl 14.12.).
                        position = places[0];
                        where = stretches > 1 ? Message.Of("JUMP_OUTSIDE_CUT_MANY", stretches) : Message.Of("JUMP_OUTSIDE_CUT");
                    }

                    findings.Add(new RailFinding
                    {
                        Key = $"outside:{node.Index}:{(int)kind}",
                        Message = Message.Of("CHECK_OUTSIDE_" + KindKey(kind), OutsideName(node), where),
                        Position = position,
                        Warning = false,
                        Places = places.Count > 1 ? places : new List<float3>(),
                    });
                }
            }
        }

        /// <summary>Restricted segments on the way into the city that needs the fewest restrictions lifted.</summary>
        private void OutsideCause(Network net, Entity outside, List<LaneInfo> outsideLanes, Place station, CarTypes kind, List<Entity> cause)
        {
            var starts = new List<PathNode>();
            foreach (LaneInfo lane in outsideLanes)
            {
                starts.Add(lane.Nodes.m_StartNode);
                starts.Add(lane.Nodes.m_EndNode);
            }

            var targets = new HashSet<PathNode>();
            foreach (LaneInfo lane in net.Lanes)
            {
                if (lane.Place == station || (lane.Place == Place.Outside && lane.Outside != outside))
                {
                    targets.Add(lane.Nodes.m_StartNode);
                    if (lane.Twoway)
                    {
                        targets.Add(lane.Nodes.m_EndNode);
                    }
                }
            }

            RefusedOnBestWay(net, starts, targets, kind, cause);
        }

        /// <summary>True when the outside lanes share a graph part with a station of the kind or another outside connection.</summary>
        private bool Reaches(Network net, Graph graph, Entity outside, List<LaneInfo> outsideLanes, Place station)
        {
            var roots = new HashSet<int>();
            foreach (LaneInfo lane in outsideLanes)
            {
                roots.Add(graph.Find(lane.Nodes.m_StartNode));
                roots.Add(graph.Find(lane.Nodes.m_EndNode));
            }

            foreach (LaneInfo lane in net.Lanes)
            {
                bool target = lane.Place == station || (lane.Place == Place.Outside && lane.Outside != outside);
                if (target && (roots.Contains(graph.Find(lane.Nodes.m_StartNode)) || roots.Contains(graph.Find(lane.Nodes.m_EndNode))))
                {
                    return true;
                }
            }

            return false;
        }

        private void CheckLines(Network net, List<RailFinding> findings)
        {
            bool detoursAllowed = Mod.Settings != null && !Mod.Settings.BlockOutsideDetours;
            using (NativeArray<Entity> routes = m_Routes.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity route in routes)
                {
                    Entity prefab = EntityManager.GetComponentData<PrefabRef>(route).m_Prefab;
                    if (!EntityManager.TryGetComponent(prefab, out TransportLineData line) || line.m_TransportType != TransportType.Train)
                    {
                        continue;
                    }

                    CarTypes kind = line.m_CargoTransport ? RailBits.CargoTrain : RailBits.PassengerTrain;
                    DynamicBuffer<RouteWaypoint> waypoints = EntityManager.GetBuffer<RouteWaypoint>(route, true);
                    DynamicBuffer<RouteSegment> segments = EntityManager.GetBuffer<RouteSegment>(route, true);
                    Message name = LineName(route);
                    var lineLanes = new List<LaneInfo>();

                    for (int i = 0; i < segments.Length; i++)
                    {
                        Entity segment = segments[i].m_Segment;
                        float3 position = WaypointPosition(waypoints, i);
                        if (EntityManager.TryGetComponent(segment, out PathInformation info) && info.m_Distance < 0f)
                        {
                            var places = new List<float3>();
                            bool cause = Diagnose(net, segment, kind, out Message why, out float3 cut, places);
                            findings.Add(new RailFinding
                            {
                                Key = $"linefail:{route.Index}:{i}",
                                Message = Message.Of("CHECK_LINE_FAILED", name, i + 1, why),
                                Position = cause && !cut.Equals(default) ? cut : position,
                                Warning = true,
                                Places = cause ? places : new List<float3>(),
                            });
                        }

                        if (!EntityManager.HasBuffer<PathElement>(segment))
                        {
                            continue;
                        }

                        DynamicBuffer<PathElement> path = EntityManager.GetBuffer<PathElement>(segment, true);
                        bool offMap = false;
                        for (int j = 0; j < path.Length; j++)
                        {
                            Entity target = path[j].m_Target;
                            if (net.LaneIndex.TryGetValue(target, out int index))
                            {
                                lineLanes.Add(net.Lanes[index]);
                            }
                            else if (m_Restrictions.IsDetourLink(target))
                            {
                                offMap = true;
                            }
                        }

                        if (offMap && detoursAllowed)
                        {
                            var places = new List<float3>();
                            bool cause = Diagnose(net, segment, kind, out Message why, out float3 cut, places);
                            findings.Add(new RailFinding
                            {
                                Key = $"linedetour:{route.Index}:{i}",
                                Message = Message.Of("CHECK_LINE_DETOUR", name, i + 1, why),
                                Position = cause && !cut.Equals(default) ? cut : position,
                                Warning = cause,
                                Places = cause ? places : new List<float3>(),
                            });
                        }
                    }

                    if (lineLanes.Count != 0 && m_Restrictions.Segments.Count != 0
                        && ReachesDepot(net, net.Free, lineLanes) && !ReachesDepot(net, net.For(kind), lineLanes))
                    {
                        findings.Add(new RailFinding
                        {
                            Key = $"linedepot:{route.Index}",
                            Message = Message.Of("CHECK_LINE_DEPOT_" + KindKey(kind), name),
                            Position = WaypointPosition(waypoints, 0),
                            Warning = true,
                        });
                    }
                }
            }
        }

        private readonly HashSet<Entity> m_LoggedUnknownLanes = new HashSet<Entity>();

        /// <summary>
        /// Why a line section has no way inside the city: looks at the lanes at both stops (PathTargets;
        /// these are stop or connection lanes, joined to the track at a path node). Returns true when
        /// restricted track is the cause; then cut is the middle of a refused segment next to the start.
        /// </summary>
        private bool Diagnose(Network net, Entity segment, CarTypes kind, out Message why, out float3 cut, List<float3> places)
        {
            cut = default;
            if (!EntityManager.TryGetComponent(segment, out Game.Routes.PathTargets targets)
                || !TryNodes(targets.m_StartLane, out PathNode[] a)
                || !TryNodes(targets.m_EndLane, out PathNode[] b))
            {
                why = Message.Of("WHY_STOPS_NOT_FOUND");
                return false;
            }

            if (!Connected(net.Free, a, b))
            {
                LogUnknown(net, targets.m_StartLane, a);
                LogUnknown(net, targets.m_EndLane, b);
                why = Message.Of("WHY_NOT_CONNECTED");
                return false;
            }

            // Directed search, like the pathfinder.
            bool freeWay = Enters(net, Reach(net, a, 0), b);
            HashSet<PathNode> reachedKind = Reach(net, a, kind);
            bool kindWay = Enters(net, reachedKind, b);
            LogOnce($"Check: {segment}: start lanes {StopLanes(net, a).Count}, end lanes {StopLanes(net, b).Count}, directed way without restrictions {freeWay}, for {KindName(kind)} trains {kindWay}");
            if (kindWay)
            {
                why = Message.Of("WHY_GAME_FINDS_NONE_" + KindKey(kind));
                return false;
            }

            Graph graph = net.For(kind);
            if (!freeWay)
            {
                why = Connected(graph, a, b) || Connected(net.Free, a, b)
                    ? Message.Of("WHY_TRACK_LAYOUT")
                    : Message.Of("WHY_NOT_CONNECTED");
                return false;
            }

            // The cause: the restricted pieces on the way that needs the fewest of them lifted.
            var cause = new List<Entity>();
            RefusedOnBestWay(net, a, b, kind, cause);
            if (cause.Count != 0 && EntityManager.TryGetComponent(cause[0], out Game.Net.Curve curve))
            {
                cut = Colossal.Mathematics.MathUtils.Position(curve.m_Bezier, 0.5f);
                var names = new List<string>();
                foreach (Entity piece in cause)
                {
                    string at = EntityManager.TryGetComponent(piece, out Game.Net.Curve pc)
                        ? $" at ({Colossal.Mathematics.MathUtils.Position(pc.m_Bezier, 0.5f).x:0}, {Colossal.Mathematics.MathUtils.Position(pc.m_Bezier, 0.5f).z:0})"
                        : string.Empty;
                    names.Add($"{piece} ({(m_Restrictions.Segments.TryGetValue(piece, out RailAccess access) ? access.ToString() : "?")}){at}");
                }

                LogOnce($"Check: {segment}: restricted pieces on the best way: {string.Join(", ", names)}");
            }

            int stretches = StretchPlaces(cause, places);
            why = stretches <= 1
                ? Message.Of("WHY_CUT_" + KindKey(kind))
                : Message.Of("WHY_CUT_MANY_" + KindKey(kind), stretches);
            return true;
        }

        /// <summary>
        /// Counts stretches (junction to junction, what one click sets), not segments, and adds one point
        /// per stretch (middle of its first piece on the way).
        /// </summary>
        private int StretchPlaces(List<Entity> cause, List<float3> places)
        {
            int stretches = 0;
            var seen = new HashSet<Entity>();
            foreach (Entity piece in cause)
            {
                if (seen.Contains(piece))
                {
                    continue;
                }

                stretches++;
                if (EntityManager.TryGetComponent(piece, out Game.Net.Curve pieceCurve))
                {
                    places.Add(Colossal.Mathematics.MathUtils.Position(pieceCurve.m_Bezier, 0.5f));
                }

                foreach (Entity part in m_Restrictions.CollectStretch(piece))
                {
                    seen.Add(part);
                }
            }

            return stretches;
        }

        private readonly HashSet<string> m_LoggedLines = new HashSet<string>();

        private void LogOnce(string text)
        {
            if (m_LoggedLines.Add(text))
            {
                Mod.log.Info(text);
            }
        }

        private bool TryNodes(Entity lane, out PathNode[] nodes)
        {
            nodes = null;
            if (lane == Entity.Null || !EntityManager.TryGetComponent(lane, out Game.Net.Lane data))
            {
                return false;
            }

            nodes = new[]
            {
                data.m_StartNode, data.m_EndNode, data.m_MiddleNode.StripCurvePos(),
                data.m_StartNode.StripCurvePos(), data.m_EndNode.StripCurvePos(),
            };
            return true;
        }

        private void LogUnknown(Network net, Entity lane, PathNode[] nodes)
        {
            if (net.LaneIndex.ContainsKey(lane) || !m_LoggedUnknownLanes.Add(lane))
            {
                return;
            }

            var types = new List<string>();
            foreach (ComponentType type in EntityManager.GetComponentTypes(lane, Allocator.Temp))
            {
                types.Add(type.GetManagedType()?.Name ?? type.ToString());
            }

            Mod.log.Info($"Check: stop lane {lane} is no train track lane, components: {string.Join(", ", types)}");
        }

        private static bool Connected(Graph graph, PathNode[] a, PathNode[] b)
        {
            var roots = new HashSet<int>();
            foreach (PathNode node in a)
            {
                roots.Add(graph.Find(node));
            }

            foreach (PathNode node in b)
            {
                if (roots.Contains(graph.Find(node)))
                {
                    return true;
                }
            }

            return false;
        }

        private bool ReachesDepot(Network net, Graph graph, List<LaneInfo> lineLanes)
        {
            var roots = new HashSet<int>();
            foreach (LaneInfo lane in lineLanes)
            {
                roots.Add(graph.Find(lane.Nodes.m_StartNode));
                roots.Add(graph.Find(lane.Nodes.m_EndNode));
            }

            foreach (LaneInfo lane in net.Lanes)
            {
                if ((lane.Place == Place.Depot || lane.Place == Place.Outside)
                    && (roots.Contains(graph.Find(lane.Nodes.m_StartNode)) || roots.Contains(graph.Find(lane.Nodes.m_EndNode))))
                {
                    return true;
                }
            }

            return false;
        }

        private void CheckCrossingPieces(List<RailFinding> findings)
        {
            foreach (KeyValuePair<Entity, RailAccess> pair in m_Restrictions.Segments)
            {
                Entity segment = pair.Key;
                if (!EntityManager.Exists(segment) || EntityManager.HasComponent<Deleted>(segment)
                    || !EntityManager.HasComponent<Game.Net.Edge>(segment) || !m_Restrictions.IsCrossingPiece(segment))
                {
                    continue;
                }

                CarTypes refused = RailBits.Refused(pair.Value);
                Game.Net.Edge edge = EntityManager.GetComponentData<Game.Net.Edge>(segment);
                if (!OtherAllows(edge.m_Start, segment, refused) || !OtherAllows(edge.m_End, segment, refused))
                {
                    continue;
                }

                Game.Net.Curve curve = EntityManager.GetComponentData<Game.Net.Curve>(segment);
                findings.Add(new RailFinding
                {
                    Key = $"crossing:{segment.Index}",
                    Message = Message.Of(pair.Value == RailAccess.CargoOnly ? "CHECK_CROSSING_CARGO" : "CHECK_CROSSING_PASSENGER"),
                    Position = Colossal.Mathematics.MathUtils.Position(curve.m_Bezier, 0.5f),
                    Warning = true,
                });
            }
        }

        /// <summary>True when another train segment at the node allows the kind.</summary>
        private bool OtherAllows(Entity node, Entity self, CarTypes kind)
        {
            if (!EntityManager.HasBuffer<Game.Net.ConnectedEdge>(node))
            {
                return false;
            }

            DynamicBuffer<Game.Net.ConnectedEdge> edges = EntityManager.GetBuffer<Game.Net.ConnectedEdge>(node, true);
            for (int i = 0; i < edges.Length; i++)
            {
                Entity other = edges[i].m_Edge;
                if (other == self || EntityManager.HasComponent<Deleted>(other))
                {
                    continue;
                }

                bool refuses = m_Restrictions.Segments.TryGetValue(other, out RailAccess access) && (RailBits.Refused(access) & kind) != 0;
                if (!refuses && HasTrainLane(other))
                {
                    return true;
                }
            }

            return false;
        }

        private bool HasTrainLane(Entity segment)
        {
            if (!EntityManager.HasBuffer<Game.Net.SubLane>(segment))
            {
                return false;
            }

            DynamicBuffer<Game.Net.SubLane> lanes = EntityManager.GetBuffer<Game.Net.SubLane>(segment, true);
            for (int i = 0; i < lanes.Length; i++)
            {
                if (m_Restrictions.IsTrainLane(lanes[i].m_SubLane))
                {
                    return true;
                }
            }

            return false;
        }

        // ---------------------------------------------------------------- names

        private float3 WaypointPosition(DynamicBuffer<RouteWaypoint> waypoints, int index)
        {
            if (index < waypoints.Length && EntityManager.TryGetComponent(waypoints[index].m_Waypoint, out Position position))
            {
                return position.m_Position;
            }

            return default;
        }

        private Message LineName(Entity route)
        {
            Message number = EntityManager.TryGetComponent(route, out RouteNumber routeNumber)
                ? Message.Of("LINE_NAME", routeNumber.m_Number)
                : Message.Of("LINE_NAME_NO_NUMBER");
            return m_NameSystem.TryGetCustomName(route, out string custom) && !string.IsNullOrEmpty(custom)
                ? Message.Literal("{0} \"{1}\"", number, custom)
                : number;
        }

        /// <summary>Name of the outside connection object nearest to the node (the town name the game shows).</summary>
        private string OutsideName(Entity node)
        {
            float3 position = EntityManager.GetComponentData<Game.Net.Node>(node).m_Position;
            Entity best = Entity.Null;
            float bestDistance = 500f;
            using (NativeArray<Entity> objects = m_OutsideObjects.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity candidate in objects)
                {
                    float distance = math.distance(EntityManager.GetComponentData<Game.Objects.Transform>(candidate).m_Position, position);
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        best = candidate;
                    }
                }
            }

            if (best != Entity.Null)
            {
                try
                {
                    string name = m_NameSystem.GetRenderedLabelName(best);
                    if (!string.IsNullOrEmpty(name) && !name.StartsWith("Assets.", StringComparison.Ordinal))
                    {
                        return name;
                    }
                }
                catch (Exception)
                {
                }
            }

            return $"#{node.Index}";
        }

        private static string KindName(CarTypes kind) => kind == RailBits.CargoTrain ? "cargo" : "passenger";

        private static string KindKey(CarTypes kind) => kind == RailBits.CargoTrain ? "CARGO" : "PASSENGER";
    }
}
