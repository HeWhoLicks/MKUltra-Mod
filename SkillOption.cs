using UnityEngine;

namespace ManualUnitControl;

internal sealed class SkillOption
{
    public int SkillId;
    public SkillModel Skill;
    public Sprite Icon;
    public Color SinColor;
    public string Name;
    public string Badges;
    public string PowerText;
    public bool IsAiForThisSlot;
    public bool IsAiAnySlot;
    public bool IsDefense;
    public bool IsSupport;
    public bool IsInPool;
}