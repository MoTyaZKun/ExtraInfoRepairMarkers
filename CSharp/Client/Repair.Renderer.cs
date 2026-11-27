using System;
using System.Collections.Generic;
using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace MoreInfoRepair
{
    internal sealed class RepairInfoRenderer
    {
        private const double DeviceRefreshSeconds = 0.5;
        private static readonly Color RepairColor = new Color(255, 207, 94);
        private static readonly Color CriticalColor = new Color(255, 92, 78);

        private readonly RepairInfoSettings settings;
        private readonly List<Item> devices = new List<Item>();

        private Submarine cachedSubmarine;
        private int cachedItemCount;
        private double nextRefresh;
        private bool reportedDrawError;

        public RepairInfoRenderer(RepairInfoSettings settings)
        {
            this.settings = settings;
        }

        public void Draw(SpriteBatch spriteBatch, Character character, Camera camera)
        {
            if (camera == null || character == null || character.Removed || character.IsDead)
            {
                return;
            }

            Submarine submarine = character.Submarine;
            if (submarine == null && settings.OnlyOnSubmarine) { return; }
            submarine ??= Submarine.MainSub;
            if (submarine == null) { return; }

            try
            {
                Sprite sprite = GUIStyle.BrokenIcon?.Value?.Sprite;
                if (sprite == null || sprite.size.X <= 0f) { return; }

                RefreshDevices(submarine);
                bool showOffscreen = settings.ShowOffscreenMarkers;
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

                    if (settings.LineOfSightOnly && !HasLineOfSight(character, item)) { continue; }

                    Color color = Color.Lerp(RepairColor, CriticalColor, severity);
                    GUI.DrawIndicator(spriteBatch, position, camera, 0f, sprite, color,
                        createOffset: showOffscreen, scaleMultiplier: 0.75f, overrideAlpha: 0.9f);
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

        public void Reset()
        {
            devices.Clear();
            cachedSubmarine = null;
            nextRefresh = 0;
        }

        private void RefreshDevices(Submarine submarine)
        {
            double now = Timing.TotalTime;
            int itemCount = Item.ItemList.Count;
            if (submarine == cachedSubmarine && itemCount == cachedItemCount && now < nextRefresh)
            {
                return;
            }

            devices.Clear();
            foreach (Item item in Item.ItemList)
            {
                if (item.Submarine == submarine && !item.Removed && item.Repairables.Count > 0 &&
                    IsSupportedDevice(item))
                {
                    devices.Add(item);
                }
            }

            cachedSubmarine = submarine;
            cachedItemCount = itemCount;
            nextRefresh = now + DeviceRefreshSeconds;
        }

        private static bool IsSupportedDevice(Item item)
        {
            foreach (ItemComponent component in item.Components)
            {
                if (component is Pump or Deconstructor or Fabricator or Reactor or PowerTransfer or
                    Engine or PowerContainer or Turret or Steering or MiniMap or Door or ItemContainer ||
                    component.GetType().Name == "OxygenGenerator")
                {
                    return true;
                }
            }
            return false;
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

        private static bool HasLineOfSight(Character character, Item item)
        {
            Vector2 start = character.SimPosition;
            Vector2 end = start + ConvertUnits.ToSimUnits(item.WorldPosition - character.WorldPosition);
            var obstruction = Submarine.CheckVisibility(start, end);
            return obstruction == null || ReferenceEquals(obstruction.UserData, item);
        }
    }
}
