using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace ManualUnitControl;

[BepInPlugin("local.manualunitcontrol", "ManualUnitControl", "0.3.0")]
public class ManualUnitControlPlugin : BasePlugin
{
    internal static ManualLogSource Logger;
    internal static ConfigEntry<KeyCode> ToggleKey;
    internal static ConfigEntry<bool> ControlAssistants;
    internal static ConfigEntry<bool> ControlEnemies;
    internal static ConfigEntry<bool> StartSlotsEmpty;
    internal static ConfigEntry<bool> AllowEnemyFriendlyFire;
    internal static ConfigEntry<bool> ForceClashOverride;
    internal static ConfigEntry<bool> ShowAllSkillsDefault;

    public override void Load()
    {
        Logger = Log;
        ToggleKey = Config.Bind("General", "ToggleKey", KeyCode.F6, "Toggle the compact ManualUnitControl status pill.");
        ControlAssistants = Config.Bind("Control", "ControlAssistants", true, "Allow clicking & controlling Assist NPC slots.");
        ControlEnemies = Config.Bind("Control", "ControlEnemies", true, "Allow clicking & controlling Enemy & Abnormality Part slots.");
        StartSlotsEmpty = Config.Bind("Control", "StartSlotsEmpty", false, "Clear controllable non-Sinner slots once when command phase opens.");
        AllowEnemyFriendlyFire = Config.Bind("Control", "AllowEnemyFriendlyFire", false, "Allow controlled Enemies/Abnormalities to target and clash other Enemies.");
        ForceClashOverride = Config.Bind("Control", "ForceClashOverride", false, "Force clashes even when slower than the target (sandbox mode).");
        ShowAllSkillsDefault = Config.Bind("Skills", "ShowAllSkillsDefault", false, "Default Show All toggle (off = Hybrid Pool+Def+AI with GetSkillList fallback).");

        var harmony = new Harmony("local.manualunitcontrol");
        ControlPatches.Install(harmony);

        ClassInjector.RegisterTypeInIl2Cpp<ManualControlUI>();
        var go = new GameObject("ManualUnitControl_UI");
        Object.DontDestroyOnLoad(go);
        go.AddComponent<ManualControlUI>();

        Logger.LogInfo($"[MUC] Loaded v0.3.0 (Assist={ControlAssistants.Value}, Enemy={ControlEnemies.Value}, ForceClash={ForceClashOverride.Value}, Toggle={ToggleKey.Value}).");
    }
}