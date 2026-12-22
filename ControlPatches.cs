using System;
using System.Reflection;
using BattleUI.Abnormality;
using BattleUI.BattleUnit;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes;
using UnityEngine.EventSystems;

namespace ManualUnitControl;

internal static class ControlPatches
{
    private static void TryPatch(Harmony h, Type targetType, string methodName, Type[] paramTypes, string prefixName = null, string postfixName = null)
    {
        try
        {
            var original = paramTypes != null
                ? AccessTools.Method(targetType, methodName, paramTypes)
                : AccessTools.Method(targetType, methodName);
            if (original == null)
            {
                ManualUnitControlPlugin.Logger.LogWarning($"[MUC] Skip patch (not found): {targetType.Name}.{methodName}");
                return;
            }
            var pre = prefixName != null ? new HarmonyMethod(typeof(ControlPatches).GetMethod(prefixName, BindingFlags.Static | BindingFlags.NonPublic)) : null;
            var post = postfixName != null ? new HarmonyMethod(typeof(ControlPatches).GetMethod(postfixName, BindingFlags.Static | BindingFlags.NonPublic)) : null;
            h.Patch(original, pre, post);
            ManualUnitControlPlugin.Logger.LogInfo($"[MUC] Patched: {targetType.Name}.{methodName}");
        }
        catch (Exception ex)
        {
            ManualUnitControlPlugin.Logger.LogWarning($"[MUC] Failed patch {targetType.Name}.{methodName}: {ex.Message}");
        }
    }

    internal static void Install(Harmony h)
    {
        TryPatch(h, typeof(StageModel), "Init", null, postfixName: nameof(Stage_Init_Post));
        TryPatch(h, typeof(SinManager), "OnRoundStart_Before", Type.EmptyTypes, postfixName: nameof(RoundStart_Before_Post));
        TryPatch(h, typeof(StageController), "WaitCommand_UI", Type.EmptyTypes, postfixName: nameof(WaitCommand_UI_Post));
        TryPatch(h, typeof(StageController), "BeforeCompleteCommand", Type.EmptyTypes, prefixName: nameof(BeforeCompleteCommand_Pre));
        TryPatch(h, typeof(StageController), "CompleteCommand", Type.EmptyTypes, prefixName: nameof(CompleteCommand_Pre));
        TryPatch(h, typeof(StageController), "EndStageForcely", Type.EmptyTypes, postfixName: nameof(EndStageForcely_Post));

        TryPatch(h, typeof(PatternScript_Assistant), "AddSkillToSlot", new[] { typeof(int), typeof(int) }, prefixName: nameof(PatAsst_AddSkillToSlot_Pre));
        TryPatch(h, typeof(PatternScript_Normal), "AddSkillToSlot", new[] { typeof(int), typeof(int) }, prefixName: nameof(PatNorm_AddSkillToSlot_Pre));
        TryPatch(h, typeof(PatternScript_Abnormality), "AddSkillToSlot", new[] { typeof(int), typeof(int) }, prefixName: nameof(PatAb_AddSkillToSlot_Pre));
        TryPatch(h, typeof(BattleUnitModel_Abnormality), "AddSkillToPart", new[] { typeof(BattleUnitModel_Abnormality_Part), typeof(int) }, prefixName: nameof(Ab_AddSkillToPart2_Pre));
        TryPatch(h, typeof(BattleUnitModel_Abnormality), "AddSkillToPart", new[] { typeof(int), typeof(bool) }, prefixName: nameof(Ab_AddSkillToPart1_Pre));
        TryPatch(h, typeof(BattleUnitModel_Abnormality_Part), "AddSkill", new[] { typeof(int) }, prefixName: nameof(Part_AddSkill_Pre));
        TryPatch(h, typeof(SinActionModel_Abnormality_Part_Add), "SetSkill", new[] { typeof(int) }, prefixName: nameof(PartAddSAM_SetSkill_Pre));

        TryPatch(h, typeof(BattleActionModelManager), "Run", Type.EmptyTypes, prefixName: nameof(BAMM_Run_Pre));
        TryPatch(h, typeof(BattleActionModel), "ChangeMainTargetSinAction", new[] { typeof(SinActionModel), typeof(BattleActionModel), typeof(bool) }, prefixName: nameof(BAM_ChangeTarget_Pre));
        TryPatch(h, typeof(BattleActionModel), "RecheckTargetList", Type.EmptyTypes, postfixName: nameof(BAM_RecheckTargetList_Post));

        TryPatch(h, typeof(BattleUnitModel), "CanTeamKill", new[] { typeof(BattleActionModel) }, postfixName: nameof(Unit_CanTeamKill_Post));
        TryPatch(h, typeof(BattleUnitModel_Abnormality), "CanTeamKill", new[] { typeof(BattleActionModel) }, postfixName: nameof(Unit_CanTeamKill_Post));
        TryPatch(h, typeof(BattleUnitModel_Abnormality_Part), "CanTeamKill", new[] { typeof(BattleActionModel) }, postfixName: nameof(Unit_CanTeamKill_Post));

        TryPatch(h, typeof(BattleUnitUIManager), "OpenInformation", null, prefixName: nameof(SuppressWorldClick_Pre));
        TryPatch(h, typeof(BattleUnitInteractor_Base), "OnPointerClick", new[] { typeof(PointerEventData) }, prefixName: nameof(SuppressWorldClick_Pre));
        TryPatch(h, typeof(AbnormalityTargetActionSlot), "UnitSlotClickEvent", new[] { typeof(BaseEventData) }, prefixName: nameof(SuppressAbSlotClick_Pre));
    }

    private static bool InBattle()
    {
        try { return Singleton<StageController>.Instance?.IsStageRunning ?? false; }
        catch { return false; }
    }

    private static void Stage_Init_Post() { try { ManualControlState.ResetStage(); } catch { } }
    private static void RoundStart_Before_Post() { try { ManualControlState.ResetRound(); } catch { } }
    private static void WaitCommand_UI_Post() { if (InBattle()) try { ManualControlState.OnWaitCommandUI(); } catch { } }
    private static void BeforeCompleteCommand_Pre() { if (InBattle()) try { ManualControlState.ReapplyAllPins(); } catch { } }
    private static void CompleteCommand_Pre()
    {
        try
        {
            ManualControlUI.Instance?.OnLeaveCommandPhase();
            ManualControlState.ReapplyAllPins();
        }
        catch { }
    }
    private static void EndStageForcely_Post()
    {
        try
        {
            ManualControlUI.Instance?.OnLeaveCommandPhase();
            ManualControlState.ResetStage();
        }
        catch { }
    }

    private static void PatAsst_AddSkillToSlot_Pre(PatternScript_Assistant __instance, int skillID, int slotIndex)
    {
        if (!InBattle() || ManualControlState.IsApplyingManualSkill) return;
        try { AiSnapshotStore.RecordSlotPick(__instance?.Assistant?.InstanceID ?? -1, slotIndex, skillID); } catch { }
    }
    private static void PatNorm_AddSkillToSlot_Pre(PatternScript_Normal __instance, int skillID, int slotIndex)
    {
        if (!InBattle() || ManualControlState.IsApplyingManualSkill) return;
        try { AiSnapshotStore.RecordSlotPick(__instance?.Enemy?.InstanceID ?? -1, slotIndex, skillID); } catch { }
    }
    private static void PatAb_AddSkillToSlot_Pre(PatternScript_Abnormality __instance, int skillID, int index)
    {
        if (!InBattle() || ManualControlState.IsApplyingManualSkill) return;
        try { AiSnapshotStore.RecordSlotPick(__instance?.Abnormality?.InstanceID ?? -1, index, skillID); } catch { }
    }
    private static void Ab_AddSkillToPart2_Pre(BattleUnitModel_Abnormality __instance, BattleUnitModel_Abnormality_Part part, int skillId)
    {
        if (!InBattle() || ManualControlState.IsApplyingManualSkill) return;
        try
        {
            if (part != null) AiSnapshotStore.RecordUnitPick(part.InstanceID, skillId);
            if (__instance != null) AiSnapshotStore.RecordUnitPick(__instance.InstanceID, skillId);
        }
        catch { }
    }
    private static void Ab_AddSkillToPart1_Pre(BattleUnitModel_Abnormality __instance, int skillId, bool isSpecial)
    {
        if (!InBattle() || ManualControlState.IsApplyingManualSkill) return;
        try { if (__instance != null) AiSnapshotStore.RecordUnitPick(__instance.InstanceID, skillId); } catch { }
    }
    private static void Part_AddSkill_Pre(BattleUnitModel_Abnormality_Part __instance, int skillID)
    {
        if (!InBattle() || ManualControlState.IsApplyingManualSkill) return;
        try
        {
            if (__instance != null) AiSnapshotStore.RecordUnitPick(__instance.InstanceID, skillID);
            if (__instance?.Abnormality != null) AiSnapshotStore.RecordUnitPick(__instance.Abnormality.InstanceID, skillID);
        }
        catch { }
    }
    private static void PartAddSAM_SetSkill_Pre(SinActionModel_Abnormality_Part_Add __instance, int skillID)
    {
        if (!InBattle() || ManualControlState.IsApplyingManualSkill) return;
        try
        {
            if (__instance?.UnitModel != null)
                AiSnapshotStore.RecordSlotPick(__instance.UnitModel.InstanceID, __instance.GetSlotIndex(), skillID);
        }
        catch { }
    }

    private static void BAMM_Run_Pre() { if (InBattle()) try { ManualControlState.ReapplyAllPins(); } catch { } }

    private static bool BAM_ChangeTarget_Pre(BattleActionModel __instance, SinActionModel __0, BattleActionModel __1, bool __2)
    {
        if (!InBattle() || __2 || __instance == null) return true;
        try
        {
            if (ManualControlState.TryGetPinnedByActionPtr(((Il2CppObjectBase)__instance).Pointer, out var pinned))
            {
                if (pinned != null && !pinned.IsDead())
                {
                    if (pinned.UnitModel == null || __instance.Model == null || pinned.UnitModel.IsTargetable(__instance.Model))
                        return false;
                }
                ManualControlState.UnpinActionPtr(((Il2CppObjectBase)__instance).Pointer);
            }
        }
        catch { }
        return true;
    }

    private static void BAM_RecheckTargetList_Post(BattleActionModel __instance)
    {
        if (!InBattle() || __instance == null) return;
        try
        {
            if (ManualControlState.TryGetPinnedByActionPtr(((Il2CppObjectBase)__instance).Pointer, out var pinned))
            {
                if (pinned != null && !pinned.IsDead())
                {
                    var cur = __instance.GetMainTargetSinAction();
                    if (cur == null || cur.InstanceID != pinned.InstanceID)
                        ManualControlState.EnforceTargetOnAction(__instance, pinned);
                }
                else
                {
                    ManualControlState.UnpinActionPtr(((Il2CppObjectBase)__instance).Pointer);
                }
            }
        }
        catch { }
    }

    private static void Unit_CanTeamKill_Post(BattleUnitModel __instance, BattleActionModel action, ref bool __result)
    {
        if (__result || !InBattle() || __instance == null) return;
        try
        {
            if (ManualUnitControlPlugin.AllowEnemyFriendlyFire.Value && ManualControlState.HasCrossFactionPin(__instance))
                __result = true;
        }
        catch { }
    }

    private static bool SuppressWorldClick_Pre()
    {
        var ui = ManualControlUI.Instance;
        return ui == null || !ui.ShouldSuppressVanillaWorldClick();
    }

    private static bool SuppressAbSlotClick_Pre()
    {
        var ui = ManualControlUI.Instance;
        return ui == null || !ui.ShouldSuppressVanillaAbClick();
    }
}