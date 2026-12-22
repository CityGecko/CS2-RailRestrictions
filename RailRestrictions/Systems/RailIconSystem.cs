// Rail Restrictions for Cities: Skylines II
// Copyright (C) 2026 CityGecko
// Licensed under the GNU General Public License v3 or later. See LICENSE.

using System;
using System.Collections.Generic;
using Colossal.Entities;
using Game;
using Game.Common;
using Game.Notifications;
using Game.Prefabs;
using Game.SceneFlow;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace RailRestrictions.Systems
{
    /// <summary>Marks the entities that own our map icons (one per problem).</summary>
    public struct RailIconOwner : IComponentData
    {
    }

    /// <summary>
    /// Warning icons on the map at the problems the checks found (Karl 13.12.: the game's warning sign,
    /// red with a white exclamation mark). The icon is the game's "pathfinding failed" icon, recoloured at
    /// runtime into an own <see cref="NotificationIconPrefab"/>; no graphic ships with the mod. Icons are
    /// never saved with the city: <see cref="RailIconSaveSystem"/> marks them deleted right before saving,
    /// so a save loads cleanly without the mod.
    /// </summary>
    public partial class RailIconSystem : GameSystemBase
    {
        public const string PrefabName = "RailRestrictionsWarning";
        public const string InfoPrefabName = "RailRestrictionsInfo";

        private RailCheckSystem m_Checks;
        private PrefabSystem m_PrefabSystem;
        private IconCommandSystem m_IconCommandSystem;
        private EntityQuery m_RouteConfiguration;
        private EntityQuery m_Owners;

        private Entity m_IconPrefab;
        private Entity m_InfoPrefab;
        private bool m_PrefabTried;

        public bool PrefabTried => m_PrefabTried;
        private Entity m_SourcePrefab;
        private int m_WaitFrames;
        private readonly List<Entity> m_Retired = new List<Entity>();
        private bool m_RebuildClusters;
        private readonly Dictionary<string, (Entity owner, float3 position, Entity prefab)> m_Shown = new Dictionary<string, (Entity, float3, Entity)>();
        private int m_SeenVersion = -1;
        private bool m_SeenEnabled;
        private bool m_SeenInfos;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Checks = World.GetOrCreateSystemManaged<RailCheckSystem>();
            m_PrefabSystem = World.GetOrCreateSystemManaged<PrefabSystem>();
            m_IconCommandSystem = World.GetOrCreateSystemManaged<IconCommandSystem>();
            m_RouteConfiguration = GetEntityQuery(ComponentType.ReadOnly<RouteConfigurationData>());
            m_Owners = GetEntityQuery(ComponentType.ReadOnly<RailIconOwner>(), ComponentType.Exclude<Deleted>());
        }

        protected override void OnGamePreload(Colossal.Serialization.Entities.Purpose purpose, GameMode mode)
        {
            base.OnGamePreload(purpose, mode);
            m_Shown.Clear();
            m_Retired.Clear();
            m_SeenVersion = -1;
        }

        protected override void OnUpdate()
        {
            if (!GameManager.instance.gameMode.IsGame() || GameManager.instance.isGameLoading)
            {
                return;
            }

            DeleteRetiredOwners();
            if (m_RebuildClusters)
            {
                m_RebuildClusters = false;
                RebuildIconClusters();
            }

            bool enabled = Mod.Settings == null || Mod.Settings.ShowWarningIcons;
            bool infos = Mod.Settings == null || Mod.Settings.ShowInfoIcons;
            if (m_Checks.Version == m_SeenVersion && enabled == m_SeenEnabled && infos == m_SeenInfos)
            {
                return;
            }

            // The prefabs are created by RailIconPrefabSystem, which runs before the PrefabSystem.
            if (!m_PrefabTried || !PrefabsReady())
            {
                return;
            }

            m_SeenVersion = m_Checks.Version;
            m_SeenEnabled = enabled;
            m_SeenInfos = infos;

            // Warnings: red "!"; infos: smaller blue "i" (Karl 14.12.).
            var wanted = new Dictionary<string, (float3 position, Entity prefab)>();
            if (enabled)
            {
                foreach (RailFinding finding in m_Checks.Findings)
                {
                    // Same places as "Jump to": every cause on the best way (Karl 14.12.).
                    if (!finding.Warning && !infos)
                    {
                        continue;
                    }

                    Entity prefab = finding.Warning ? m_IconPrefab : m_InfoPrefab;
                    if (finding.Places.Count > 1)
                    {
                        for (int n = 0; n < finding.Places.Count; n++)
                        {
                            wanted[$"{finding.Key}#{n}"] = (finding.Places[n], prefab);
                        }
                    }
                    else if (!finding.Position.Equals(default))
                    {
                        wanted[finding.Key] = (finding.Position, prefab);
                    }
                }
            }

            IconCommandBuffer icons = m_IconCommandSystem.CreateCommandBuffer();
            var gone = new List<string>();
            foreach (var pair in m_Shown)
            {
                if (!wanted.TryGetValue(pair.Key, out var want) || !want.position.Equals(pair.Value.position) || want.prefab != pair.Value.prefab)
                {
                    // The game removes the icon (its command runs early enough for the icon display to
                    // notice); the owner is deleted only once the game has taken the icon off. Deleting the
                    // owner at once, or the icon ourselves, left the icon drawn (14.12.).
                    icons.Remove(pair.Value.owner, pair.Value.prefab);
                    m_Retired.Add(pair.Value.owner);
                    gone.Add(pair.Key);
                }
            }

            foreach (string key in gone)
            {
                m_Shown.Remove(key);
            }

            foreach (var pair in wanted)
            {
                if (m_Shown.ContainsKey(pair.Key))
                {
                    continue;
                }

                Entity owner = EntityManager.CreateEntity();
                EntityManager.AddComponent<RailIconOwner>(owner);
                IconPriority priority = pair.Value.prefab == m_IconPrefab ? IconPriority.Warning : IconPriority.Info;
                icons.Add(owner, pair.Value.prefab, pair.Value.position, priority, IconClusterLayer.Default, IconFlags.IgnoreTarget);
                m_Shown[pair.Key] = (owner, pair.Value.position, pair.Value.prefab);
            }
        }

        /// <summary>
        /// Before saving: marks our icons and their owners deleted at once (the save skips deleted
        /// entities); the next update puts the icons back.
        /// </summary>
        public void RemoveBeforeSave()
        {
            int count = 0;
            using (NativeArray<Entity> owners = m_Owners.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity owner in owners)
                {
                    count += DeleteIcons(owner);
                    EntityManager.AddComponent<Deleted>(owner);
                }
            }

            m_Shown.Clear();
            m_Retired.Clear();
            m_SeenVersion = -1;
            if (count != 0)
            {
                m_RebuildClusters = true;
            }
        }

        /// <summary>The finding (its key) whose icon belongs to this owner, for a click on the icon.</summary>
        public bool TryGetFindingKey(Entity owner, out string key)
        {
            foreach (var pair in m_Shown)
            {
                if (pair.Value.owner == owner)
                {
                    int hash = pair.Key.LastIndexOf('#');
                    key = hash < 0 ? pair.Key : pair.Key.Substring(0, hash);
                    return true;
                }
            }

            key = null;
            return false;
        }

        /// <summary>Deletes owners whose icons the game has taken off (it removes IconElement then).</summary>
        private void DeleteRetiredOwners()
        {
            for (int i = m_Retired.Count - 1; i >= 0; i--)
            {
                Entity owner = m_Retired[i];
                if (!EntityManager.Exists(owner))
                {
                    m_Retired.RemoveAt(i);
                }
                else if (!EntityManager.HasBuffer<IconElement>(owner))
                {
                    EntityManager.AddComponent<Deleted>(owner);
                    m_Retired.RemoveAt(i);
                }
            }
        }

        /// <summary>
        /// The icon display (IconClusterSystem) only takes in icons that are Updated or Deleted when it runs.
        /// Icons deleted directly before saving are destroyed before that, so it kept drawing them
        /// (14.12.: icon stayed after saving, also after the problem was fixed). Its "loaded" flag, set by the
        /// game after loading a city, makes it rebuild from all icons.
        /// </summary>
        private void RebuildIconClusters()
        {
            try
            {
                IconClusterSystem clusters = World.GetExistingSystemManaged<IconClusterSystem>();
                System.Reflection.FieldInfo loaded = typeof(IconClusterSystem).GetField("m_Loaded", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                if (clusters == null || loaded == null)
                {
                    Mod.log.Warn("Icon display could not be rebuilt after saving (IconClusterSystem.m_Loaded not found)");
                    return;
                }

                loaded.SetValue(clusters, true);
            }
            catch (Exception e)
            {
                Mod.log.Error(e, "Rebuilding the icon display after saving failed");
            }
        }

        private int DeleteIcons(Entity owner)
        {
            int count = 0;
            if (!EntityManager.TryGetBuffer(owner, true, out DynamicBuffer<IconElement> elements))
            {
                return 0;
            }

            var iconEntities = new List<Entity>();
            foreach (IconElement element in elements)
            {
                iconEntities.Add(element.m_Icon);
            }

            foreach (Entity icon in iconEntities)
            {
                if (EntityManager.Exists(icon) && !EntityManager.HasComponent<Deleted>(icon))
                {
                    EntityManager.AddComponent<Deleted>(icon);
                    count++;
                }
            }

            return count;
        }

        /// <summary>Creates the red icon prefab once; falls back to the game's own icon if that fails.</summary>
        public bool EnsurePrefab()
        {
            if (m_PrefabTried)
            {
                return m_IconPrefab != Entity.Null;
            }

            if (!GameManager.instance.gameMode.IsGame() || GameManager.instance.isGameLoading)
            {
                return false;
            }

            m_PrefabTried = true;
            try
            {
                if (m_RouteConfiguration.IsEmpty)
                {
                    m_PrefabTried = false;
                    return false;
                }

                Entity configuration = m_RouteConfiguration.GetSingletonEntity();
                RouteConfigurationPrefab routes = m_PrefabSystem.GetPrefab<RouteConfigurationPrefab>(configuration);
                NotificationIconPrefab source = routes.m_PathfindNotification;
                Entity sourceEntity = m_PrefabSystem.GetEntity(source);
                m_SourcePrefab = sourceEntity;

                m_IconPrefab = CreateIcon(source, PrefabName, new Color(0.86f, 0.08f, 0.06f), ExclamationMark, 1f) ?? sourceEntity;
                m_InfoPrefab = CreateIcon(source, InfoPrefabName, new Color(0.10f, 0.42f, 0.85f), InfoMark, 0.75f) ?? sourceEntity;
            }
            catch (Exception e)
            {
                Mod.log.Error(e, "Warning icon could not be created; no icons on the map");
                m_IconPrefab = Entity.Null;
            }

            return m_IconPrefab != Entity.Null;
        }

        /// <summary>
        /// Our icon prefabs are usable only once the game has initialised them (the icon archetype is set
        /// in LateInitialize). Using one before that crashed the game (14.12.: native crash in the
        /// ModificationEndBarrier playback, prefab added while the city was still loading). Waits up to
        /// ~5 s, then falls back to the game's own icon.
        /// </summary>
        private bool PrefabsReady()
        {
            bool ready = Ready(m_IconPrefab) && Ready(m_InfoPrefab);
            if (ready)
            {
                m_WaitFrames = -1;
                return true;
            }

            if (m_WaitFrames >= 0 && ++m_WaitFrames < 300)
            {
                return false;
            }

            Mod.log.Warn("Own map icons were not initialised by the game; using the game's own icon");
            m_IconPrefab = Ready(m_IconPrefab) ? m_IconPrefab : m_SourcePrefab;
            m_InfoPrefab = Ready(m_InfoPrefab) ? m_InfoPrefab : m_SourcePrefab;
            m_WaitFrames = -1;
            return Ready(m_IconPrefab) && Ready(m_InfoPrefab);
        }

        private bool Ready(Entity prefab)
        {
            return prefab != Entity.Null
                && EntityManager.Exists(prefab)
                && !EntityManager.HasComponent<Created>(prefab)
                && EntityManager.TryGetComponent(prefab, out NotificationIconData data)
                && data.m_Archetype.Valid;
        }

        /// <summary>Own icon prefab from the game's diamond; null if the texture cannot be made.</summary>
        private Entity? CreateIcon(NotificationIconPrefab source, string name, Color colour, Func<float, float, float> glyph, float size)
        {
            Texture2D texture = Recolour(source.m_Icon, name, colour, glyph);
            if (texture == null)
            {
                return null;
            }

            NotificationIconPrefab own = ScriptableObject.CreateInstance<NotificationIconPrefab>();
            own.name = name;
            own.m_Icon = texture;
            own.m_DisplaySize = new Colossal.Mathematics.Bounds1(source.m_DisplaySize.min * size, source.m_DisplaySize.max * size);
            // Infos do not pulsate; warnings pulsate like the game's.
            own.m_PulsateAmplitude = size < 1f ? new Colossal.Mathematics.Bounds1(0f, 0f) : source.m_PulsateAmplitude;
            own.m_Description = source.m_Description;
            own.m_TargetDescription = source.m_TargetDescription;
            m_PrefabSystem.AddPrefab(own);
            return m_PrefabSystem.GetEntity(own);
        }

        /// <summary>
        /// Coloured copy of the game's warning icon in the same size and format (the game copies all icons into
        /// one texture array, so they must match). The diamond is filled with one colour plus a white glyph.
        /// Returns null when the format cannot be matched; the game's own icon is used then.
        /// </summary>
        private static Texture2D Recolour(Texture2D source, string name, Color sign, Func<float, float, float> glyph)
        {
            int width = source.width;
            int height = source.height;
            RenderTexture target = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture previous = RenderTexture.active;
            Graphics.Blit(source, target);
            RenderTexture.active = target;
            var copy = new Texture2D(width, height, TextureFormat.RGBA32, true);
            copy.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            copy.Apply(false);
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);

            // The game's icon is a yellow diamond with a broken path. Ours: the same diamond in red with a
            // white exclamation mark (Karl 13.12.). The diamond's outline (alpha) stays, the inside is redrawn.
            Color32[] pixels = copy.GetPixels32();
            float scale = width / 128f;
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int i = y * width + x;
                    byte alpha = pixels[i].a;
                    if (alpha < 5)
                    {
                        continue;
                    }

                    float white = glyph((x + 0.5f) / scale, (y + 0.5f) / scale);
                    Color colour = Color.Lerp(sign, Color.white, white);
                    pixels[i] = new Color32((byte)(colour.r * 255f), (byte)(colour.g * 255f), (byte)(colour.b * 255f), alpha);
                }
            }

            copy.SetPixels32(pixels);
            copy.Apply(true);

            if (copy.format != source.format)
            {
                if (source.format == TextureFormat.DXT5 || source.format == TextureFormat.DXT1)
                {
                    copy.Compress(true);
                }
            }

            if (copy.format != source.format || copy.mipmapCount != source.mipmapCount)
            {
                Mod.log.Warn($"{name}: cannot match the game's format ({source.format}, {source.mipmapCount} mips; own {copy.format}, {copy.mipmapCount} mips), using the game's icon");
                UnityEngine.Object.Destroy(copy);
                return null;
            }

            copy.name = name;
            copy.Apply(false, true);
            return copy;
        }

        /// <summary>Coverage 0..1 of a white exclamation mark in a 128 x 128 icon (y up), anti-aliased.</summary>
        private static float ExclamationMark(float x, float y)
        {
            // Bar: rounded, from y 54 to 100, 13 wide; dot: radius 7.5 at y 38.
            float barY = math.clamp(y, 60.5f, 93.5f);
            float bar = math.length(new float2(x - 64f, y - barY)) - 6.5f;
            float dot = math.length(new float2(x - 64f, y - 38f)) - 7.5f;
            float distance = math.min(bar, dot);
            return math.saturate(0.5f - distance);
        }

        /// <summary>Coverage 0..1 of a white "i" in a 128 x 128 icon (y up), anti-aliased.</summary>
        private static float InfoMark(float x, float y)
        {
            // Dot at y 90; bar from y 36 to 72, 13 wide, rounded.
            float barY = math.clamp(y, 42.5f, 69.5f);
            float bar = math.length(new float2(x - 64f, y - barY)) - 6.5f;
            float dot = math.length(new float2(x - 64f, y - 88f)) - 7.5f;
            float distance = math.min(bar, dot);
            return math.saturate(0.5f - distance);
        }
    }

    /// <summary>
    /// Creates the icon prefabs before the PrefabSystem runs in the frame. The PrefabSystem initialises
    /// prefabs that carry Created, and the clean-up at the end of the frame strips Created again; a prefab
    /// added after the PrefabSystem was never initialised (14.12.: game fell back to the yellow icon).
    /// </summary>
    public partial class RailIconPrefabSystem : GameSystemBase
    {
        private RailIconSystem m_Icons;
        private bool m_Done;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Icons = World.GetOrCreateSystemManaged<RailIconSystem>();
        }

        protected override void OnUpdate()
        {
            if (!m_Done)
            {
                m_Icons.EnsurePrefab();
                m_Done = m_Icons.PrefabTried;
            }
        }
    }

    /// <summary>Runs in the save phase, before the game writes entities.</summary>
    public partial class RailIconSaveSystem : GameSystemBase
    {
        private RailIconSystem m_Icons;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Icons = World.GetOrCreateSystemManaged<RailIconSystem>();
        }

        protected override void OnUpdate()
        {
            try
            {
                m_Icons.RemoveBeforeSave();
            }
            catch (Exception e)
            {
                Mod.log.Error(e, "Taking off warning icons before saving failed");
            }
        }
    }
}
