using System.Collections.Generic;

namespace ManualUnitControl;

internal static class AiSnapshotStore
{
    private static readonly Dictionary<int, Dictionary<int, int>> SlotPicks = new();
    private static readonly Dictionary<int, HashSet<int>> UnitPicks = new();

    public static void Clear()
    {
        SlotPicks.Clear();
        UnitPicks.Clear();
    }

    public static void RecordSlotPick(int unitId, int slotIndex, int skillId)
    {
        if (unitId < 0 || skillId <= 0) return;
        if (!SlotPicks.TryGetValue(unitId, out var perSlot))
        {
            perSlot = new Dictionary<int, int>();
            SlotPicks[unitId] = perSlot;
        }
        perSlot[slotIndex] = skillId;
        RecordUnitPick(unitId, skillId);
    }

    public static void RecordUnitPick(int unitId, int skillId)
    {
        if (unitId < 0 || skillId <= 0) return;
        if (!UnitPicks.TryGetValue(unitId, out var set))
        {
            set = new HashSet<int>();
            UnitPicks[unitId] = set;
        }
        set.Add(skillId);
    }

    public static int GetPickedForSlot(int unitId, int slotIndex)
    {
        if (SlotPicks.TryGetValue(unitId, out var perSlot) && perSlot.TryGetValue(slotIndex, out int id))
            return id;
        return -1;
    }

    public static HashSet<int> GetPickedSet(int unitId)
        => UnitPicks.TryGetValue(unitId, out var set) ? set : null;
}