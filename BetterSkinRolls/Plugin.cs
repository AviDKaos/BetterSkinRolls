using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace BetterSkinRolls
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public class Plugin : BaseUnityPlugin
    {
        public const string PluginGuid = "avidkaos.howtofish.betterskinrolls";
        public const string PluginName = "BetterSkinRolls";
        // Generated from <Version> in BetterSkinRolls.csproj.
        public const string PluginVersion = PluginInfo.Version;

        internal static ManualLogSource Log;

        internal static ConfigEntry<bool> Enabled;
        internal static ConfigEntry<bool> StrikeCompletedPrizes;
        internal static ConfigEntry<bool> LogRolls;

        /// <summary>
        /// True once the host-side filter (<see cref="RollRandomPatch"/>) is in place. A host only marks the lobby as
        /// modded when this is true, otherwise modded clients would stop changing their own rolls and nobody would.
        /// </summary>
        internal static bool HostFilterReady;

        private float _nextSync;
        private string _lastProgress;

        /// <summary>
        /// Patches each class on its own: a game update that renames one target then costs only that feature, not
        /// every patch after it.
        /// </summary>
        private static void ApplyPatches(Harmony harmony)
        {
            foreach (var type in AccessTools.GetTypesFromAssembly(typeof(Plugin).Assembly))
            {
                if (type.GetCustomAttributes(typeof(HarmonyPatch), false).Length == 0)
                    continue;
                try
                {
                    harmony.CreateClassProcessor(type).Patch();
                    if (type == typeof(RollRandomPatch))
                        HostFilterReady = RollRandomPatch.CanFilter;
                }
                catch (Exception e)
                {
                    Log.LogError($"Could not apply {type.Name}, that part of the mod is off: {e.Message}");
                }
            }
            if (!HostFilterReady)
                Log.LogWarning("The host-side filter is off: when you host, the lobby is not marked as having the mod, " +
                               "so other modded players change their own rolls instead.");
        }

        private void Awake()
        {
            Log = Logger;

            Enabled = Config.Bind("General", "Enabled", true,
                "Skip completed weapons: when you roll the slot machine, weapons whose obtainable skins you've all " +
                "unlocked are left out of the wheel. Other weapons can still give repeats. If the host also has the " +
                "mod, everyone in the lobby sees the same wheel; if not, only your screen shows the changed wheel and " +
                "the others see the original roll. Also in Options > Skin Rolls.");
            StrikeCompletedPrizes = Config.Bind("General", "Strike completed prizes", true,
                "Cross out completed weapons in the prize list: the slot machine's \"Prizes:\" list crosses out the " +
                "weapons you've completed. Only you see the marks. Also in Options > Skin Rolls.");
            LogRolls = Config.Bind("Debug", "Log rolls", false, "Log every roll this mod changes.");

            Enabled.SettingChanged += (_, __) => { LobbySync.PublishNow(); Patches.RefreshPrizes(); GameMenus.Refresh(); };
            StrikeCompletedPrizes.SettingChanged += (_, __) => { Patches.RefreshPrizes(); GameMenus.Refresh(); };

            ApplyPatches(new Harmony(PluginGuid));
            Log.LogInfo($"{PluginName} {PluginVersion} loaded");
        }

        private void Update()
        {
            // Lobby data is cheap to compare but there's no need to check it every frame.
            if (Time.unscaledTime < _nextSync)
                return;
            _nextSync = Time.unscaledTime + 1f;
            LobbySync.Publish(false);

            // Progress can change outside a roll (e.g. another mod unlocking or locking skins): keep the struck
            // prizes in step with it.
            string progress = null;
            try
            {
                var done = SkinProgress.LocalCompleted();
                progress = done == null ? null : SkinProgress.Encode(done);
            }
            catch { }
            if (progress != _lastProgress)
            {
                _lastProgress = progress;
                Patches.RefreshPrizes();
            }
        }
    }
}
