using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Barotrauma;
using Barotrauma.LuaCs;
using Barotrauma.LuaCs.Data;
using HarmonyLib;
using Microsoft.Xna.Framework.Graphics;

namespace MoreInfoRepair
{
    public sealed class RepairInfoPlugin : IAssemblyPlugin
    {
        private static RepairInfoPlugin active;

        private Harmony harmony;
        private RepairInfoUI ui;
        private RepairInfoRenderer renderer;

        public IConfigService ConfigService { get; set; }
        public IPluginManagementService PluginService { get; set; }

        public void PreInitPatching() { }

        public void Initialize() { }

        public void OnLoadCompleted()
        {
            if (active != null) { return; }

            RepairInfoSettings settings = RepairInfoSettings.Load();
            ISettingBase<string> hudButtonStyle = null;
            if (ConfigService != null && PluginService != null &&
                PluginService.TryGetPackageForPlugin<RepairInfoPlugin>(out ContentPackage package))
            {
                ConfigService.TryGetConfig(package, "HudButtonStyle", out hudButtonStyle);
            }
            ui = new RepairInfoUI(settings, hudButtonStyle);
            renderer = new RepairInfoRenderer(settings);
            harmony = new Harmony("moreinforepair.repairinfo");

            try
            {
                harmony.PatchAll(typeof(RepairInfoPlugin).Assembly);
                active = this;
            }
            catch (Exception ex)
            {
                Dispose();
                LuaCsLogger.LogError($"[More Info Repair] Could not install HUD hooks: {ex}");
            }
        }

        public void Dispose()
        {
            if (ReferenceEquals(active, this)) { active = null; }
            harmony?.UnpatchSelf();
            harmony = null;
            ui?.Dispose();
            ui = null;
            renderer?.Reset();
            renderer = null;
        }

        [HarmonyPatch(typeof(GameScreen), nameof(GameScreen.AddToGUIUpdateList))]
        private static class GameScreenGuiPatch
        {
            private static void Postfix() => active?.ui.Register();
        }

        [HarmonyPatch(typeof(GameScreen), nameof(GameScreen.Deselect))]
        private static class GameScreenDeselectPatch
        {
            private static void Postfix()
            {
                active?.ui.Dispose();
                active?.renderer.Reset();
            }
        }

        [HarmonyPatch(typeof(GUI), nameof(GUI.TogglePauseMenu), new Type[0])]
        private static class PauseMenuPatch
        {
            private static bool Prefix() => active?.ui.TryHandleEscape() != true;
        }

        [HarmonyPatch(typeof(CharacterHUD), nameof(CharacterHUD.Draw),
            typeof(SpriteBatch), typeof(Character), typeof(Camera))]
        private static class CharacterHudPatch
        {
            private static readonly List<Item> NoBrokenItems = new List<Item>();

            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                FieldInfo brokenItems = AccessTools.DeclaredField(typeof(CharacterHUD), "brokenItems");
                MethodInfo drawMarkers = AccessTools.DeclaredMethod(typeof(CharacterHudPatch), nameof(DrawRepairMarkers));

                // Draw at the vanilla repair loop so other HUD indicators keep their draw order.
                return new CodeMatcher(instructions)
                    .MatchStartForward(new CodeMatch(instruction => instruction.LoadsField(brokenItems)))
                    .ThrowIfInvalid("Could not find the vanilla repair marker list in CharacterHUD.Draw.")
                    .Advance(1)
                    .Insert(CodeInstruction.LoadArgument(0), CodeInstruction.LoadArgument(1),
                        CodeInstruction.LoadArgument(2), new CodeInstruction(OpCodes.Call, drawMarkers))
                    .InstructionEnumeration();
            }

            private static List<Item> DrawRepairMarkers(List<Item> brokenItems, SpriteBatch spriteBatch,
                Character character, Camera camera)
            {
                RepairInfoPlugin plugin = active;
                if (plugin == null || character != Character.Controlled || !plugin.ui.ShouldDrawMarkers)
                {
                    return brokenItems;
                }

                plugin.renderer.Draw(spriteBatch, character, camera);
                return NoBrokenItems;
            }
        }
    }
}
