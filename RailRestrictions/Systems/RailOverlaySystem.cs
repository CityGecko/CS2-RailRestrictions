// Rail Restrictions for Cities: Skylines II
// Copyright (C) 2026 CityGecko
// Licensed under the GNU General Public License v3 or later. See LICENSE.

using Colossal.Entities;
using System.Collections.Generic;
using Game;
using Game.Common;
using Game.Pathfind;
using Game.Rendering;
using Unity.Entities;
using Unity.Jobs;
using UnityEngine;

namespace RailRestrictions.Systems
{
    /// <summary>
    /// Shows restricted segments as a coloured line over the track: green = passenger only,
    /// blue = cargo only by default; colour, opacity and width are options. Protected tracks (red)
    /// only show under the cursor while the tool is on. On/off with the option "Show restricted tracks".
    /// </summary>
    public partial class RailOverlaySystem : GameSystemBase
    {
        // Colours, opacity and width come from the options (Display).
        public static readonly Color DefaultPassenger = new Color(0.2f, 0.85f, 0.25f);
        public static readonly Color DefaultCargo = new Color(0.2f, 0.45f, 1f);

        public static readonly Color BothColor = new Color(0.5f, 0.5f, 0.5f, 0.35f);
        public static readonly Color HoverOutline = new Color(1f, 1f, 1f, 0.95f);
        private const float HoverOutlineWidth = 1.2f;
        public static readonly Color ProtectedColor = new Color(1f, 0.2f, 0.2f, 0.75f);

        private OverlayRenderSystem m_OverlayRenderSystem;
        private TrackRestrictionSystem m_Restrictions;
        private RailRestrictionToolSystem m_Tool;
        private Game.Tools.ToolSystem m_ToolSystem;
        private readonly HashSet<Entity> m_HoverSet = new HashSet<Entity>();

        protected override void OnCreate()
        {
            base.OnCreate();
            m_OverlayRenderSystem = World.GetOrCreateSystemManaged<OverlayRenderSystem>();
            m_Restrictions = World.GetOrCreateSystemManaged<TrackRestrictionSystem>();
            m_Tool = World.GetOrCreateSystemManaged<RailRestrictionToolSystem>();
            m_ToolSystem = World.GetOrCreateSystemManaged<Game.Tools.ToolSystem>();
        }

        protected override void OnUpdate()
        {
            // With the track tool on, the restrictions are always shown, plus the stretch under the cursor.
            bool toolOn = m_ToolSystem.activeTool == m_Tool;
            bool showRestrictions = toolOn || (Mod.Settings != null && Mod.Settings.ShowOverlay);
            if ((!showRestrictions || m_Restrictions.Segments.Count == 0) && !(toolOn && m_Tool.HoverStretch.Count != 0))
            {
                return;
            }

            OverlayRenderSystem.Buffer buffer = m_OverlayRenderSystem.GetBuffer(out JobHandle dependencies);
            dependencies.Complete();

            // The hovered stretch is drawn once, as hover (no second line underneath that mixes the colours).
            m_HoverSet.Clear();
            if (toolOn)
            {
                foreach (Entity segment in m_Tool.HoverStretch)
                {
                    m_HoverSet.Add(segment);
                }
            }

            if (showRestrictions)
            {
                m_EndAccess.Clear();
                m_Nodes.Clear();
                foreach (KeyValuePair<Entity, RailAccess> entry in m_Restrictions.Segments)
                {
                    if (!m_HoverSet.Contains(entry.Key))
                    {
                        Draw(buffer, entry.Key, ColorOf(entry.Value), ColorOf(entry.Value), 0f, LineWidth);
                        NoteEnds(entry.Key, entry.Value);
                    }
                }

                DrawNodes(buffer);
            }

            if (toolOn)
            {
                // Hover: white outline, filled with the CURRENT setting; red = station / outside connection.
                Color fill = m_Tool.HoverProtected ? ProtectedColor : ColorOf(m_Tool.HoverCurrent);
                foreach (Entity segment in m_HoverSet)
                {
                    Draw(buffer, segment, HoverOutline, fill, HoverOutlineWidth, HoverWidth);
                }

                DrawHoverNodes(buffer, fill);
            }
        }

        // Ends of the restricted train lanes (path nodes) and their setting; nodes next to restricted segments.
        private readonly Dictionary<PathNode, RailAccess> m_EndAccess = new Dictionary<PathNode, RailAccess>();
        private readonly HashSet<Entity> m_Nodes = new HashSet<Entity>();

        private void NoteEnds(Entity segment, RailAccess access)
        {
            if (EntityManager.TryGetComponent(segment, out Game.Net.Edge edge))
            {
                m_Nodes.Add(edge.m_Start);
                m_Nodes.Add(edge.m_End);
            }

            foreach (Entity lane in TrainLanes(segment))
            {
                Game.Net.Lane data = EntityManager.GetComponentData<Game.Net.Lane>(lane);
                m_EndAccess[data.m_StartNode.StripCurvePos()] = access;
                m_EndAccess[data.m_EndNode.StripCurvePos()] = access;
            }
        }

        /// <summary>
        /// Through switches and junctions the colour follows the track (Karl 14.12., variant B): the node's
        /// own train lanes are drawn where they join a restricted lane. A lane between two restricted ends
        /// of the same kind is drawn whole; otherwise each restricted end colours its half.
        /// </summary>
        private void DrawNodes(OverlayRenderSystem.Buffer buffer)
        {
            foreach (Entity node in m_Nodes)
            {
                foreach (Entity lane in TrainLanes(node))
                {
                    Game.Net.Lane data = EntityManager.GetComponentData<Game.Net.Lane>(lane);
                    bool atStart = m_EndAccess.TryGetValue(data.m_StartNode.StripCurvePos(), out RailAccess start);
                    bool atEnd = m_EndAccess.TryGetValue(data.m_EndNode.StripCurvePos(), out RailAccess end);
                    if ((!atStart && !atEnd) || !EntityManager.TryGetComponent(lane, out Game.Net.Curve curve))
                    {
                        continue;
                    }

                    float width = LineWidth;
                    if (atStart && atEnd && start == end)
                    {
                        Color whole = ColorOf(start);
                        DrawLine(buffer, node, whole, whole, 0f, curve.m_Bezier, width);
                        continue;
                    }

                    if (atStart)
                    {
                        Color color = ColorOf(start);
                        DrawLine(buffer, node, color, color, 0f,
                            Colossal.Mathematics.MathUtils.Cut(curve.m_Bezier, new Unity.Mathematics.float2(0f, 0.5f)), width);
                    }

                    if (atEnd)
                    {
                        Color color = ColorOf(end);
                        DrawLine(buffer, node, color, color, 0f,
                            Colossal.Mathematics.MathUtils.Cut(curve.m_Bezier, new Unity.Mathematics.float2(0.5f, 1f)), width);
                    }
                }
            }
        }

        /// <summary>Closes the gaps between hovered segments: node lanes with a hovered lane at both ends.</summary>
        private void DrawHoverNodes(OverlayRenderSystem.Buffer buffer, Color fill)
        {
            m_EndAccess.Clear();
            m_Nodes.Clear();
            foreach (Entity segment in m_HoverSet)
            {
                if (EntityManager.Exists(segment) && !EntityManager.HasComponent<Deleted>(segment))
                {
                    NoteEnds(segment, m_Tool.HoverCurrent);
                }
            }

            foreach (Entity node in m_Nodes)
            {
                foreach (Entity lane in TrainLanes(node))
                {
                    Game.Net.Lane data = EntityManager.GetComponentData<Game.Net.Lane>(lane);
                    if (m_EndAccess.ContainsKey(data.m_StartNode.StripCurvePos())
                        && m_EndAccess.ContainsKey(data.m_EndNode.StripCurvePos())
                        && EntityManager.TryGetComponent(lane, out Game.Net.Curve curve))
                    {
                        DrawLine(buffer, node, HoverOutline, fill, HoverOutlineWidth, curve.m_Bezier, HoverWidth);
                    }
                }
            }
        }

        /// <summary>The train track lanes of a segment or node (the game's lanes, one per track).</summary>
        private List<Entity> TrainLanes(Entity owner)
        {
            m_LaneList.Clear();
            if (EntityManager.HasBuffer<Game.Net.SubLane>(owner))
            {
                DynamicBuffer<Game.Net.SubLane> subLanes = EntityManager.GetBuffer<Game.Net.SubLane>(owner, true);
                for (int i = 0; i < subLanes.Length; i++)
                {
                    if (m_Restrictions.IsTrainLane(subLanes[i].m_SubLane))
                    {
                        m_LaneList.Add(subLanes[i].m_SubLane);
                    }
                }
            }

            return m_LaneList;
        }

        private readonly List<Entity> m_LaneList = new List<Entity>();

        private static float LineWidth => Mod.Settings != null ? Mod.Settings.LineWidth : 4f;

        private static float HoverWidth => LineWidth + 2f;

        private static Color ColorOf(RailAccess access)
        {
            Setting settings = Mod.Settings;
            if (access == RailAccess.PassengerOnly)
            {
                return settings == null ? WithAlpha(DefaultPassenger, 75)
                    : WithAlpha(Resolve(settings.PassengerColor, settings.PassengerCustomColor, DefaultPassenger), settings.PassengerOpacity);
            }

            if (access == RailAccess.CargoOnly)
            {
                return settings == null ? WithAlpha(DefaultCargo, 75)
                    : WithAlpha(Resolve(settings.CargoColor, settings.CargoCustomColor, DefaultCargo), settings.CargoOpacity);
            }

            return BothColor;
        }

        private static Color WithAlpha(Color color, int percent)
        {
            color.a = Mathf.Clamp(percent, 5, 100) / 100f;
            return color;
        }

        public static Color Resolve(OverlayColor choice, string custom, Color fallback)
        {
            switch (choice)
            {
                case OverlayColor.Green: return new Color(0.2f, 0.85f, 0.25f);
                case OverlayColor.Blue: return new Color(0.2f, 0.45f, 1f);
                case OverlayColor.Cyan: return new Color(0.1f, 0.85f, 0.9f);
                case OverlayColor.Yellow: return new Color(1f, 0.9f, 0.15f);
                case OverlayColor.Orange: return new Color(1f, 0.55f, 0.1f);
                case OverlayColor.Purple: return new Color(0.6f, 0.3f, 0.95f);
                case OverlayColor.Magenta: return new Color(0.95f, 0.25f, 0.75f);
                case OverlayColor.White: return new Color(1f, 1f, 1f);
                case OverlayColor.Grey: return new Color(0.6f, 0.6f, 0.6f);
                default:
                    string hex = (custom ?? string.Empty).Trim();
                    if (!hex.StartsWith("#"))
                    {
                        hex = "#" + hex;
                    }

                    return ColorUtility.TryParseHtmlString(hex, out Color parsed) ? new Color(parsed.r, parsed.g, parsed.b) : fallback;
            }
        }

        private void Draw(OverlayRenderSystem.Buffer buffer, Entity segment, Color outline, Color fill, float outlineWidth, float width)
        {
            if (EntityManager.Exists(segment) && !EntityManager.HasComponent<Deleted>(segment)
                && EntityManager.TryGetComponent(segment, out Game.Net.Curve curve))
            {
                // Projected on the ground, at track height on bridges, ramps and in open cuts (see DrawLine).
                // One line per track (variant B, Karl 14.12.); a segment without train lanes keeps its centre line.
                List<Entity> lanes = TrainLanes(segment);
                if (lanes.Count == 0)
                {
                    DrawLine(buffer, segment, outline, fill, outlineWidth, curve.m_Bezier, width);
                    return;
                }

                foreach (Entity lane in lanes)
                {
                    if (EntityManager.TryGetComponent(lane, out Game.Net.Curve laneCurve))
                    {
                        DrawLine(buffer, segment, outline, fill, outlineWidth, laneCurve.m_Bezier, width);
                    }
                }
            }
        }

        /// <summary>How far a line on elevated track is drawn above the track, in metres.</summary>
        private const float kLift = 0.5f;

        /// <summary>
        /// On the ground the line is projected onto the terrain like the game's guide lines: unprojected, the
        /// flat band sank partly into ballast and looked thinner on some segments (0.1.3 test). On bridges and
        /// ramps projection put the line on the ground below, and in the open cut of a tunnel ramp it faded out,
        /// so it is drawn at the track's own height there, slightly raised. Tunnels stay projected.
        /// </summary>
        private void DrawLine(OverlayRenderSystem.Buffer buffer, Entity owner, Color outline, Color fill, float outlineWidth,
            Colossal.Mathematics.Bezier4x3 bezier, float width)
        {
            // The game closes the outline at both ends of every curve, which gave cross lines at each piece
            // and segment. So the outline is drawn as two lines of its own along the edges.
            if (outlineWidth > 0f)
            {
                DrawLine(buffer, owner, fill, fill, 0f, bezier, width - 2f * outlineWidth);
                if (Colossal.Mathematics.MathUtils.Length(bezier.xz) > 0.1f)
                {
                    float offset = (width - outlineWidth) * 0.5f;
                    DrawLine(buffer, owner, outline, outline, 0f, Game.Net.NetUtils.OffsetCurveLeftSmooth(bezier, offset), outlineWidth);
                    DrawLine(buffer, owner, outline, outline, 0f, Game.Net.NetUtils.OffsetCurveLeftSmooth(bezier, -offset), outlineWidth);
                }

                return;
            }

            if (IsOffGround(owner))
            {
                Unity.Mathematics.float3 up = new Unity.Mathematics.float3(0f, kLift, 0f);
                bezier.a += up;
                bezier.b += up;
                bezier.c += up;
                bezier.d += up;
                int pieces = PieceCount(bezier, width);
                for (int i = 0; i < pieces; i++)
                {
                    buffer.DrawCurve(outline, fill, outlineWidth, (OverlayRenderSystem.StyleFlags)0, Piece(bezier, i, pieces), width);
                }

                return;
            }

            buffer.DrawCurve(outline, fill, outlineWidth, OverlayRenderSystem.StyleFlags.Projected, bezier, width);
        }

        /// <summary>How far the drawn plane may be off the track surface, in metres.</summary>
        private const float kMaxPlaneError = 0.1f;

        private const int kMaxPieces = 16;

        private static Colossal.Mathematics.Bezier4x3 Piece(Colossal.Mathematics.Bezier4x3 bezier, int index, int count)
        {
            return count == 1 ? bezier
                : Colossal.Mathematics.MathUtils.Cut(bezier, new Unity.Mathematics.float2(index, index + 1) / count);
        }

        /// <summary>
        /// The game draws an unprojected curve on one flat plane. On a climbing bend that plane tilts and the
        /// line steps at the next segment, so the curve is cut until every piece fits. Straight track stays whole.
        /// </summary>
        private static int PieceCount(Colossal.Mathematics.Bezier4x3 bezier, float width)
        {
            for (int count = 1; count < kMaxPieces; count *= 2)
            {
                bool fits = true;
                for (int i = 0; i < count && fits; i++)
                {
                    fits = FitsPlane(Piece(bezier, i, count), width);
                }

                if (fits)
                {
                    return count;
                }
            }

            return kMaxPieces;
        }

        /// <summary>Checks both edges of the line against the plane of OverlayRenderSystem.Buffer.FitQuad.</summary>
        private static bool FitsPlane(Colossal.Mathematics.Bezier4x3 curve, float width)
        {
            Unity.Mathematics.float3 along = curve.d - curve.a;
            float length = Unity.Mathematics.math.length(along);
            if (length <= 0.1f)
            {
                return true;
            }

            along /= length;
            Unity.Mathematics.float3 up = new Unity.Mathematics.float3(0f, 1f, 0f);
            Unity.Mathematics.float3 n1 = Unity.Mathematics.math.cross(along, curve.b - curve.a);
            Unity.Mathematics.float3 n2 = Unity.Mathematics.math.cross(along, curve.d - curve.c);
            Unity.Mathematics.float3 sum = (n1.y < 0f ? -n1 : n1) + (n2.y < 0f ? -n2 : n2);
            float blend = Unity.Mathematics.math.saturate(Unity.Mathematics.math.length(sum) / length * 10f);
            Unity.Mathematics.float3 side = Unity.Mathematics.math.normalizesafe(
                Unity.Mathematics.math.cross(Unity.Mathematics.math.lerp(up, sum, blend), along));
            Unity.Mathematics.float3 normal = Unity.Mathematics.math.cross(along, side);
            for (int i = 0; i <= 4; i++)
            {
                float t = i * 0.25f;
                Unity.Mathematics.float3 position = Colossal.Mathematics.MathUtils.Position(curve, t) - curve.a;
                Unity.Mathematics.float3 tangent = Colossal.Mathematics.MathUtils.Tangent(curve, t);
                Unity.Mathematics.float3 edge = Unity.Mathematics.math.normalizesafe(
                    Unity.Mathematics.math.cross(up, tangent)) * (width * 0.5f);
                if (Unity.Mathematics.math.abs(Unity.Mathematics.math.dot(position + edge, normal)) > kMaxPlaneError
                    || Unity.Mathematics.math.abs(Unity.Mathematics.math.dot(position - edge, normal)) > kMaxPlaneError)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// True where the track is visible but not on the terrain: bridges, ramps and the open cut in front of
        /// a tunnel. False on the ground and in tunnels, where the line on the terrain shows the way.
        /// </summary>
        private bool IsOffGround(Entity owner)
        {
            if (!EntityManager.TryGetComponent(owner, out Game.Net.Elevation elevation)
                || !Unity.Mathematics.math.any(elevation.m_Elevation != 0f))
            {
                return false;
            }

            return Unity.Mathematics.math.cmin(elevation.m_Elevation) >= 0f || !IsTunnel(owner);
        }

        /// <summary>A tunnel segment, or a node inside a tunnel. The node at the portal belongs to the open cut.</summary>
        private bool IsTunnel(Entity owner)
        {
            if (EntityManager.TryGetComponent(owner, out Game.Net.Composition composition))
            {
                return EntityManager.TryGetComponent(composition.m_Edge, out Game.Prefabs.NetCompositionData data)
                    && (data.m_Flags.m_General & Game.Prefabs.CompositionFlags.General.Tunnel) != 0;
            }

            bool tunnel = false;
            if (EntityManager.HasBuffer<Game.Net.ConnectedEdge>(owner))
            {
                DynamicBuffer<Game.Net.ConnectedEdge> edges = EntityManager.GetBuffer<Game.Net.ConnectedEdge>(owner, true);
                for (int i = 0; i < edges.Length; i++)
                {
                    if (EntityManager.HasComponent<Game.Net.Composition>(edges[i].m_Edge))
                    {
                        if (!IsTunnel(edges[i].m_Edge))
                        {
                            return false;
                        }

                        tunnel = true;
                    }
                }
            }

            return tunnel;
        }
    }
}
