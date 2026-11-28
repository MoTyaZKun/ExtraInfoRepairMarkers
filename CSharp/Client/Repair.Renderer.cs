using System;
using System.Collections.Generic;
using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using FarseerPhysics.Dynamics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace MoreInfoRepair
{
    internal sealed class RepairInfoRenderer
    {
        private const double DeviceRefreshSeconds = 0.5;
        private const double VisibilityRefreshSeconds = 0.1;
        private const double InsideConfirmationSeconds = 0.15;
        private const float MarkerMaxDistance = 1000f;
        private const float MarkerAlpha = 0.9f;
        private const float CursorFadeInnerDistance = 100f;
        private const float CursorFadeRange = 100f;
        private const float MinimumCursorOpacity = 0.3f;
        private static readonly Color RepairColor = new Color(255, 207, 94);
        private static readonly Color CriticalColor = new Color(255, 92, 78);

        private readonly RepairInfoSettings settings;
        private readonly List<Item> devices = new List<Item>();
        private readonly Dictionary<Item, bool> visibility = new Dictionary<Item, bool>();
        private readonly Predicate<Fixture> outsideOccluder;

        private Submarine cachedSubmarine;
        private Character insideCharacter;
        private Submarine insideSubmarine;
        private double showInsideAfter;
        private Character visibilityObserver;
        private Submarine observerSubmarine;
        private double nextVisibilityRefresh;
        private int cachedItemCount;
        private double nextRefresh;
        private bool reportedDrawError;

        public RepairInfoRenderer(RepairInfoSettings settings)
        {
            this.settings = settings;
            outsideOccluder = fixture => fixture.Body.UserData != cachedSubmarine && BlocksSight(fixture);
        }

        public void Draw(SpriteBatch spriteBatch, Character character, Camera camera)
        {
            if (camera == null || character == null || character.Removed || character.IsDead)
            {
                return;
            }

            Submarine submarine = character.Submarine;
            if (!CanDrawAtCharacterPosition(character, submarine)) { return; }
            submarine ??= Submarine.FindClosest(character.WorldPosition, ignoreOutposts: true, teamType: character.TeamID)
                ?? Submarine.MainSub;
            if (submarine == null) { return; }

            try
            {
                Sprite sprite = GUIStyle.BrokenIcon?.Value?.Sprite;
                if (sprite == null || sprite.size.X <= 0f) { return; }

                RefreshDevices(submarine);
                if (settings.LineOfSightOnly && (Timing.TotalTime >= nextVisibilityRefresh ||
                    visibilityObserver != character || observerSubmarine != character.Submarine))
                {
                    visibility.Clear();
                    visibilityObserver = character;
                    observerSubmarine = character.Submarine;
                    nextVisibilityRefresh = Timing.TotalTime + VisibilityRefreshSeconds;
                }
                bool showOffscreen = settings.ShowOffscreenMarkers;
                Vector2 observerPosition = character.WorldPosition;
                Vector2 cursorPosition = camera.ScreenToWorld(PlayerInput.MousePosition);
                Rectangle viewport = new Rectangle(0, 0, GameMain.GraphicsWidth, GameMain.GraphicsHeight);

                foreach (Item item in devices)
                {
                    if (item.Removed || item.Submarine != submarine || item.ParentInventory != null)
                    {
                        continue;
                    }
                    if (!TryGetSeverity(item, out float severity)) { continue; }

                    Vector2 position = item.DrawPosition;
                    if (!showOffscreen && !viewport.Contains(camera.WorldToScreen(position)))
                    {
                        continue;
                    }

                    float alpha = GetMarkerAlpha(Vector2.Distance(observerPosition, item.WorldPosition));
                    if (alpha <= 0f) { continue; }

                    if (settings.LineOfSightOnly && !HasLineOfSight(character, item)) { continue; }

                    alpha *= GetCursorOpacity(Vector2.Distance(cursorPosition, position));
                    Color color = Color.Lerp(RepairColor, CriticalColor, severity);
                    GUI.DrawIndicator(spriteBatch, position, camera, 0f, sprite, color,
                        createOffset: showOffscreen, scaleMultiplier: 0.75f, overrideAlpha: alpha);
                }
            }
            catch (Exception ex)
            {
                if (!reportedDrawError)
                {
                    reportedDrawError = true;
                    LuaCsLogger.LogError($"[More Info Repair] Could not draw repair markers: {ex}");
                }
            }
        }

        private static float GetMarkerAlpha(float distance)
        {
            // CharacterHUD keeps full opacity for the first half of the repair marker range.
            return MarkerAlpha * Math.Clamp(2f * (MarkerMaxDistance - distance) / MarkerMaxDistance, 0f, 1f);
        }

        private static float GetCursorOpacity(float distance) =>
            MathHelper.Lerp(MinimumCursorOpacity, 1f,
                Math.Clamp((distance - CursorFadeInnerDistance) / CursorFadeRange, 0f, 1f));

        private bool CanDrawAtCharacterPosition(Character character, Submarine submarine)
        {
            if (!settings.OnlyOnSubmarine)
            {
                insideCharacter = null;
                insideSubmarine = null;
                return true;
            }

            // The physics attachment can outlast the character's presence in a room near an exit.
            if (submarine == null || Hull.FindHull(character.WorldPosition, character.CurrentHull)?.Submarine != submarine)
            {
                insideCharacter = null;
                insideSubmarine = null;
                return false;
            }

            double now = Timing.TotalTime;
            if (insideCharacter != character || insideSubmarine != submarine)
            {
                insideCharacter = character;
                insideSubmarine = submarine;
                showInsideAfter = now + InsideConfirmationSeconds;
            }
            return now >= showInsideAfter;
        }

        public void Reset()
        {
            devices.Clear();
            insideCharacter = null;
            insideSubmarine = null;
            visibility.Clear();
            visibilityObserver = null;
            observerSubmarine = null;
            cachedSubmarine = null;
            nextRefresh = 0;
        }

        private void RefreshDevices(Submarine submarine)
        {
            double now = Timing.TotalTime;
            int itemCount = Item.RepairableItems.Count;
            if (submarine == cachedSubmarine && itemCount == cachedItemCount && now < nextRefresh)
            {
                return;
            }

            devices.Clear();
            if (submarine != cachedSubmarine) { visibility.Clear(); }
            foreach (Item item in Item.RepairableItems)
            {
                if (item.Submarine == submarine && !item.Removed)
                {
                    devices.Add(item);
                }
            }

            cachedSubmarine = submarine;
            cachedItemCount = itemCount;
            nextRefresh = now + DeviceRefreshSeconds;
        }

        private static bool TryGetSeverity(Item item, out float severity)
        {
            float threshold = 0f;
            foreach (Repairable repairable in item.Repairables)
            {
                if (repairable.IsBelowRepairThreshold)
                {
                    threshold = Math.Max(threshold, repairable.RepairThreshold);
                }
            }

            severity = threshold > 0f
                ? Math.Clamp(1f - item.ConditionPercentageRelativeToDefaultMaxCondition / threshold, 0f, 1f)
                : 0f;
            return threshold > 0f;
        }

        private bool HasLineOfSight(Character character, Item item)
        {
            if (visibility.TryGetValue(item, out bool visible)) { return visible; }

            Vector2 delta = ConvertUnits.ToSimUnits(item.WorldPosition - character.WorldPosition);
            Vector2 end = item.SimPosition;
            visible = character.Submarine == item.Submarine ||
                Submarine.CheckVisibility(character.SimPosition, character.SimPosition + delta,
                    blocksVisibilityPredicate: outsideOccluder) == null;
            if (visible)
            {
                var hit = Submarine.CheckVisibility(end - delta, end, blocksVisibilityPredicate: BlocksSight);
                visible = hit == null || ReferenceEquals(hit.UserData, item);
            }
            visibility[item] = visible;
            return visible;
        }

        private static bool BlocksSight(Fixture fixture) => fixture.Body.UserData is not Structure { CastShadow: false };
    }
}
