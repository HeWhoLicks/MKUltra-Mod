using System.Collections.Generic;
using BattleUI.Abnormality;
using BattleUI.BattleUnit;
using Il2CppInterop.Runtime.InteropTypes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ManualUnitControl;

internal sealed class FieldSlotTracker
{
    public readonly List<TrackedFieldSlot> AllSlots = new();
    private readonly List<TrackedFieldSlot> _pool = new(48);
    private readonly HashSet<int> _seenIds = new();
    private readonly Dictionary<int, Canvas> _rtCanvasCache = new();
    private readonly Il2CppStructArray<Vector3> _corners = new(4L);
    private Camera _cachedMainCam;
    private int _cursor;

    private const float HitPaddingPx = 12f;
    private const float MinHitSizePx = 50f;

    public void ClearCache()
    {
        AllSlots.Clear();
        _rtCanvasCache.Clear();
        _cachedMainCam = null;
        _cursor = 0;
    }

    public void Refresh()
    {
        AllSlots.Clear();
        _seenIds.Clear();
        _cursor = 0;

        var bom = SingletonBehavior<BattleObjectManager>.Instance;
        var sinMgr = Singleton<SinManager>.Instance;
        if (bom == null || sinMgr == null) return;

        if (_cachedMainCam == null || !_cachedMainCam.isActiveAndEnabled)
            _cachedMainCam = Camera.main;

        CollectFromAliveViews(bom, UNIT_FACTION.PLAYER);
        CollectFromAliveViews(bom, UNIT_FACTION.ENEMY);
        CollectFallbackFromFaction(bom, sinMgr, UNIT_FACTION.PLAYER);
        CollectFallbackFromFaction(bom, sinMgr, UNIT_FACTION.ENEMY);
    }

    private void CollectFromAliveViews(BattleObjectManager bom, UNIT_FACTION faction)
    {
        var views = bom.GetAliveViewList(faction, isIncludeDisableDie: false, isIncludeAssist: true);
        if (views == null) return;

        for (int i = 0; i < views.Count; i++)
        {
            var view = views[i];
            if (view == null || view.UIManager == null) continue;
            var uiMgr = view.UIManager;

            if (uiMgr.AbTargettingUI != null && uiMgr.AbTargettingUI.ActionSlotManager != null)
            {
                var abSlots = uiMgr.AbTargettingUI.ActionSlotManager.ActionSlots;
                if (abSlots != null)
                {
                    for (int j = 0; j < abSlots.Length; j++)
                    {
                        var abSlot = abSlots[j];
                        if (abSlot == null || !abSlot.gameObject.activeInHierarchy || !abSlot.IsActive()) continue;
                        var sa = abSlot.GetActionSlot();
                        if (sa == null || sa.IsDead() || sa.IsHidden()) continue;
                        if (!_seenIds.Add(sa.InstanceID)) continue;

                        var rt = abSlot.Rect_Slot ?? abSlot.GetComponent<RectTransform>();
                        if (rt != null && TryGetScreenRect(rt, out var rect, out var center))
                            AddSlot(sa, sa.UnitModel, view, rt, abSlot, rect, center);
                    }
                }
            }

            if (uiMgr.UnitActionUI != null && uiMgr.UnitActionUI._actionSlotUIList != null)
            {
                var list = uiMgr.UnitActionUI._actionSlotUIList;
                for (int k = 0; k < list.Count; k++)
                {
                    var slotUi = list[k];
                    if (slotUi == null || !slotUi.gameObject.activeInHierarchy) continue;
                    var sa = slotUi._sinAction;
                    if (sa == null || sa.IsDead() || sa.IsHidden()) continue;
                    if (!_seenIds.Add(sa.InstanceID)) continue;

                    var rt = slotUi.GetRect ?? slotUi.GetComponent<RectTransform>();
                    if (rt != null && TryGetScreenRect(rt, out var rect, out var center))
                        AddSlot(sa, sa.UnitModel, view, rt, null, rect, center);
                }
            }
        }
    }

    private void CollectFallbackFromFaction(BattleObjectManager bom, SinManager sinMgr, UNIT_FACTION faction)
    {
        var list = sinMgr.GetActionListByFaction(faction);
        if (list == null) return;

        for (int i = 0; i < list.Count; i++)
        {
            var sa = list[i];
            if (sa == null || sa.IsDead() || sa.IsHidden()) continue;
            if (_seenIds.Contains(sa.InstanceID)) continue;
            var u = sa.UnitModel;
            if (u == null) continue;

            var view = bom.GetView(u);
            if (view == null)
            {
                var part = ((Il2CppObjectBase)u).TryCast<BattleUnitModel_Abnormality_Part>();
                if (part?.Abnormality != null)
                    view = bom.GetView(part.Abnormality);
            }
            if (view == null || view.UIManager == null) continue;

            Transform t = null;
            if (view.UIManager.IsAbnormalityUnit())
                t = view.UIManager.GetTargetActionSlotTransform(sa);
            if (t == null)
                t = view.UIManager.GetActionSlotTransform(sa);

            var rt = t != null ? t.GetComponent<RectTransform>() : null;
            if (rt != null && TryGetScreenRect(rt, out var rect, out var center))
            {
                _seenIds.Add(sa.InstanceID);
                AddSlot(sa, u, view, rt, null, rect, center);
            }
            else if (TryProjectFallbackOverhead(view, sa.GetSlotIndex(), out rect, out center))
            {
                _seenIds.Add(sa.InstanceID);
                AddSlot(sa, u, view, null, null, rect, center);
            }
        }
    }

    private void AddSlot(SinActionModel sa, BattleUnitModel u, BattleUnitView view, RectTransform rt, AbnormalityTargetActionSlot abSlot, Rect screenRect, Vector2 center)
    {
        TrackedFieldSlot ts = _cursor < _pool.Count ? _pool[_cursor++] : null;
        if (ts == null)
        {
            ts = new TrackedFieldSlot();
            _pool.Add(ts);
            _cursor++;
        }

        ts.SinAction = sa;
        ts.UnitModel = u;
        ts.UnitView = view;
        ts.RectTransform = rt;
        ts.AbSlot = abSlot;
        ts.ScreenRect = screenRect;
        ts.ScreenCenter = center;
        ts.SinActionId = sa.InstanceID;
        ts.Faction = sa.GetFaction();
        bool unitAct = false;
        try { unitAct = sa.IsActionable() && (u?.IsActionable() ?? false); } catch { }
        ts.IsActionable = unitAct;
        ts.IsControllable = ManualControlState.IsControllableSlot(sa);

        AllSlots.Add(ts);
    }

    public TrackedFieldSlot FindControllableAt(Vector2 screenPos)
    {
        TrackedFieldSlot best = null;
        float bestDist = float.MaxValue;
        for (int i = 0; i < AllSlots.Count; i++)
        {
            var s = AllSlots[i];
            if (!s.IsControllable || !s.IsActionable) continue;
            if (s.ScreenRect.Contains(screenPos))
            {
                float d = (s.ScreenCenter - screenPos).sqrMagnitude;
                if (d < bestDist) { bestDist = d; best = s; }
            }
        }
        return best;
    }

    public TrackedFieldSlot FindValidTargetAt(Vector2 screenPos, SinActionModel casterSa, bool allowOpponents, bool allowSameFaction)
    {
        TrackedFieldSlot best = null;
        float bestDist = float.MaxValue;
        for (int i = 0; i < AllSlots.Count; i++)
        {
            var s = AllSlots[i];
            if (!ManualControlState.IsValidTargetFor(casterSa, s.SinAction, allowOpponents, allowSameFaction)) continue;
            if (s.ScreenRect.Contains(screenPos))
            {
                float d = (s.ScreenCenter - screenPos).sqrMagnitude;
                if (d < bestDist) { bestDist = d; best = s; }
            }
        }
        return best;
    }

    public TrackedFieldSlot FindBySinAction(SinActionModel sa)
    {
        if (sa == null) return null;
        int id = sa.InstanceID;
        for (int i = 0; i < AllSlots.Count; i++)
            if (AllSlots[i].SinActionId == id) return AllSlots[i];
        return null;
    }

    private bool TryGetScreenRect(RectTransform rt, out Rect screenRect, out Vector2 center)
    {
        screenRect = default;
        center = default;
        if (rt == null) return false;

        int id = rt.GetInstanceID();
        if (!_rtCanvasCache.TryGetValue(id, out var canvas) || canvas == null)
        {
            canvas = rt.GetComponentInParent<Canvas>();
            if (canvas != null) _rtCanvasCache[id] = canvas;
        }

        Camera cam = null;
        if (canvas != null && (int)canvas.renderMode != 0)
        {
            cam = canvas.worldCamera != null ? canvas.worldCamera : (_cachedMainCam ?? (_cachedMainCam = Camera.main));
            if (cam == null) return false;
        }

        rt.GetWorldCorners(_corners);
        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        for (int i = 0; i < 4; i++)
        {
            Vector3 p = cam != null ? cam.WorldToScreenPoint(_corners[i]) : _corners[i];
            if (cam != null && p.z < 0f) return false;
            if (p.x < minX) minX = p.x;
            if (p.y < minY) minY = p.y;
            if (p.x > maxX) maxX = p.x;
            if (p.y > maxY) maxY = p.y;
        }

        center = new Vector2((minX + maxX) * 0.5f, (minY + maxY) * 0.5f);
        float w = Mathf.Max((maxX - minX) + HitPaddingPx * 2f, MinHitSizePx);
        float h = Mathf.Max((maxY - minY) + HitPaddingPx * 2f, MinHitSizePx);
        screenRect = new Rect(center.x - w * 0.5f, center.y - h * 0.5f, w, h);
        return true;
    }

    private bool TryProjectFallbackOverhead(BattleUnitView view, int slotIdx, out Rect rect, out Vector2 center)
    {
        rect = default;
        center = default;
        Camera cam = _cachedMainCam ?? (_cachedMainCam = Camera.main);
        if (cam == null || view == null) return false;

        Vector3 worldPos = view.UIManager?.RectUpperPivot != null
            ? view.UIManager.RectUpperPivot.position
            : view.transform.position + new Vector3(0f, 2.6f, 0f);
        Vector3 sp = cam.WorldToScreenPoint(worldPos);
        if (sp.z < 0f) return false;

        center = new Vector2(sp.x + slotIdx * 56f, sp.y);
        rect = new Rect(center.x - 28f, center.y - 28f, 56f, 56f);
        return true;
    }
}