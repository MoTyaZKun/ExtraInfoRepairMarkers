using System;
using System.Globalization;
using System.IO;
using System.Xml.Linq;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace MoreInfoRepair
{
    internal sealed class RepairInfoSettings
    {
        public bool HotkeyMode { get; set; }
        public bool MarkersVisible { get; set; } = true;
        public bool LineOfSightOnly { get; set; } = true;
        public bool OnlyOnSubmarine { get; set; }
        public bool ShowOffscreenMarkers { get; set; } = true;
        public Keys ShowKey { get; set; } = Keys.LeftAlt;
        public Vector2? ToolbarAnchor { get; set; }

        public static RepairInfoSettings Load()
        {
            var settings = new RepairInfoSettings();
            try
            {
                string path = GetSettingsPath();
                if (!File.Exists(path)) { return settings; }

                XElement root = XElement.Load(path);
                if (root.Name != "MoreInfoRepair")
                {
                    throw new FormatException("Expected a MoreInfoRepair settings element.");
                }

                bool legacyEnabled = ReadBool(root, "modenabled", true);
                bool hasHotkeyMode = bool.TryParse((string)root.Attribute("hotkeymode"), out bool hotkeyMode);
                settings.MarkersVisible = (hasHotkeyMode || legacyEnabled) &&
                    ReadBool(root, "markersvisible", settings.MarkersVisible);
                settings.HotkeyMode = hasHotkeyMode ? hotkeyMode : legacyEnabled && !settings.MarkersVisible;
                settings.LineOfSightOnly = ReadBool(root, "honestmode", settings.LineOfSightOnly);
                settings.OnlyOnSubmarine = ReadBool(root, "onlyonsubmarine", settings.OnlyOnSubmarine);
                settings.ShowOffscreenMarkers = ReadBool(root, "showoffscreenmarkers", settings.ShowOffscreenMarkers);
                if (Enum.TryParse((string)root.Attribute("hotkeytoshow"), true, out Keys key) && IsBindable(key))
                {
                    settings.ShowKey = key;
                }

                float x = ReadCoordinate(root, "anchorx");
                float y = ReadCoordinate(root, "anchory");
                if (IsAnchorCoordinate(x) && IsAnchorCoordinate(y))
                {
                    settings.ToolbarAnchor = new Vector2(x, y);
                }
            }
            catch (Exception ex)
            {
                LuaCsLogger.LogError($"[More Info Repair] Could not load settings: {ex.Message}");
            }

            return settings;
        }

        public void Save()
        {
            string temporaryPath = null;
            try
            {
                string path = GetSettingsPath();
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                temporaryPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";

                var root = new XElement("MoreInfoRepair",
                    new XAttribute("anchorx", ToolbarAnchor?.X ?? -1f),
                    new XAttribute("anchory", ToolbarAnchor?.Y ?? -1f),
                    new XAttribute("hotkeymode", HotkeyMode),
                    new XAttribute("markersvisible", MarkersVisible),
                    new XAttribute("honestmode", LineOfSightOnly),
                    new XAttribute("onlyonsubmarine", OnlyOnSubmarine),
                    new XAttribute("showoffscreenmarkers", ShowOffscreenMarkers),
                    new XAttribute("hotkeytoshow", ShowKey));

                root.Save(temporaryPath);
                File.Move(temporaryPath, path, overwrite: true);
                temporaryPath = null;
            }
            catch (Exception ex)
            {
                LuaCsLogger.LogError($"[More Info Repair] Could not save settings: {ex.Message}");
            }
            finally
            {
                if (temporaryPath != null)
                {
                    try { File.Delete(temporaryPath); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
        }

        public static bool IsBindable(Keys key) =>
            key != Keys.None && key != Keys.Escape && Enum.IsDefined(key);

        private static string GetSettingsPath()
        {
            string playerConfig = Path.GetFullPath(GameSettings.PlayerConfigPath);
            return Path.Combine(Path.GetDirectoryName(playerConfig), "MoreInfoRepair", "settings.xml");
        }

        private static bool ReadBool(XElement root, string name, bool fallback) =>
            bool.TryParse((string)root.Attribute(name), out bool value) ? value : fallback;

        private static float ReadCoordinate(XElement root, string name)
        {
            return float.TryParse((string)root.Attribute(name), NumberStyles.Float,
                CultureInfo.InvariantCulture, out float value) ? value : -1f;
        }

        private static bool IsAnchorCoordinate(float value) => value >= 0f && value <= 1f;
    }
}
