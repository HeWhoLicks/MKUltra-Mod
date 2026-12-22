using BattleUI.Abnormality;
using UnityEngine;

namespace ManualUnitControl;

internal sealed class TrackedFieldSlot
{
    public SinActionModel SinAction;
    public BattleUnitModel UnitModel;
    public BattleUnitView UnitView;
    public RectTransform RectTransform;
    public AbnormalityTargetActionSlot AbSlot;
    public Rect ScreenRect;
    public Vector2 ScreenCenter;
    public int SinActionId;
    public bool IsControllable;
    public bool IsActionable;
    public UNIT_FACTION Faction;
}