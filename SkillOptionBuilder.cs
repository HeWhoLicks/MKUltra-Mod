using System.Collections.Generic;
using System.Text;
using Il2CppInterop.Runtime.InteropTypes;
using UnityEngine;

namespace ManualUnitControl;

internal static class SkillOptionBuilder
{
    private static readonly Dictionary<int, SkillModel> FallbackSkillCache = new();

    public static void ClearCache() => FallbackSkillCache.Clear();

    public static SkillModel ResolveStaticSkillModel(int skillId)
    {
        if (skillId <= 0) return null;
        if (FallbackSkillCache.TryGetValue(skillId, out var cached) && cached != null)
            return cached;
        try
        {
            var sdata = Singleton<StaticDataManager>.Instance?.SkillList?.GetData(skillId);
            if (sdata != null)
            {
                var sk = new SkillModel(sdata, 1, 4);
                FallbackSkillCache[skillId] = sk;
                return sk;
            }
        }
        catch { }
        return null;
    }

    public static List<SkillOption> Build(BattleUnitModel unit, SinActionModel slot, bool showAllSkills)
    {
        var result = new List<SkillOption>();
        if (unit == null || slot == null) return result;

        var part = ((Il2CppObjectBase)unit).TryCast<BattleUnitModel_Abnormality_Part>();
        BattleUnitModel_Abnormality coreAb = part?.Abnormality;

        var byId = new Dictionary<int, SkillModel>();
        CollectSkillModels(unit, byId);
        if (part != null && coreAb != null)
            CollectSkillModels(coreAb, byId);

        var poolIds = new HashSet<int>();
        if (part != null)
        {
            try
            {
                var pPool = part.GetSkillPool();
                if (pPool != null)
                {
                    var e = pPool.GetEnumerator();
                    while (e.MoveNext())
                        if (e.Current.Key > 0 && e.Current.Value > 0) poolIds.Add(e.Current.Key);
                }
            }
            catch { }
        }
        if (poolIds.Count == 0) CollectOriginalPool(unit, poolIds);
        if (poolIds.Count == 0 && coreAb != null) CollectOriginalPool(coreAb, poolIds);

        var defIds = new HashSet<int>();
        CollectDefenseIds(unit, defIds);
        if (coreAb != null) CollectDefenseIds(coreAb, defIds);

        int unitId = unit.InstanceID;
        int slotIdx = slot.GetSlotIndex();
        int aiSlotSkill = AiSnapshotStore.GetPickedForSlot(unitId, slotIdx);
        var aiSet = new HashSet<int>();
        var uPicks = AiSnapshotStore.GetPickedSet(unitId);
        if (uPicks != null) foreach (int id in uPicks) aiSet.Add(id);
        if (coreAb != null)
        {
            var cPicks = AiSnapshotStore.GetPickedSet(coreAb.InstanceID);
            if (cPicks != null) foreach (int id in cPicks) aiSet.Add(id);
        }
        int curEquippedId = -1;
        try { curEquippedId = (slot.currentSelectSin?.GetSkill() ?? slot.CurrentBattleAction?.Skill)?.GetID() ?? -1; } catch { }
        if (curEquippedId > 0) aiSet.Add(curEquippedId);

        var chosenIds = new HashSet<int>();
        if (showAllSkills || poolIds.Count == 0)
        {
            foreach (int id in byId.Keys) chosenIds.Add(id);
            foreach (int id in defIds) chosenIds.Add(id);
            foreach (int id in aiSet) chosenIds.Add(id);
        }
        else
        {
            foreach (int id in poolIds) chosenIds.Add(id);
            foreach (int id in defIds) chosenIds.Add(id);
            foreach (int id in aiSet) chosenIds.Add(id);
        }

        foreach (int id in chosenIds)
        {
            if (!byId.TryGetValue(id, out var sk) || sk == null)
                sk = ResolveStaticSkillModel(id);

            bool isDef = defIds.Contains(id);
            bool isSup = false;
            string name = $"Skill #{id}";
            string powerText = "";
            Sprite icon = null;
            Color sinColor = new Color(0.75f, 0.68f, 0.54f, 1f);

            if (sk != null)
            {
                try { name = sk.GetSkillName(); } catch { }
                try { if (sk.IsDefense()) isDef = true; } catch { }
                try { isSup = sk.IsSupportSkill(); } catch { }
                try { icon = sk.GetSkillSprite(); } catch { }
                try { sinColor = GetSinColor(sk); } catch { }
                try
                {
                    int basePow = sk.GetSkillDefaultPower();
                    var coins = sk.CoinList;
                    int coinCount = (coins != null && coins.Count > 0) ? coins.Count : Mathf.Max(1, sk.GetCoinNum());
                    int coinScale = (coins != null && coins.Count > 0 && coins[0] != null) ? coins[0]._scale : sk.GetCoinScale();
                    OPERATOR_TYPE op = (coins != null && coins.Count > 0 && coins[0] != null) ? coins[0]._operatorType : sk.GetCoinOperatorType();
                    string sign = op == OPERATOR_TYPE.SUB ? "-" : "+";
                    powerText = $"{basePow}{sign}{coinScale} x{coinCount}";
                }
                catch { }
            }

            bool isAiSlot = (aiSlotSkill > 0 && id == aiSlotSkill) || (aiSlotSkill <= 0 && id == curEquippedId);
            bool isAiAny = aiSet.Contains(id);
            bool isPool = poolIds.Contains(id);

            var badges = new StringBuilder();
            if (isAiSlot) badges.Append("AI");
            else if (isAiAny) badges.Append("AI*");
            if (isDef)
            {
                if (badges.Length > 0) badges.Append(' ');
                badges.Append("DEF");
            }
            if (isSup)
            {
                if (badges.Length > 0) badges.Append(' ');
                badges.Append("SUP");
            }
            if (badges.Length == 0 && isPool) badges.Append("POOL");

            result.Add(new SkillOption
            {
                SkillId = id,
                Skill = sk,
                Icon = icon,
                SinColor = sinColor,
                Name = Clean(name),
                Badges = badges.ToString(),
                PowerText = powerText,
                IsAiForThisSlot = isAiSlot,
                IsAiAnySlot = isAiAny,
                IsDefense = isDef,
                IsSupport = isSup,
                IsInPool = isPool
            });
        }

        result.Sort((a, b) =>
        {
            int ra = a.IsAiForThisSlot ? 0 : (a.IsAiAnySlot ? 1 : (a.IsInPool ? 2 : (a.IsDefense ? 4 : 3)));
            int rb = b.IsAiForThisSlot ? 0 : (b.IsAiAnySlot ? 1 : (b.IsInPool ? 2 : (b.IsDefense ? 4 : 3)));
            int c = ra.CompareTo(rb);
            return c != 0 ? c : a.SkillId.CompareTo(b.SkillId);
        });

        return result;
    }

    private static void CollectSkillModels(BattleUnitModel u, Dictionary<int, SkillModel> byId)
    {
        try
        {
            var skills = u.GetSkillList();
            if (skills == null) return;
            for (int i = 0; i < skills.Count; i++)
            {
                var sk = skills[i];
                if (sk == null) continue;
                int id = sk.GetID();
                if (id > 0 && !byId.ContainsKey(id)) byId[id] = sk;
            }
        }
        catch { }
    }

    private static void CollectOriginalPool(BattleUnitModel u, HashSet<int> poolIds)
    {
        try
        {
            var pool = u.GetOriginalSkillPool();
            if (pool == null) return;
            var e = pool.GetEnumerator();
            while (e.MoveNext())
                if (e.Current.Key > 0 && e.Current.Value > 0) poolIds.Add(e.Current.Key);
        }
        catch { }
    }

    private static void CollectDefenseIds(BattleUnitModel u, HashSet<int> defIds)
    {
        try
        {
            var defs = u.GetDefenseSkillIDList();
            if (defs == null) return;
            for (int i = 0; i < defs.Count; i++)
                if (defs[i] > 0) defIds.Add(defs[i]);
        }
        catch { }
    }

    private static Color GetSinColor(SkillModel sk)
    {
        ATTRIBUTE_TYPE attr = (ATTRIBUTE_TYPE)12;
        try
        {
            var ov = sk.OverwriteAttributeType();
            if ((int)ov != 12 && (int)ov != 11) attr = ov;
            else attr = sk.GetAttributeType();
        }
        catch { }
        return (int)attr switch
        {
            0 => new Color(0.84f, 0.22f, 0.22f, 1f),
            1 => new Color(0.92f, 0.45f, 0.16f, 1f),
            2 => new Color(0.93f, 0.74f, 0.20f, 1f),
            3 => new Color(0.32f, 0.72f, 0.28f, 1f),
            4 => new Color(0.18f, 0.65f, 0.88f, 1f),
            5 => new Color(0.24f, 0.36f, 0.82f, 1f),
            6 => new Color(0.60f, 0.28f, 0.82f, 1f),
            _ => new Color(0.75f, 0.68f, 0.54f, 1f),
        };
    }

    internal static string Clean(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        return s.Replace("\r\n", " ").Replace("\n", " ").Replace("\r", " ").Trim();
    }
}