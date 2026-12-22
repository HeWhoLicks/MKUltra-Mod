using System;
using System.Collections.Generic;
using BattleUI;
using BattleUI.Abnormality;
using BattleUI.BattleUnit;
using BattleUI.UIRoot;
using Il2CppInterop.Runtime.InteropTypes;

namespace ManualUnitControl;

internal static class ManualControlState
{
    public static bool IsApplyingManualSkill;
    private static bool _inPinApply;
    private static bool _clearedThisRound;

    private static readonly Dictionary<int, SinActionModel> PinnedBySlotId = new();
    private static readonly Dictionary<IntPtr, SinActionModel> PinnedByActionPtr = new();

    public static void ResetStage()
    {
        IsApplyingManualSkill = false;
        _inPinApply = false;
        _clearedThisRound = false;
        PinnedBySlotId.Clear();
        PinnedByActionPtr.Clear();
        AiSnapshotStore.Clear();
        SkillOptionBuilder.ClearCache();
    }

    public static void ResetRound()
    {
        _clearedThisRound = false;
        PinnedBySlotId.Clear();
        PinnedByActionPtr.Clear();
        AiSnapshotStore.Clear();
    }

    public static bool IsInCommandPhase()
    {
        try
        {
            var sc = Singleton<StageController>.Instance;
            return sc != null && sc.IsStageRunning && sc.Phase == STAGE_PHASE.WAIT_COMMAND;
        }
        catch { return false; }
    }

    public static int OwnerCoreId(BattleUnitModel u)
    {
        if (u == null) return -1;
        try
        {
            var part = ((Il2CppObjectBase)u).TryCast<BattleUnitModel_Abnormality_Part>();
            if (part?.Abnormality != null) return part.Abnormality.InstanceID;
            return u.InstanceID;
        }
        catch { return -1; }
    }

    public static bool IsControllableSlot(SinActionModel sa)
    {
        if (sa == null || sa.UnitModel == null) return false;
        if (sa.IsDead() || sa.IsHidden()) return false;
        try { if (!sa.IsActionable() || !sa.UnitModel.IsActionable()) return false; }
        catch { return false; }

        var u = sa.UnitModel;
        if (((Il2CppObjectBase)u).TryCast<BattleUnitModel_Player>() != null)
            return false;

        if (((Il2CppObjectBase)u).TryCast<BattleUnitModel_Assistant>() != null)
            return ManualUnitControlPlugin.ControlAssistants.Value;

        return ManualUnitControlPlugin.ControlEnemies.Value;
    }

    public static void OnWaitCommandUI()
    {
        if (!ManualUnitControlPlugin.StartSlotsEmpty.Value || _clearedThisRound) return;
        _clearedThisRound = true;

        try
        {
            var sinMgr = Singleton<SinManager>.Instance;
            if (sinMgr == null) return;
            ClearControllableFaction(sinMgr.GetActionListByFaction(UNIT_FACTION.PLAYER));
            ClearControllableFaction(sinMgr.GetActionListByFaction(UNIT_FACTION.ENEMY));
        }
        catch (Exception ex)
        {
            ManualUnitControlPlugin.Logger.LogWarning($"[MUC] StartSlotsEmpty error: {ex.Message}");
        }
    }

    private static void ClearControllableFaction(Il2CppSystem.Collections.Generic.List<SinActionModel> slots)
    {
        if (slots == null) return;
        for (int i = 0; i < slots.Count; i++)
        {
            var sa = slots[i];
            if (IsControllableSlot(sa))
                ClearSlot(sa, "StartSlotsEmpty");
        }
    }

    public static bool TryGetPinnedByActionPtr(IntPtr actionPtr, out SinActionModel target)
        => PinnedByActionPtr.TryGetValue(actionPtr, out target);

    public static void UnpinActionPtr(IntPtr actionPtr)
        => PinnedByActionPtr.Remove(actionPtr);

    public static SinActionModel GetPinnedTargetForSlot(int slotId)
        => PinnedBySlotId.TryGetValue(slotId, out var t) ? t : null;

    public static bool IsManuallyPinnedTo(int slotId, int targetSlotId)
        => PinnedBySlotId.TryGetValue(slotId, out var t) && t != null && t.InstanceID == targetSlotId;

    public static bool HasCrossFactionPin(BattleUnitModel unit)
    {
        if (unit == null) return false;
        try
        {
            var slots = unit.GetSinActionList();
            if (slots == null) return false;
            for (int i = 0; i < slots.Count; i++)
            {
                var sa = slots[i];
                if (sa != null && PinnedBySlotId.TryGetValue(sa.InstanceID, out var tgt) && tgt != null && tgt.GetFaction() == sa.GetFaction())
                    return true;
            }
        }
        catch { }
        return false;
    }

    public static void ApplyManualSkill(SinActionModel sa, int skillId, bool reapplyPrevTarget = true)
    {
        if (sa == null || sa.UnitModel == null) return;

        var u = sa.UnitModel;
        int slotIdx = sa.GetSlotIndex();
        int beforeSlots = -1;
        try { beforeSlots = u.GetSinActionList()?.Count ?? -1; } catch { }

        SinActionModel prevTarget = GetPinnedTargetForSlot(sa.InstanceID);
        if (prevTarget == null)
        {
            try { prevTarget = sa.CurrentBattleAction?.GetMainTargetSinAction(); } catch { }
        }

        IsApplyingManualSkill = true;
        try
        {
            var oldAction = sa.CurrentBattleAction;
            if (oldAction != null)
            {
                try { Singleton<BattleActionModelManager>.Instance?.RemoveDuel(oldAction); } catch { }
                PinnedByActionPtr.Remove(((Il2CppObjectBase)oldAction).Pointer);
            }

            if (sa.currentSelectSin != null)
                sa.DeSelectSin();

            var partAdd = ((Il2CppObjectBase)sa).TryCast<SinActionModel_Abnormality_Part_Add>();
            var asst = ((Il2CppObjectBase)u).TryCast<BattleUnitModel_Assistant>();
            var enemy = ((Il2CppObjectBase)u).TryCast<BattleUnitModel_Enemy>();
            var part = ((Il2CppObjectBase)u).TryCast<BattleUnitModel_Abnormality_Part>();
            var ab = ((Il2CppObjectBase)u).TryCast<BattleUnitModel_Abnormality>();

            if (partAdd != null) partAdd.SetSkill(skillId);
            else if (asst != null && asst.PatternScript != null) asst.PatternScript.AddSkillToSlot(skillId, slotIdx);
            else if (enemy != null && enemy.PatternScript != null) enemy.PatternScript.AddSkillToSlot(skillId, slotIdx);
            else if (part != null && part.Abnormality?.PatternScript != null) part.Abnormality.PatternScript.AddSkillToSlot(skillId, slotIdx);
            else if (ab != null && ab.PatternScript != null) ab.PatternScript.AddSkillToSlot(skillId, slotIdx);
            else ManualUnitControlPlugin.Logger.LogWarning($"[MUC] No skill-swap path for slot#{sa.InstanceID} ({DescribeSlotOwner(sa)}).");
        }
        catch (Exception ex)
        {
            ManualUnitControlPlugin.Logger.LogError($"[MUC] ApplyManualSkill failed (unit#{u.InstanceID} slot={slotIdx} skill={skillId}): {ex}");
        }
        finally
        {
            IsApplyingManualSkill = false;
        }

        int afterSlots = -1, curSelId = -1, curBaId = -1;
        bool hidden = false;
        try { afterSlots = u.GetSinActionList()?.Count ?? -1; } catch { }
        try { curSelId = sa.currentSelectSin?.GetSkill()?.GetID() ?? -1; } catch { }
        try { curBaId = sa.CurrentBattleAction?.Skill?.GetID() ?? -1; } catch { }
        try { hidden = sa.IsHidden(); } catch { }

        ManualUnitControlPlugin.Logger.LogInfo(
            $"[MUC] Swap [{sa.GetFaction()}] unit#{u.InstanceID} slot#{sa.InstanceID}(idx={slotIdx}) -> skill={skillId} | slots {beforeSlots}->{afterSlots} hidden={hidden} curSel={curSelId} curBA={curBaId}");

        if (reapplyPrevTarget && prevTarget != null && !prevTarget.IsDead())
            ApplyManualTarget(sa, prevTarget);
        else
            RefreshSlotAndArrows(sa, filled: curSelId > 0 || curBaId > 0);
    }

    public static void ClearSlot(SinActionModel sa, string logReason = "ManualClear")
    {
        if (sa == null) return;
        try
        {
            var oldAction = GetActionForSlot(sa);
            SinActionModel oldTarget = oldAction?.GetMainTargetSinAction();
            if (oldAction != null)
            {
                try { Singleton<BattleActionModelManager>.Instance?.RemoveDuel(oldAction); } catch { }
                PinnedByActionPtr.Remove(((Il2CppObjectBase)oldAction).Pointer);
                if (oldTarget != null && !IsManuallyPinnedTo(oldTarget.InstanceID, sa.InstanceID))
                {
                    ReleaseOldTarget(oldTarget, oldAction);
                    RefreshSlotVisualOnly(oldTarget, filled: oldTarget.currentSelectSin != null || oldTarget.CurrentBattleAction != null);
                }
            }
            PinnedBySlotId.Remove(sa.InstanceID);

            sa.DeSelectSin();

            int curSelId = -1, curBaId = -1;
            bool hidden = false;
            try { curSelId = sa.currentSelectSin?.GetSkill()?.GetID() ?? -1; } catch { }
            try { curBaId = sa.CurrentBattleAction?.Skill?.GetID() ?? -1; } catch { }
            try { hidden = sa.IsHidden(); } catch { }

            ManualUnitControlPlugin.Logger.LogInfo(
                $"[MUC] Clear({logReason}) [{sa.GetFaction()}] slot#{sa.InstanceID}(idx={sa.GetSlotIndex()}) | hidden={hidden} curSel={curSelId} curBA={curBaId}");

            RefreshSlotAndArrows(sa, filled: false);
        }
        catch (Exception ex)
        {
            ManualUnitControlPlugin.Logger.LogWarning($"[MUC] ClearSlot error: {ex.Message}");
        }
    }

    public static void ApplyManualTarget(SinActionModel sa, SinActionModel targetSa)
    {
        if (sa == null || targetSa == null) return;

        var bam = GetActionForSlot(sa);
        if (bam == null)
        {
            PinnedBySlotId[sa.InstanceID] = targetSa;
            ManualUnitControlPlugin.Logger.LogWarning($"[MUC] Pin saved for slot#{sa.InstanceID} -> #{targetSa.InstanceID}, no BattleActionModel yet.");
            return;
        }

        int actionsBefore = -1;
        try { actionsBefore = sa.UnitModel?.GetSortedActionList()?.Count ?? -1; } catch { }

        var bamm = Singleton<BattleActionModelManager>.Instance;
        SinActionModel oldTarget = GetPinnedTargetForSlot(sa.InstanceID) ?? bam.GetMainTargetSinAction();
        try { bamm?.RemoveDuel(bam); } catch { }
        PinnedByActionPtr.Remove(((Il2CppObjectBase)bam).Pointer);

        if (oldTarget != null && oldTarget.InstanceID != targetSa.InstanceID && !IsManuallyPinnedTo(oldTarget.InstanceID, sa.InstanceID))
        {
            ReleaseOldTarget(oldTarget, bam);
            RefreshSlotVisualOnly(oldTarget, filled: oldTarget.currentSelectSin != null || oldTarget.CurrentBattleAction != null);
        }

        // Properly DeSelectSin() before SelectSin(chosen, target) so Limbus doesn't double-register the action/duel.
        bool isSameFaction = sa.GetFaction() == targetSa.GetFaction();
        if (!isSameFaction && sa.currentSelectSin != null)
        {
            var chosen = sa.currentSelectSin;
            IsApplyingManualSkill = true;
            _inPinApply = true;
            try
            {
                sa.DeSelectSin();
                sa.SelectSin(chosen, targetSa);
                if (sa.currentSelectSin == null)
                    sa.SelectSin(chosen);
            }
            catch (Exception ex)
            {
                ManualUnitControlPlugin.Logger.LogWarning($"[MUC] SelectSin(2) warning: {ex.Message}");
            }
            finally
            {
                _inPinApply = false;
                IsApplyingManualSkill = false;
            }
        }

        bam = GetActionForSlot(sa) ?? bam;
        PinnedBySlotId[sa.InstanceID] = targetSa;
        PinnedByActionPtr[((Il2CppObjectBase)bam).Pointer] = targetSa;
        EnforceTargetOnAction(bam, targetSa);

        var targetBam = GetActionForSlot(targetSa);
        bool isDuelAfterSelect = false;
        try { isDuelAfterSelect = bamm != null && targetBam != null && bamm.IsDuel(bam, targetBam); } catch { }

        bool clashed = ResolveDuelBetween(sa, bam, targetSa, targetBam, bamm, logDetails: true);

        int actionsAfter = -1;
        try { actionsAfter = sa.UnitModel?.GetSortedActionList()?.Count ?? -1; } catch { }

        ManualUnitControlPlugin.Logger.LogInfo(
            $"[MUC] Target [{sa.GetFaction()}] slot#{sa.InstanceID}(spd {ReadDisplaySpeed(sa)}) -> [{targetSa.GetFaction()}] #{targetSa.InstanceID}(spd {ReadDisplaySpeed(targetSa)}) ({DescribeSlotOwner(targetSa)}) | unitActions {actionsBefore}->{actionsAfter} appliedMain=#{bam.GetMainTargetSinAction()?.InstanceID} tgtMain=#{targetBam?.GetMainTargetSinAction()?.InstanceID} duelAfterSelect={isDuelAfterSelect} clashed={clashed}");

        RefreshSlotAndArrows(sa, filled: true);
    }

    private static void ReleaseOldTarget(SinActionModel oldTarget, BattleActionModel prevAttackerBam)
    {
        try
        {
            var oldTgtBam = GetActionForSlot(oldTarget);
            if (oldTgtBam != null)
                Singleton<BattleActionModelManager>.Instance?.RemoveDuel(oldTgtBam);
        }
        catch { }
        try { oldTarget.ReturnToPrevMainTarget(prevAttackerBam); } catch { }
        try { oldTarget.SetOneSidedAttack(prevAttackerBam); } catch { }
        try { oldTarget.CheckOneOnOneDuelState(); } catch { }
    }

    private static bool ResolveDuelBetween(SinActionModel sa, BattleActionModel bam, SinActionModel targetSa, BattleActionModel targetBam, BattleActionModelManager bamm, bool logDetails)
    {
        if (bam == null || targetBam == null || bamm == null) return false;

        bool canClash = ShouldClash(sa, bam, targetSa, targetBam, out string reason);
        bool canDuelBoth = false;
        try { canDuelBoth = BattleActionModel.CanDuelBoth(bam, targetBam); } catch { }

        if (canClash && (canDuelBoth || ManualUnitControlPlugin.ForceClashOverride.Value))
        {
            bool targetPinnedElsewhere = PinnedBySlotId.TryGetValue(targetSa.InstanceID, out var tPin) && tPin != null && tPin.InstanceID != sa.InstanceID;
            if (!targetPinnedElsewhere && targetBam.GetMainTargetSinAction()?.InstanceID != sa.InstanceID)
                EnforceTargetOnAction(targetBam, sa);

            bool alreadyDuel = false;
            try { alreadyDuel = bamm.IsDuel(bam, targetBam); } catch { }

            if (!alreadyDuel)
            {
                try
                {
                    bamm.RemoveDuel(bam);
                    bamm.RemoveDuel(targetBam);
                    bamm.AddDuel(bam, targetBam);
                }
                catch (Exception ex)
                {
                    ManualUnitControlPlugin.Logger.LogWarning($"[MUC] AddDuel warning: {ex.Message}");
                }
            }

            try { sa.CheckOneOnOneDuelState(); } catch { }
            try { targetSa.CheckOneOnOneDuelState(); } catch { }

            bool isDuelNow = false;
            try { isDuelNow = bamm.IsDuel(bam, targetBam); } catch { }
            if (logDetails)
                ManualUnitControlPlugin.Logger.LogInfo($"[MUC] Duel {(alreadyDuel ? "KEEP" : "ADD")} #{sa.InstanceID}<->#{targetSa.InstanceID} reason={reason} canDuelBoth={canDuelBoth} isDuelNow={isDuelNow}");
            return isDuelNow;
        }

        try { if (bamm.IsDuel(bam, targetBam)) bamm.RemoveDuel(bam); } catch { }
        try { targetSa.SetOneSidedAttack(bam); } catch { }
        try { sa.CheckOneOnOneDuelState(); } catch { }
        try { targetSa.CheckOneOnOneDuelState(); } catch { }

        if (logDetails)
            ManualUnitControlPlugin.Logger.LogInfo($"[MUC] Duel SKIP #{sa.InstanceID}->#{targetSa.InstanceID} reason={reason} canDuelBoth={canDuelBoth}");
        return false;
    }

    public static bool ShouldClash(SinActionModel sa, BattleActionModel bam, SinActionModel targetSa, BattleActionModel targetBam, out string reason)
    {
        reason = "none";
        if (sa == null || bam == null || targetSa == null || targetBam == null)
        {
            reason = "missingAction";
            return false;
        }

        bool isSameFaction = sa.GetFaction() == targetSa.GetFaction();
        if (isSameFaction && !ManualUnitControlPlugin.AllowEnemyFriendlyFire.Value && sa.GetFaction() == UNIT_FACTION.ENEMY)
        {
            reason = "sameFactionNoFF";
            return false;
        }

        try
        {
            if (targetBam.Skill != null && !targetBam.Skill.IsAttack())
            {
                reason = "targetNotAttack";
                return false;
            }
        }
        catch { }

        try
        {
            if (bam.Skill != null && bam.Skill.IsDefense() && !bam.IsCanDuelDefense())
            {
                reason = "nonClashDefense";
                return false;
            }
        }
        catch { }

        if (PinnedBySlotId.TryGetValue(targetSa.InstanceID, out var targetPin) && targetPin != null && targetPin.InstanceID != sa.InstanceID)
        {
            reason = "targetPinnedElsewhere";
            return false;
        }

        if (targetBam.GetMainTargetSinAction()?.InstanceID == sa.InstanceID)
        {
            reason = "mutual";
            return true;
        }

        if (ManualUnitControlPlugin.ForceClashOverride.Value)
        {
            reason = "forceOverride";
            return true;
        }

        try
        {
            if (bam.CanChangeMainTargetRegardlessSpeed(targetBam) || targetBam.CanChangeMainTargetRegardlessSpeed(bam))
            {
                reason = "regardlessSpeed";
                return true;
            }
        }
        catch { }

        int selfSpd = ReadDisplaySpeed(sa);
        int tgtSpd = ReadDisplaySpeed(targetSa);
        if (selfSpd > tgtSpd)
        {
            reason = $"speed({selfSpd}>{tgtSpd})";
            return true;
        }

        reason = $"tooSlow({selfSpd}<={tgtSpd})";
        return false;
    }

    public static void ReapplyAllPins()
    {
        if (PinnedBySlotId.Count == 0) return;
        try
        {
            var sinMgr = Singleton<SinManager>.Instance;
            var bamm = Singleton<BattleActionModelManager>.Instance;
            if (sinMgr == null) return;

            var all = new List<SinActionModel>();
            CollectInto(sinMgr.GetActionListByFaction(UNIT_FACTION.PLAYER), all);
            CollectInto(sinMgr.GetActionListByFaction(UNIT_FACTION.ENEMY), all);

            for (int i = 0; i < all.Count; i++)
            {
                var sa = all[i];
                if (sa == null || sa.IsDead()) continue;
                if (!PinnedBySlotId.TryGetValue(sa.InstanceID, out var targetSa)) continue;
                if (targetSa == null || targetSa.IsDead())
                {
                    PinnedBySlotId.Remove(sa.InstanceID);
                    continue;
                }

                var bam = GetActionForSlot(sa);
                if (bam == null) continue;
                PinnedByActionPtr[((Il2CppObjectBase)bam).Pointer] = targetSa;

                var cur = bam.GetMainTargetSinAction();
                if (cur == null || cur.InstanceID != targetSa.InstanceID)
                    EnforceTargetOnAction(bam, targetSa);
            }

            if (bamm != null)
            {
                var handledPairs = new HashSet<long>();
                for (int i = 0; i < all.Count; i++)
                {
                    var sa = all[i];
                    if (sa == null || sa.IsDead()) continue;
                    if (!PinnedBySlotId.TryGetValue(sa.InstanceID, out var targetSa) || targetSa == null || targetSa.IsDead()) continue;

                    int lo = Math.Min(sa.InstanceID, targetSa.InstanceID);
                    int hi = Math.Max(sa.InstanceID, targetSa.InstanceID);
                    long key = ((long)lo << 32) | (uint)hi;
                    if (!handledPairs.Add(key)) continue;

                    var bam = GetActionForSlot(sa);
                    var targetBam = GetActionForSlot(targetSa);
                    ResolveDuelBetween(sa, bam, targetSa, targetBam, bamm, logDetails: false);
                }
            }
        }
        catch (Exception ex)
        {
            ManualUnitControlPlugin.Logger.LogWarning($"[MUC] ReapplyAllPins warning: {ex.Message}");
        }
    }

    private static void CollectInto(Il2CppSystem.Collections.Generic.List<SinActionModel> src, List<SinActionModel> dest)
    {
        if (src == null) return;
        for (int i = 0; i < src.Count; i++)
            if (src[i] != null) dest.Add(src[i]);
    }

    public static void EnforceTargetOnAction(BattleActionModel bam, SinActionModel targetSa)
    {
        if (_inPinApply || bam == null || targetSa == null || targetSa.IsDead()) return;
        _inPinApply = true;
        try
        {
            bam.ChangeMainTargetSinAction(targetSa, targetSa.CurrentBattleAction, forcely: true);
        }
        catch (Exception ex)
        {
            ManualUnitControlPlugin.Logger.LogWarning($"[MUC] ChangeMainTargetSinAction warning: {ex.Message}");
        }
        finally
        {
            _inPinApply = false;
        }
    }

    public static BattleActionModel GetActionForSlot(SinActionModel sa)
    {
        if (sa == null) return null;
        try
        {
            var bam = sa.currentSelectSin?.GetBattleActionModel();
            if (bam != null) return bam;
        }
        catch { }
        try { return sa.CurrentBattleAction ?? sa._currentBattleAction; }
        catch { return null; }
    }

    public static void ResolveTargetPermissions(SinActionModel casterSa, int skillId, out bool allowOpponents, out bool allowSameFaction)
    {
        allowOpponents = true;
        allowSameFaction = false;
        if (casterSa == null) return;

        UNIT_FACTION selfFaction = casterSa.GetFaction();
        if (selfFaction == UNIT_FACTION.ENEMY && ManualUnitControlPlugin.AllowEnemyFriendlyFire.Value)
            allowSameFaction = true;

        SkillModel sk = null;
        try
        {
            var curSk = casterSa.currentSelectSin?.GetSkill() ?? casterSa.CurrentBattleAction?.Skill;
            if (curSk != null && curSk.GetID() == skillId) sk = curSk;
            else sk = SkillOptionBuilder.ResolveStaticSkillModel(skillId);
        }
        catch { }

        try
        {
            if (sk != null && sk.IsSupportSkill())
                allowSameFaction = true;
        }
        catch { }

        var bam = GetActionForSlot(casterSa);
        if (!allowSameFaction && bam != null)
        {
            try
            {
                var unitTargets = bam.GetTargetableUnitList(canAttackAllyAssist: true);
                if (unitTargets != null && unitTargets.Count > 0)
                {
                    int casterCoreId = OwnerCoreId(casterSa.UnitModel);
                    bool sawSame = false, sawOpp = false;
                    for (int i = 0; i < unitTargets.Count; i++)
                    {
                        var u = unitTargets[i];
                        if (u == null) continue;
                        if (u.Faction == selfFaction)
                        {
                            if (OwnerCoreId(u) != casterCoreId) sawSame = true;
                        }
                        else sawOpp = true;
                    }
                    if (sawSame)
                    {
                        allowSameFaction = true;
                        allowOpponents = sawOpp || (selfFaction == UNIT_FACTION.ENEMY);
                    }
                }
            }
            catch { }
        }
    }

    public static bool IsValidTargetFor(SinActionModel casterSa, SinActionModel candidateTarget, bool allowOpponents, bool allowSameFaction)
    {
        if (casterSa == null || candidateTarget == null) return false;
        if (candidateTarget.IsDead() || candidateTarget.IsHidden()) return false;
        if (candidateTarget.InstanceID == casterSa.InstanceID) return false;

        int selfCore = OwnerCoreId(casterSa.UnitModel);
        int tgtCore = OwnerCoreId(candidateTarget.UnitModel);
        if (selfCore >= 0 && selfCore == tgtCore) return false;

        bool isSameFaction = candidateTarget.GetFaction() == casterSa.GetFaction();
        if (isSameFaction)
            return allowSameFaction;

        if (!allowOpponents) return false;
        if (casterSa.UnitModel != null)
        {
            try
            {
                if (casterSa.GetFaction() == UNIT_FACTION.PLAYER && !candidateTarget.IsTargetable(casterSa.UnitModel))
                    return false;
            }
            catch { }
        }
        return true;
    }

    private static void RefreshSlotVisualOnly(SinActionModel sa, bool filled)
    {
        if (sa?.UnitModel == null) return;
        try
        {
            var bom = SingletonBehavior<BattleObjectManager>.Instance;
            if (bom == null) return;

            var view = bom.GetView(sa.UnitModel);
            if (view == null)
            {
                var part = ((Il2CppObjectBase)sa.UnitModel).TryCast<BattleUnitModel_Abnormality_Part>();
                if (part?.Abnormality != null)
                    view = bom.GetView(part.Abnormality);
            }
            var uiMgr = view?.UIManager;
            if (uiMgr == null) return;

            bool handledAbSlot = false;
            var abSlots = uiMgr.AbTargettingUI?.ActionSlotManager?.ActionSlots;
            if (abSlots != null)
            {
                for (int i = 0; i < abSlots.Length; i++)
                {
                    var abSlot = abSlots[i];
                    if (abSlot == null) continue;
                    var slotSa = abSlot.GetActionSlot();
                    if (slotSa != null && slotSa.InstanceID == sa.InstanceID)
                    {
                        handledAbSlot = true;
                        try
                        {
                            if (filled)
                            {
                                abSlot.SetData(sa);
                                abSlot.SetFilled(true);
                                abSlot.SetUIActive(true);
                            }
                            else
                            {
                                abSlot.SetFilled(false);
                                try { uiMgr.SetEmptyEnemyActionSlot(sa); } catch { }
                            }
                        }
                        catch { }
                        break;
                    }
                }
            }

            if (!handledAbSlot && uiMgr.UnitActionUI != null)
            {
                uiMgr.UnitActionUI.UpdateActionSlot(sa);
                if (filled)
                {
                    uiMgr.UnitActionUI.SetFill(sa);
                }
                else
                {
                    if (sa.GetFaction() == UNIT_FACTION.ENEMY)
                    {
                        try { uiMgr.SetEmptyEnemyActionSlot(sa); } catch { }
                    }
                    uiMgr.UnitActionUI.SetEmpty(sa);
                }
            }
        }
        catch { }
    }

    private static void RefreshSlotAndArrows(SinActionModel sa, bool filled)
    {
        RefreshSlotVisualOnly(sa, filled);
        try
        {
            var root = SingletonBehavior<BattleUIRoot>.Instance;
            root?.UpdateEvilStockByCommand();
            root?.ShowAllCharacterTargetArrows();
        }
        catch { }
    }

    public static string DescribeSlotOwner(SinActionModel sa)
    {
        if (sa?.UnitModel == null) return "?";
        try
        {
            var part = ((Il2CppObjectBase)sa.UnitModel).TryCast<BattleUnitModel_Abnormality_Part>();
            if (part != null && part.Abnormality != null)
                return $"{SkillOptionBuilder.Clean(part.Abnormality.GetName())} ({part.GetPartType()})";
            return SkillOptionBuilder.Clean(sa.UnitModel.GetName());
        }
        catch { return $"Unit#{sa.UnitModel.InstanceID}"; }
    }

    public static int ReadDisplaySpeed(SinActionModel sa)
    {
        if (sa == null) return 0;
        try
        {
            int s = sa.GetCurrentSpeed();
            return s >= 100 ? s / 1000 : s;
        }
        catch { return 0; }
    }
}