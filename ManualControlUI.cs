using System;
using System.Collections.Generic;
using System.Reflection;
using BattleUI;
using BattleUI.Operation;
using BattleUI.UIRoot;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ManualUnitControl;

public class ManualControlUI : MonoBehaviour
{
    private enum UiState { Idle, TrayOpen, Aiming }

    private sealed class TileVisual
    {
        public GameObject Root;
        public RectTransform Rect;
        public Image Bg;
        public Image Border;
        public Image Icon;
        public TextMeshProUGUI BadgeText;
        public TextMeshProUGUI NameText;
        public TextMeshProUGUI PowerText;
    }

    private sealed class ArrowPoolVisual
    {
        public readonly List<RectTransform> Segs = new();
        public readonly List<Image> SegImgs = new();
        public RectTransform HeadRect;
        public Image HeadImg;
    }

    internal static ManualControlUI Instance;

    private const int MaxSkillTiles = 12;
    private const int ArrowSegments = 16;
    private const int MaxArrows = 12;
    private const int MaxRings = 24;
    private const float TileW = 92f;
    private const float TileH = 104f;

    private readonly FieldSlotTracker _tracker = new();
    private readonly List<SkillOption> _currentOptions = new();
    private readonly List<TileVisual> _tiles = new();
    private readonly List<ArrowPoolVisual> _arrows = new();
    private readonly List<RectTransform> _ringRects = new();
    private readonly List<Image> _ringImgs = new();

    private UiState _state = UiState.Idle;
    private SinActionModel _activeSlot;
    private int _aimSkillId = -1;
    private bool _aimAllowOpponents = true;
    private bool _aimAllowSameFaction;
    private int _aimStartFrame;
    private Vector2 _aimStartMouse;

    private TrackedFieldSlot _hoveredControllable;
    private TrackedFieldSlot _hoveredTarget;
    private int _hoveredTileIndex = -1;
    private bool _showAllSkills;
    private bool _showStatusPill = true;

    private GameObject _canvasObj;
    private Canvas _canvas;
    private RectTransform _canvasRect;
    private GameObject _trayRoot;
    private RectTransform _trayRect;
    private CanvasGroup _trayCg;
    private TextMeshProUGUI _trayHeaderText;
    private RectTransform _clearBtnRect;
    private RectTransform _allBtnRect;
    private TextMeshProUGUI _allBtnText;
    private GameObject _tooltipRoot;
    private RectTransform _tooltipRect;
    private TextMeshProUGUI _tooltipText;
    private GameObject _aimTagRoot;
    private RectTransform _aimTagRect;
    private Image _aimTagBg;
    private TextMeshProUGUI _aimTagText;
    private GameObject _arrowLayer;
    private GameObject _ringLayer;

    private float _trayFadeAlpha;
    private Vector2 _trayAnchorScreen;
    private bool _wasInCommand;

    private Sprite _whiteSprite;
    private Sprite _ringSprite;
    private Sprite _arrowHeadSprite;
    private TMP_FontAsset _cachedFont;

    private bool _ruinaReflectionChecked;
    private Type _ruinaPluginType;
    private PropertyInfo _ruinaActiveProp;
    private PropertyInfo _ruinaCtrlProp;
    private FieldInfo _ruinaStateField;

    private bool _hoverClearBtn;
    private bool _hoverAllBtn;

    private Rect _pillRect = new Rect(14f, 14f, 360f, 64f);

    public ManualControlUI(IntPtr ptr) : base(ptr) { }

    private void Awake()
    {
        Instance = this;
        _showAllSkills = ManualUnitControlPlugin.ShowAllSkillsDefault.Value;
    }

    internal void OnLeaveCommandPhase()
    {
        _state = UiState.Idle;
        _activeSlot = null;
        _aimSkillId = -1;
        _hoveredControllable = null;
        _hoveredTarget = null;
        _hoveredTileIndex = -1;
        _trayFadeAlpha = 0f;
        if (_trayRoot != null && _trayRoot.activeSelf) _trayRoot.SetActive(false);
        if (_tooltipRoot != null && _tooltipRoot.activeSelf) _tooltipRoot.SetActive(false);
        if (_aimTagRoot != null && _aimTagRoot.activeSelf) _aimTagRoot.SetActive(false);
        HideAllOverlays();
    }

    internal bool ShouldSuppressVanillaWorldClick()
    {
        if (!ManualControlState.IsInCommandPhase() || IsBlockingPopupOpen()) return false;
        if (Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt)) return false;
        if (_state == UiState.Aiming) return true;
        if (IsPointerOverTray()) return true;
        if (_hoveredControllable != null && !IsVanillaOrRuinaAiming()) return true;
        return false;
    }

    internal bool ShouldSuppressVanillaAbClick() => ShouldSuppressVanillaWorldClick();

    private void Update()
    {
        try
        {
            if (Input.GetKeyDown(ManualUnitControlPlugin.ToggleKey.Value))
                _showStatusPill = !_showStatusPill;

            bool inCmd = ManualControlState.IsInCommandPhase();
            if (!inCmd || IsBlockingPopupOpen())
            {
                if (_wasInCommand)
                {
                    OnLeaveCommandPhase();
                    _wasInCommand = false;
                }
                return;
            }

            _wasInCommand = true;
            EnsureCanvasInitialized();
            BindCanvasCamera();
            SyncFontIfNeeded();
            _tracker.Refresh();

            Vector2 mouse = new Vector2(Input.mousePosition.x, Input.mousePosition.y);
            UpdateHoverState(mouse);
            HandleInput(mouse);
            if (_activeSlot != null && !ManualControlState.IsControllableSlot(_activeSlot)) CloseTray();
            UpdateTrayVisuals(mouse, Time.unscaledDeltaTime);
            RenderRingsAndArrows(mouse);
        }
        catch (Exception ex)
        {
            ManualUnitControlPlugin.Logger.LogWarning($"[MUC] UI Update warning: {ex.Message}");
        }
    }

    private void OnGUI()
    {
        if (!_showStatusPill || !ManualControlState.IsInCommandPhase() || IsBlockingPopupOpen()) return;
        try
        {
            GUILayout.BeginArea(_pillRect, GUI.skin.box);
            GUILayout.Label($"<b>ManualUnitControl v0.3.1</b> [{ManualUnitControlPlugin.ToggleKey.Value}]");
            GUILayout.BeginHorizontal();
            ManualUnitControlPlugin.ControlAssistants.Value = GUILayout.Toggle(ManualUnitControlPlugin.ControlAssistants.Value, "Assist");
            ManualUnitControlPlugin.ControlEnemies.Value = GUILayout.Toggle(ManualUnitControlPlugin.ControlEnemies.Value, "Enemy");
            ManualUnitControlPlugin.StartSlotsEmpty.Value = GUILayout.Toggle(ManualUnitControlPlugin.StartSlotsEmpty.Value, "Empty");
            ManualUnitControlPlugin.AllowEnemyFriendlyFire.Value = GUILayout.Toggle(ManualUnitControlPlugin.AllowEnemyFriendlyFire.Value, "EnemyFF");
            ManualUnitControlPlugin.ForceClashOverride.Value = GUILayout.Toggle(ManualUnitControlPlugin.ForceClashOverride.Value, "ForceClash");
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }
        catch { }
    }

    private void UpdateHoverState(Vector2 mouse)
    {
        _hoveredTileIndex = -1;
        _hoverClearBtn = false;
        _hoverAllBtn = false;

        bool overTray = IsPointerOverTray(mouse);
        if (overTray && _trayRoot != null && _trayRoot.activeInHierarchy)
        {
            _hoverClearBtn = RectContains(_clearBtnRect, mouse);
            _hoverAllBtn = RectContains(_allBtnRect, mouse);
            for (int i = 0; i < _currentOptions.Count && i < _tiles.Count; i++)
            {
                if (_tiles[i].Root.activeInHierarchy && RectContains(_tiles[i].Rect, mouse))
                {
                    _hoveredTileIndex = i;
                    break;
                }
            }
        }

        _hoveredControllable = overTray ? null : _tracker.FindControllableAt(mouse);
        _hoveredTarget = (_state == UiState.Aiming && !overTray)
            ? _tracker.FindValidTargetAt(mouse, _activeSlot, _aimAllowOpponents, _aimAllowSameFaction)
            : null;
    }

    private void HandleInput(Vector2 mouse)
    {
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            if (_state == UiState.Aiming)
            {
                _state = _activeSlot != null ? UiState.TrayOpen : UiState.Idle;
                _aimSkillId = -1;
            }
            else if (_state == UiState.TrayOpen) CloseTray();
            return;
        }

        if (Input.GetMouseButtonDown(1))
        {
            if (_state == UiState.Aiming)
            {
                _state = _activeSlot != null ? UiState.TrayOpen : UiState.Idle;
                _aimSkillId = -1;
                return;
            }
            if (_state == UiState.TrayOpen && !IsPointerOverTray(mouse) && _hoveredControllable == null)
            {
                CloseTray();
                return;
            }
            if (_hoveredControllable?.SinAction != null)
            {
                ManualControlState.ClearSlot(_hoveredControllable.SinAction);
                if (_activeSlot != null && _activeSlot.InstanceID == _hoveredControllable.SinActionId)
                    RebuildTrayOptions();
                return;
            }
            CloseTray();
            return;
        }

        if (Input.GetMouseButtonDown(0))
        {
            if (Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt)) return;

            if (_hoverClearBtn && _activeSlot != null)
            {
                ManualControlState.ClearSlot(_activeSlot);
                _aimSkillId = -1;
                _state = UiState.TrayOpen;
                RebuildTrayOptions();
                return;
            }
            if (_hoverAllBtn && _activeSlot != null)
            {
                _showAllSkills = !_showAllSkills;
                RebuildTrayOptions();
                return;
            }
            if (_hoveredTileIndex >= 0 && _hoveredTileIndex < _currentOptions.Count && _activeSlot != null)
            {
                BeginAiming(_currentOptions[_hoveredTileIndex].SkillId, mouse);
                return;
            }
            if (_state == UiState.Aiming && _activeSlot != null && _aimSkillId > 0)
            {
                if (_hoveredTarget?.SinAction != null)
                {
                    CommitAim(_hoveredTarget.SinAction);
                    return;
                }
                if (!IsPointerOverTray(mouse))
                {
                    _aimSkillId = -1;
                    _state = UiState.TrayOpen;
                    return;
                }
            }
            if (!IsPointerOverTray(mouse))
            {
                if (_hoveredControllable?.SinAction != null && !IsVanillaOrRuinaAiming())
                    OpenTrayFor(_hoveredControllable);
                else if (_state == UiState.TrayOpen)
                    CloseTray();
            }
        }
        else if (_state == UiState.Aiming && Input.GetMouseButtonUp(0) && Time.frameCount > _aimStartFrame && _activeSlot != null && _aimSkillId > 0)
        {
            if ((mouse - _aimStartMouse).sqrMagnitude > 256f && _hoveredTarget?.SinAction != null)
                CommitAim(_hoveredTarget.SinAction);
        }
    }

    private void CommitAim(SinActionModel targetSa)
    {
        int curSkId = -1;
        try { curSkId = (_activeSlot.currentSelectSin?.GetSkill() ?? _activeSlot.CurrentBattleAction?.Skill)?.GetID() ?? -1; } catch { }
        if (curSkId != _aimSkillId)
            ManualControlState.ApplyManualSkill(_activeSlot, _aimSkillId, reapplyPrevTarget: false);
        ManualControlState.ApplyManualTarget(_activeSlot, targetSa);
        CloseTray();
    }

    private void OpenTrayFor(TrackedFieldSlot slot)
    {
        _activeSlot = slot.SinAction;
        _aimSkillId = -1;
        _state = UiState.TrayOpen;
        _trayAnchorScreen = slot.ScreenCenter;
        _trayFadeAlpha = 0.05f;
        RebuildTrayOptions();
    }

    private void CloseTray()
    {
        _state = UiState.Idle;
        _activeSlot = null;
        _aimSkillId = -1;
        _hoveredTileIndex = -1;
        if (_tooltipRoot != null && _tooltipRoot.activeSelf) _tooltipRoot.SetActive(false);
        if (_aimTagRoot != null && _aimTagRoot.activeSelf) _aimTagRoot.SetActive(false);
    }

    private void BeginAiming(int skillId, Vector2 mouse)
    {
        _aimSkillId = skillId;
        _state = UiState.Aiming;
        _aimStartFrame = Time.frameCount;
        _aimStartMouse = mouse;
        ManualControlState.ResolveTargetPermissions(_activeSlot, skillId, out _aimAllowOpponents, out _aimAllowSameFaction);
    }

    private void RebuildTrayOptions()
    {
        _currentOptions.Clear();
        if (_activeSlot?.UnitModel == null) return;

        var built = SkillOptionBuilder.Build(_activeSlot.UnitModel, _activeSlot, _showAllSkills);
        for (int i = 0; i < built.Count && i < MaxSkillTiles; i++)
            _currentOptions.Add(built[i]);

        int curSkillId = -1;
        try { curSkillId = (_activeSlot.currentSelectSin?.GetSkill() ?? _activeSlot.CurrentBattleAction?.Skill)?.GetID() ?? -1; } catch { }

        if (_trayHeaderText != null)
            _trayHeaderText.text = $"[{_activeSlot.GetFaction()}] {ManualControlState.DescribeSlotOwner(_activeSlot)} · Slot {_activeSlot.GetSlotIndex()} (Spd {ManualControlState.ReadDisplaySpeed(_activeSlot)})";
        if (_allBtnText != null)
            _allBtnText.text = _showAllSkills ? "All: ON" : "Hybrid";

        int count = _currentOptions.Count;
        float gap = 6f, padX = 12f;
        float contentW = Mathf.Max(310f, count * TileW + Mathf.Max(0, count - 1) * gap + padX * 2f);
        _trayRect.sizeDelta = new Vector2(contentW, 146f);

        float startX = -(count * TileW + Mathf.Max(0, count - 1) * gap) * 0.5f + TileW * 0.5f;
        for (int i = 0; i < _tiles.Count; i++)
        {
            var tv = _tiles[i];
            if (i < count)
            {
                var opt = _currentOptions[i];
                tv.Root.SetActive(true);
                tv.Rect.anchoredPosition = new Vector2(startX + i * (TileW + gap), 10f);
                tv.Icon.sprite = opt.Icon ?? _whiteSprite;
                tv.Icon.color = opt.Icon != null ? Color.white : new Color(0.25f, 0.25f, 0.30f, 0.85f);
                tv.Bg.color = new Color(0.07f, 0.06f, 0.09f, 0.97f);

                bool isSelected = opt.SkillId == curSkillId || opt.SkillId == _aimSkillId;
                tv.Border.color = isSelected
                    ? new Color(1f, 0.86f, 0.32f, 1f)
                    : new Color(opt.SinColor.r, opt.SinColor.g, opt.SinColor.b, 0.92f);

                tv.BadgeText.text = opt.Badges;
                tv.NameText.text = opt.Name;
                tv.PowerText.text = string.IsNullOrEmpty(opt.PowerText) ? $"#{opt.SkillId}" : opt.PowerText;
            }
            else
            {
                tv.Root.SetActive(false);
            }
        }
    }

    private void UpdateTrayVisuals(Vector2 mouse, float dt)
    {
        if (_trayRoot == null) return;

        bool wantTray = (_state == UiState.TrayOpen || _state == UiState.Aiming) && _activeSlot != null;
        if (!wantTray)
        {
            _trayFadeAlpha = Mathf.MoveTowards(_trayFadeAlpha, 0f, dt * 10f);
            if (_trayFadeAlpha <= 0.01f)
            {
                if (_trayRoot.activeSelf) _trayRoot.SetActive(false);
                if (_tooltipRoot != null && _tooltipRoot.activeSelf) _tooltipRoot.SetActive(false);
                if (_aimTagRoot != null && _aimTagRoot.activeSelf) _aimTagRoot.SetActive(false);
                return;
            }
        }
        else
        {
            if (!_trayRoot.activeSelf) _trayRoot.SetActive(true);
            float targetAlpha = _state == UiState.Aiming ? 0.35f : 1f;
            _trayFadeAlpha = Mathf.MoveTowards(_trayFadeAlpha, targetAlpha, dt * 9f);

            var tracked = _tracker.FindBySinAction(_activeSlot);
            if (tracked != null) _trayAnchorScreen = tracked.ScreenCenter;

            if (ScreenToCanvasLocal(_trayAnchorScreen, out var anchorLocal))
            {
                Vector2 half = _canvasRect.rect.size * 0.5f;
                Vector2 sz = _trayRect.sizeDelta;
                float x = Mathf.Clamp(anchorLocal.x, -half.x + sz.x * 0.5f + 16f, half.x - sz.x * 0.5f - 16f);
                float preferBelow = anchorLocal.y - 46f - sz.y;
                float y = preferBelow >= -half.y + 18f ? preferBelow : Mathf.Min(anchorLocal.y + 46f, half.y - sz.y - 18f);
                _trayRect.anchoredPosition = new Vector2(x, y);
            }

            for (int i = 0; i < _currentOptions.Count && i < _tiles.Count; i++)
            {
                float targetScale = i == _hoveredTileIndex ? 1.10f : 1f;
                float nextScale = Mathf.Lerp(_tiles[i].Rect.localScale.x, targetScale, Mathf.Clamp01(dt * 18f));
                _tiles[i].Rect.localScale = new Vector3(nextScale, nextScale, 1f);
            }
        }

        _trayCg.alpha = _trayFadeAlpha;

        if (_tooltipRoot != null)
        {
            if (wantTray && _hoveredTileIndex >= 0 && _hoveredTileIndex < _currentOptions.Count && _state != UiState.Aiming)
            {
                var opt = _currentOptions[_hoveredTileIndex];
                if (!_tooltipRoot.activeSelf) _tooltipRoot.SetActive(true);
                string tagLine = string.IsNullOrEmpty(opt.Badges) ? "" : $" [{opt.Badges}]";
                _tooltipText.text = $"<b>{opt.Name}</b>{tagLine}\nID {opt.SkillId}  ·  {opt.PowerText}";
                if (ScreenToCanvasLocal(mouse, out var mLocal))
                {
                    Vector2 half = _canvasRect.rect.size * 0.5f;
                    _tooltipRect.anchoredPosition = new Vector2(
                        Mathf.Clamp(mLocal.x + 14f, -half.x + 12f, half.x - 280f),
                        Mathf.Clamp(mLocal.y + 74f, -half.y + 62f, half.y - 12f));
                }
            }
            else if (_tooltipRoot.activeSelf) _tooltipRoot.SetActive(false);
        }
    }

    private void RenderRingsAndArrows(Vector2 mouse)
    {
        if (_ringLayer == null || _arrowLayer == null) return;

        int ringIdx = 0;
        for (int i = 0; i < _tracker.AllSlots.Count && ringIdx < _ringRects.Count; i++)
        {
            var s = _tracker.AllSlots[i];
            Color? ringColor = null;

            if (_state == UiState.Aiming)
            {
                if (_activeSlot != null && s.SinActionId == _activeSlot.InstanceID)
                    ringColor = new Color(1f, 0.9f, 0.35f, 0.95f);
                else if (_hoveredTarget != null && s.SinActionId == _hoveredTarget.SinActionId)
                    ringColor = s.Faction == _activeSlot?.GetFaction()
                        ? new Color(0.35f, 0.88f, 1f, 1f)
                        : new Color(1f, 0.35f, 0.25f, 1f);
                else if (ManualControlState.IsValidTargetFor(_activeSlot, s.SinAction, _aimAllowOpponents, _aimAllowSameFaction))
                    ringColor = s.Faction == _activeSlot?.GetFaction()
                        ? new Color(0.35f, 0.88f, 1f, 0.35f)
                        : new Color(1f, 0.65f, 0.25f, 0.35f);
            }
            else
            {
                if (_activeSlot != null && s.SinActionId == _activeSlot.InstanceID)
                    ringColor = new Color(1f, 0.85f, 0.3f, 0.95f);
                else if (_hoveredControllable != null && s.SinActionId == _hoveredControllable.SinActionId)
                    ringColor = new Color(1f, 0.92f, 0.45f, 0.88f);
                else if (s.IsControllable && s.IsActionable && ManualControlState.GetPinnedTargetForSlot(s.SinActionId) != null)
                    ringColor = new Color(0.45f, 0.95f, 0.55f, 0.55f);
            }

            if (ringColor.HasValue && ScreenToCanvasLocal(s.ScreenCenter, out var localPos))
            {
                var rr = _ringRects[ringIdx];
                if (!rr.gameObject.activeSelf) rr.gameObject.SetActive(true);
                rr.anchoredPosition = localPos;
                float size = Mathf.Clamp(Mathf.Max(s.ScreenRect.width, s.ScreenRect.height) * 0.95f, 48f, 84f);
                rr.sizeDelta = new Vector2(size, size);
                _ringImgs[ringIdx].color = ringColor.Value;
                ringIdx++;
            }
        }
        for (int i = ringIdx; i < _ringRects.Count; i++)
            if (_ringRects[i].gameObject.activeSelf) _ringRects[i].gameObject.SetActive(false);

        int arrowIdx = 0;
        var bamm = Singleton<BattleActionModelManager>.Instance;
        for (int i = 0; i < _tracker.AllSlots.Count && arrowIdx < _arrows.Count; i++)
        {
            var s = _tracker.AllSlots[i];
            if (!s.IsControllable) continue;
            if (_state == UiState.Aiming && _activeSlot != null && s.SinActionId == _activeSlot.InstanceID) continue;

            var pinned = ManualControlState.GetPinnedTargetForSlot(s.SinActionId);
            if (pinned == null) continue;
            var tgt = _tracker.FindBySinAction(pinned);
            if (tgt == null) continue;

            bool same = tgt.Faction == s.Faction;
            bool isDuel = false;
            try
            {
                var aBam = ManualControlState.GetActionForSlot(s.SinAction);
                var bBam = ManualControlState.GetActionForSlot(pinned);
                isDuel = aBam != null && bBam != null && bamm != null && bamm.IsDuel(aBam, bBam);
            }
            catch { }

            Color c = isDuel
                ? new Color(1f, 0.42f, 0.22f, 0.9f)
                : (same ? new Color(0.32f, 0.88f, 1f, 0.85f) : new Color(0.45f, 0.95f, 0.55f, 0.85f));
            DrawSolidBezierArrow(_arrows[arrowIdx++], s.ScreenCenter, tgt.ScreenCenter, c, isDuel ? 5.5f : 3.8f, 24f + (i % 3) * 14f);
        }

        bool showTag = false;
        if (_state == UiState.Aiming && _activeSlot != null && arrowIdx < _arrows.Count)
        {
            var src = _tracker.FindBySinAction(_activeSlot);
            if (src != null)
            {
                Vector2 endScreen = _hoveredTarget != null ? _hoveredTarget.ScreenCenter : mouse;
                Color c = new Color(1f, 0.82f, 0.28f, 0.95f);
                float lineWidth = 4.2f;

                if (_hoveredTarget != null)
                {
                    bool same = _hoveredTarget.Faction == _activeSlot.GetFaction();
                    var aBam = ManualControlState.GetActionForSlot(_activeSlot);
                    var bBam = ManualControlState.GetActionForSlot(_hoveredTarget.SinAction);
                    bool willClash = ManualControlState.ShouldClash(_activeSlot, aBam, _hoveredTarget.SinAction, bBam, out string reason);

                    string tagText;
                    if (same && !ManualUnitControlPlugin.AllowEnemyFriendlyFire.Value)
                    {
                        c = new Color(0.35f, 0.9f, 1f, 1f);
                        tagText = "SUPPORT";
                    }
                    else if (willClash)
                    {
                        c = new Color(1f, 0.35f, 0.22f, 1f);
                        lineWidth = 6f;
                        tagText = reason == "forceOverride" ? "FORCE CLASH" : $"CLASH ({reason})";
                    }
                    else
                    {
                        c = new Color(1f, 0.78f, 0.28f, 1f);
                        tagText = $"ONE-SIDED ({reason})";
                    }

                    if (_aimTagRoot != null && ScreenToCanvasLocal(_hoveredTarget.ScreenCenter, out var tLocal))
                    {
                        showTag = true;
                        if (!_aimTagRoot.activeSelf) _aimTagRoot.SetActive(true);
                        _aimTagText.text = tagText;
                        _aimTagBg.color = new Color(c.r * 0.25f, c.g * 0.25f, c.b * 0.25f, 0.94f);
                        _aimTagRect.anchoredPosition = tLocal + new Vector2(0f, 52f);
                    }
                }

                DrawSolidBezierArrow(_arrows[arrowIdx++], src.ScreenCenter, endScreen, c, lineWidth, 26f);
            }
        }
        if (!showTag && _aimTagRoot != null && _aimTagRoot.activeSelf)
            _aimTagRoot.SetActive(false);

        for (int i = arrowIdx; i < _arrows.Count; i++)
            HideArrow(_arrows[i]);
    }

    private void DrawSolidBezierArrow(ArrowPoolVisual arrow, Vector2 startScreen, Vector2 endScreen, Color color, float thickness, float arcOffset)
    {
        if (!ScreenToCanvasLocal(startScreen, out var p0) || !ScreenToCanvasLocal(endScreen, out var p2))
        {
            HideArrow(arrow);
            return;
        }

        Vector2 mid = (p0 + p2) * 0.5f;
        Vector2 p1 = mid + new Vector2(0f, Mathf.Abs(p2.x - p0.x) * 0.14f + arcOffset);

        int count = arrow.Segs.Count;
        for (int i = 0; i < count; i++)
        {
            float t0 = i / (float)count;
            float t1 = (i + 1) / (float)count;
            float om0 = 1f - t0;
            float om1 = 1f - t1;
            Vector2 a = om0 * om0 * p0 + 2f * om0 * t0 * p1 + t0 * t0 * p2;
            Vector2 b = om1 * om1 * p0 + 2f * om1 * t1 * p1 + t1 * t1 * p2;

            Vector2 diff = b - a;
            float len = diff.magnitude;
            float ang = Mathf.Atan2(diff.y, diff.x) * Mathf.Rad2Deg;

            var seg = arrow.Segs[i];
            if (!seg.gameObject.activeSelf) seg.gameObject.SetActive(true);
            seg.anchoredPosition = (a + b) * 0.5f;
            seg.sizeDelta = new Vector2(len + 1.8f, thickness);
            seg.localRotation = Quaternion.Euler(0f, 0f, ang);
            arrow.SegImgs[i].color = color;
        }

        Vector2 tangent = 2f * (p2 - p1);
        if (tangent.sqrMagnitude < 0.01f) tangent = p2 - p0;
        float angleDeg = Mathf.Atan2(tangent.y, tangent.x) * Mathf.Rad2Deg;

        if (!arrow.HeadRect.gameObject.activeSelf) arrow.HeadRect.gameObject.SetActive(true);
        arrow.HeadRect.anchoredPosition = p2;
        arrow.HeadRect.sizeDelta = new Vector2(24f, 24f);
        arrow.HeadRect.localRotation = Quaternion.Euler(0f, 0f, angleDeg);
        arrow.HeadImg.color = color;
    }

    private static void HideArrow(ArrowPoolVisual arrow)
    {
        for (int i = 0; i < arrow.Segs.Count; i++)
            if (arrow.Segs[i].gameObject.activeSelf) arrow.Segs[i].gameObject.SetActive(false);
        if (arrow.HeadRect != null && arrow.HeadRect.gameObject.activeSelf)
            arrow.HeadRect.gameObject.SetActive(false);
    }

    private void HideAllOverlays()
    {
        for (int i = 0; i < _ringRects.Count; i++)
            if (_ringRects[i].gameObject.activeSelf) _ringRects[i].gameObject.SetActive(false);
        for (int i = 0; i < _arrows.Count; i++)
            HideArrow(_arrows[i]);
    }

    private void EnsureCanvasInitialized()
    {
        if (_canvasObj != null) return;
        CreateProceduralSprites();

        _canvasObj = new GameObject("ManualUnitControl_Canvas");
        UnityEngine.Object.DontDestroyOnLoad(_canvasObj);
        _canvas = _canvasObj.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = 25500;
        _canvasRect = _canvasObj.GetComponent<RectTransform>();

        var scaler = _canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        _ringLayer = new GameObject("MUC_Rings");
        _ringLayer.transform.SetParent(_canvasObj.transform, false);
        var ringRt = _ringLayer.AddComponent<RectTransform>();
        ringRt.anchorMin = Vector2.zero; ringRt.anchorMax = Vector2.one;
        ringRt.offsetMin = Vector2.zero; ringRt.offsetMax = Vector2.zero;
        for (int i = 0; i < MaxRings; i++)
        {
            var rGo = new GameObject($"Ring_{i}");
            rGo.transform.SetParent(_ringLayer.transform, false);
            var rt = rGo.AddComponent<RectTransform>();
            var img = rGo.AddComponent<Image>();
            img.sprite = _ringSprite;
            img.raycastTarget = false;
            rGo.SetActive(false);
            _ringRects.Add(rt);
            _ringImgs.Add(img);
        }

        _arrowLayer = new GameObject("MUC_Arrows");
        _arrowLayer.transform.SetParent(_canvasObj.transform, false);
        var arrRt = _arrowLayer.AddComponent<RectTransform>();
        arrRt.anchorMin = Vector2.zero; arrRt.anchorMax = Vector2.one;
        arrRt.offsetMin = Vector2.zero; arrRt.offsetMax = Vector2.zero;
        for (int a = 0; a < MaxArrows; a++)
        {
            var ap = new ArrowPoolVisual();
            for (int d = 0; d < ArrowSegments; d++)
            {
                var sGo = new GameObject($"Seg_{a}_{d}");
                sGo.transform.SetParent(_arrowLayer.transform, false);
                var srt = sGo.AddComponent<RectTransform>();
                var simg = sGo.AddComponent<Image>();
                simg.sprite = _whiteSprite;
                simg.raycastTarget = false;
                sGo.SetActive(false);
                ap.Segs.Add(srt);
                ap.SegImgs.Add(simg);
            }
            var hGo = new GameObject($"Head_{a}");
            hGo.transform.SetParent(_arrowLayer.transform, false);
            ap.HeadRect = hGo.AddComponent<RectTransform>();
            ap.HeadImg = hGo.AddComponent<Image>();
            ap.HeadImg.sprite = _arrowHeadSprite;
            ap.HeadImg.raycastTarget = false;
            hGo.SetActive(false);
            _arrows.Add(ap);
        }

        BuildFloatingTray();
        BuildTooltip();
        BuildAimTag();
    }

    private void BuildFloatingTray()
    {
        _trayRoot = new GameObject("MUC_FloatingTray");
        _trayRoot.transform.SetParent(_canvasObj.transform, false);
        _trayCg = _trayRoot.AddComponent<CanvasGroup>();
        _trayCg.alpha = 0f;
        _trayCg.blocksRaycasts = false;

        _trayRect = _trayRoot.AddComponent<RectTransform>();
        _trayRect.anchorMin = new Vector2(0.5f, 0.5f);
        _trayRect.anchorMax = new Vector2(0.5f, 0.5f);
        _trayRect.pivot = new Vector2(0.5f, 0f);
        _trayRect.sizeDelta = new Vector2(460f, 146f);

        var bg = _trayRoot.AddComponent<Image>();
        bg.sprite = _whiteSprite;
        bg.color = new Color(0.055f, 0.048f, 0.068f, 0.94f);
        bg.raycastTarget = false;

        var topBar = new GameObject("TopAccent");
        topBar.transform.SetParent(_trayRoot.transform, false);
        var tbRt = topBar.AddComponent<RectTransform>();
        tbRt.anchorMin = new Vector2(0f, 1f); tbRt.anchorMax = new Vector2(1f, 1f);
        tbRt.pivot = new Vector2(0.5f, 1f);
        tbRt.anchoredPosition = Vector2.zero; tbRt.sizeDelta = new Vector2(0f, 3f);
        var tbImg = topBar.AddComponent<Image>();
        tbImg.sprite = _whiteSprite;
        tbImg.color = new Color(0.86f, 0.68f, 0.30f, 0.98f);
        tbImg.raycastTarget = false;

        var hdrGo = new GameObject("Header");
        hdrGo.transform.SetParent(_trayRoot.transform, false);
        var hdrRt = hdrGo.AddComponent<RectTransform>();
        hdrRt.anchorMin = new Vector2(0f, 1f); hdrRt.anchorMax = new Vector2(1f, 1f);
        hdrRt.pivot = new Vector2(0f, 1f);
        hdrRt.anchoredPosition = new Vector2(10f, -5f);
        hdrRt.sizeDelta = new Vector2(-150f, 22f);
        _trayHeaderText = MakeTmp(hdrGo, "", 13f, new Color(0.96f, 0.90f, 0.72f, 1f), TextAlignmentOptions.MidlineLeft);

        _allBtnRect = MakeButton(_trayRoot.transform, "AllBtn", new Vector2(-78f, -5f), new Vector2(62f, 22f), "Hybrid", new Color(0.22f, 0.20f, 0.26f, 0.95f), out _allBtnText);
        _clearBtnRect = MakeButton(_trayRoot.transform, "ClearBtn", new Vector2(-10f, -5f), new Vector2(62f, 22f), "Clear", new Color(0.48f, 0.16f, 0.16f, 0.95f), out _);

        for (int i = 0; i < MaxSkillTiles; i++)
        {
            var tv = new TileVisual();
            tv.Root = new GameObject($"Tile_{i}");
            tv.Root.transform.SetParent(_trayRoot.transform, false);
            tv.Rect = tv.Root.AddComponent<RectTransform>();
            tv.Rect.anchorMin = new Vector2(0.5f, 0f);
            tv.Rect.anchorMax = new Vector2(0.5f, 0f);
            tv.Rect.pivot = new Vector2(0.5f, 0f);
            tv.Rect.sizeDelta = new Vector2(TileW, TileH);

            tv.Border = tv.Root.AddComponent<Image>();
            tv.Border.sprite = _whiteSprite;
            tv.Border.raycastTarget = false;

            var innerGo = new GameObject("Bg");
            innerGo.transform.SetParent(tv.Root.transform, false);
            var innerRt = innerGo.AddComponent<RectTransform>();
            innerRt.anchorMin = Vector2.zero; innerRt.anchorMax = Vector2.one;
            innerRt.offsetMin = new Vector2(2f, 2f); innerRt.offsetMax = new Vector2(-2f, -2f);
            tv.Bg = innerGo.AddComponent<Image>();
            tv.Bg.sprite = _whiteSprite;
            tv.Bg.raycastTarget = false;

            var iconGo = new GameObject("Icon");
            iconGo.transform.SetParent(innerGo.transform, false);
            var iconRt = iconGo.AddComponent<RectTransform>();
            iconRt.anchorMin = new Vector2(0.10f, 0.36f); iconRt.anchorMax = new Vector2(0.90f, 0.84f);
            iconRt.offsetMin = Vector2.zero; iconRt.offsetMax = Vector2.zero;
            tv.Icon = iconGo.AddComponent<Image>();
            tv.Icon.preserveAspect = true;
            tv.Icon.raycastTarget = false;

            var badgeGo = new GameObject("Badge");
            badgeGo.transform.SetParent(innerGo.transform, false);
            var badgeRt = badgeGo.AddComponent<RectTransform>();
            badgeRt.anchorMin = new Vector2(0f, 0.84f); badgeRt.anchorMax = new Vector2(1f, 1f);
            badgeRt.offsetMin = new Vector2(2f, 0f); badgeRt.offsetMax = new Vector2(-2f, 0f);
            tv.BadgeText = MakeTmp(badgeGo, "", 10f, new Color(1f, 0.92f, 0.55f, 1f), TextAlignmentOptions.Center);

            var nameGo = new GameObject("Name");
            nameGo.transform.SetParent(innerGo.transform, false);
            var nameRt = nameGo.AddComponent<RectTransform>();
            nameRt.anchorMin = new Vector2(0f, 0.16f); nameRt.anchorMax = new Vector2(1f, 0.37f);
            nameRt.offsetMin = new Vector2(3f, 0f); nameRt.offsetMax = new Vector2(-3f, 0f);
            tv.NameText = MakeTmp(nameGo, "", 9.5f, new Color(0.96f, 0.93f, 0.86f, 1f), TextAlignmentOptions.Center);
            tv.NameText.enableWordWrapping = true;
            tv.NameText.overflowMode = TextOverflowModes.Ellipsis;

            var powGo = new GameObject("Power");
            powGo.transform.SetParent(innerGo.transform, false);
            var powRt = powGo.AddComponent<RectTransform>();
            powRt.anchorMin = new Vector2(0f, 0f); powRt.anchorMax = new Vector2(1f, 0.17f);
            powRt.offsetMin = new Vector2(2f, 0f); powRt.offsetMax = new Vector2(-2f, 0f);
            tv.PowerText = MakeTmp(powGo, "", 10f, new Color(0.95f, 0.84f, 0.52f, 1f), TextAlignmentOptions.Center);

            tv.Root.SetActive(false);
            _tiles.Add(tv);
        }

        _trayRoot.SetActive(false);
    }

    private void BuildTooltip()
    {
        _tooltipRoot = new GameObject("MUC_Tooltip");
        _tooltipRoot.transform.SetParent(_canvasObj.transform, false);
        _tooltipRect = _tooltipRoot.AddComponent<RectTransform>();
        _tooltipRect.anchorMin = new Vector2(0.5f, 0.5f);
        _tooltipRect.anchorMax = new Vector2(0.5f, 0.5f);
        _tooltipRect.pivot = new Vector2(0f, 1f);
        _tooltipRect.sizeDelta = new Vector2(270f, 56f);

        var bg = _tooltipRoot.AddComponent<Image>();
        bg.sprite = _whiteSprite;
        bg.color = new Color(0.04f, 0.04f, 0.06f, 0.96f);
        bg.raycastTarget = false;

        var txtGo = new GameObject("Text");
        txtGo.transform.SetParent(_tooltipRoot.transform, false);
        var txtRt = txtGo.AddComponent<RectTransform>();
        txtRt.anchorMin = Vector2.zero; txtRt.anchorMax = Vector2.one;
        txtRt.offsetMin = new Vector2(8f, 4f); txtRt.offsetMax = new Vector2(-8f, -4f);
        _tooltipText = MakeTmp(txtGo, "", 12.5f, new Color(0.96f, 0.93f, 0.85f, 1f), TextAlignmentOptions.MidlineLeft);
        _tooltipText.enableWordWrapping = true;

        _tooltipRoot.SetActive(false);
    }

    private void BuildAimTag()
    {
        _aimTagRoot = new GameObject("MUC_AimTag");
        _aimTagRoot.transform.SetParent(_canvasObj.transform, false);
        _aimTagRect = _aimTagRoot.AddComponent<RectTransform>();
        _aimTagRect.anchorMin = new Vector2(0.5f, 0.5f);
        _aimTagRect.anchorMax = new Vector2(0.5f, 0.5f);
        _aimTagRect.pivot = new Vector2(0.5f, 0.5f);
        _aimTagRect.sizeDelta = new Vector2(210f, 26f);

        _aimTagBg = _aimTagRoot.AddComponent<Image>();
        _aimTagBg.sprite = _whiteSprite;
        _aimTagBg.raycastTarget = false;

        var tGo = new GameObject("Text");
        tGo.transform.SetParent(_aimTagRoot.transform, false);
        var tRt = tGo.AddComponent<RectTransform>();
        tRt.anchorMin = Vector2.zero; tRt.anchorMax = Vector2.one;
        tRt.offsetMin = new Vector2(4f, 0f); tRt.offsetMax = new Vector2(-4f, 0f);
        _aimTagText = MakeTmp(tGo, "", 12f, Color.white, TextAlignmentOptions.Center);

        _aimTagRoot.SetActive(false);
    }

    private RectTransform MakeButton(Transform parent, string name, Vector2 topRightPos, Vector2 size, string label, Color bgCol, out TextMeshProUGUI tmp)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var rt = go.AddComponent<RectTransform>();
        rt.anchorMin = new Vector2(1f, 1f); rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(1f, 1f);
        rt.anchoredPosition = topRightPos;
        rt.sizeDelta = size;
        var img = go.AddComponent<Image>();
        img.sprite = _whiteSprite;
        img.color = bgCol;
        img.raycastTarget = false;

        var tGo = new GameObject("Label");
        tGo.transform.SetParent(go.transform, false);
        var tRt = tGo.AddComponent<RectTransform>();
        tRt.anchorMin = Vector2.zero; tRt.anchorMax = Vector2.one;
        tRt.offsetMin = Vector2.zero; tRt.offsetMax = Vector2.zero;
        tmp = MakeTmp(tGo, label, 11.5f, Color.white, TextAlignmentOptions.Center);
        return rt;
    }

    private TextMeshProUGUI MakeTmp(GameObject go, string text, float size, Color color, TextAlignmentOptions align)
    {
        var tmp = go.AddComponent<TextMeshProUGUI>();
        if (_cachedFont != null) tmp.font = _cachedFont;
        tmp.text = text;
        tmp.fontSize = size;
        tmp.color = color;
        tmp.alignment = align;
        tmp.enableWordWrapping = false;
        tmp.raycastTarget = false;
        return tmp;
    }

    private void SyncFontIfNeeded()
    {
        if (_cachedFont != null) return;
        try
        {
            var root = SingletonBehavior<BattleUIRoot>.Instance;
            var sample = root != null ? root.GetComponentInChildren<TextMeshProUGUI>(true) : null;
            if (sample?.font != null) _cachedFont = sample.font;
        }
        catch { }

        if (_cachedFont == null) return;
        if (_trayHeaderText != null) _trayHeaderText.font = _cachedFont;
        if (_allBtnText != null) _allBtnText.font = _cachedFont;
        if (_tooltipText != null) _tooltipText.font = _cachedFont;
        if (_aimTagText != null) _aimTagText.font = _cachedFont;
        var clrTmp = _clearBtnRect?.GetComponentInChildren<TextMeshProUGUI>(true);
        if (clrTmp != null) clrTmp.font = _cachedFont;
        for (int i = 0; i < _tiles.Count; i++)
        {
            _tiles[i].BadgeText.font = _cachedFont;
            _tiles[i].NameText.font = _cachedFont;
            _tiles[i].PowerText.font = _cachedFont;
        }
    }

    private void BindCanvasCamera()
    {
        if (_canvas == null) return;
        if ((int)_canvas.renderMode == 1 && _canvas.worldCamera != null && _canvas.worldCamera.enabled) return;

        try
        {
            var root = SingletonBehavior<BattleUIRoot>.Instance;
            if (root == null) return;
            Canvas c = root.FrontUIController?.battleFrontUICanvas;
            if (c == null || c.worldCamera == null || !c.worldCamera.enabled) c = root.BattleUICanvas;
            if (c != null && c.worldCamera != null && c.worldCamera.enabled)
            {
                SetLayerRecursive(_canvasObj, c.gameObject.layer);
                _canvas.renderMode = RenderMode.ScreenSpaceCamera;
                _canvas.worldCamera = c.worldCamera;
                _canvas.planeDistance = c.planeDistance > 0.5f ? c.planeDistance : 100f;
                _canvas.sortingLayerName = ResolveHighestSortingLayer(c.sortingLayerName);
                _canvas.sortingOrder = 25500;
            }
        }
        catch { }
    }

    private static string ResolveHighestSortingLayer(string fallback)
    {
        try
        {
            var layers = SortingLayer.layers;
            int bestVal = int.MinValue;
            string bestName = fallback;
            for (int i = 0; i < layers.Length; i++)
            {
                var l = layers[i];
                if (l.value > bestVal) { bestVal = l.value; bestName = l.name; }
            }
            if (!string.IsNullOrEmpty(bestName)) return bestName;
        }
        catch { }
        return string.IsNullOrEmpty(fallback) ? "Default" : fallback;
    }

    private static void SetLayerRecursive(GameObject go, int layer)
    {
        go.layer = layer;
        for (int i = 0; i < go.transform.childCount; i++)
            SetLayerRecursive(go.transform.GetChild(i).gameObject, layer);
    }

    private Camera CanvasCam => (_canvas != null && (int)_canvas.renderMode != 0) ? _canvas.worldCamera : null;

    private bool ScreenToCanvasLocal(Vector2 screenPos, out Vector2 localPos)
    {
        localPos = default;
        if (_canvasRect == null) return false;
        return RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvasRect, screenPos, CanvasCam, out localPos);
    }

    private bool IsPointerOverTray()
        => IsPointerOverTray(new Vector2(Input.mousePosition.x, Input.mousePosition.y));

    private bool IsPointerOverTray(Vector2 mouse)
    {
        if (_trayRoot == null || !_trayRoot.activeInHierarchy || _trayFadeAlpha <= 0.05f) return false;
        return RectContains(_trayRect, mouse);
    }

    private bool RectContains(RectTransform rt, Vector2 screenPos)
    {
        if (rt == null || !rt.gameObject.activeInHierarchy) return false;
        try { return RectTransformUtility.RectangleContainsScreenPoint(rt, screenPos, CanvasCam); }
        catch { return false; }
    }

    private bool IsBlockingPopupOpen()
    {
        try
        {
            var root = SingletonBehavior<BattleUIRoot>.Instance;
            if (root == null) return true;
            if (root.FrontUIController != null && (root.FrontUIController.IsActiveInformationPanel() || root.FrontUIController.IsActiveOptionPanel() || root.FrontUIController.IsActiveBuffPopup() || root.FrontUIController.IsContinueUIActive()))
                return true;
            if (root.BattleBasicUIController != null && (root.BattleBasicUIController.IsActiveEGOSelectUI() || root.BattleBasicUIController.IsActiveDanteAbilityUI()))
                return true;
            if (root.AbUIController != null && root.AbUIController.IsActvieChioceUI())
                return true;
        }
        catch { return true; }
        return false;
    }

    private bool IsVanillaOrRuinaAiming()
    {
        try
        {
            if (SingletonBehavior<BattleUIRoot>.Instance?.NewOperationController?.IsDrawing == true)
                return true;
        }
        catch { }

        try
        {
            if (!_ruinaReflectionChecked)
            {
                _ruinaReflectionChecked = true;
                var asms = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < asms.Length; i++)
                {
                    var t = asms[i].GetType("RuinaSkillSelector.RuinaSkillSelectorPlugin", throwOnError: false);
                    if (t != null)
                    {
                        _ruinaPluginType = t;
                        _ruinaActiveProp = t.GetProperty("RuinaModeActive", BindingFlags.Public | BindingFlags.Static);
                        _ruinaCtrlProp = t.GetProperty("Controller", BindingFlags.Public | BindingFlags.Static);
                        var ct = asms[i].GetType("RuinaSkillSelector.RuinaSkillSelectorController", throwOnError: false);
                        _ruinaStateField = ct?.GetField("_state", BindingFlags.NonPublic | BindingFlags.Instance);
                        break;
                    }
                }
            }
            if (_ruinaPluginType != null && _ruinaActiveProp != null && _ruinaCtrlProp != null && _ruinaStateField != null)
            {
                if ((bool)_ruinaActiveProp.GetValue(null))
                {
                    var ctrl = _ruinaCtrlProp.GetValue(null);
                    if (ctrl != null && Convert.ToInt32(_ruinaStateField.GetValue(ctrl)) != 0)
                        return true;
                }
            }
        }
        catch { }

        return false;
    }

    private void CreateProceduralSprites()
    {
        if (_whiteSprite != null) return;

        var wTex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
        for (int y = 0; y < 4; y++)
            for (int x = 0; x < 4; x++)
                wTex.SetPixel(x, y, Color.white);
        wTex.Apply();
        _whiteSprite = Sprite.Create(wTex, new Rect(0f, 0f, 4f, 4f), new Vector2(0.5f, 0.5f));

        const int S = 48;
        var rTex = new Texture2D(S, S, TextureFormat.RGBA32, false);
        float c = (S - 1) * 0.5f;
        for (int y = 0; y < S; y++)
        {
            for (int x = 0; x < S; x++)
            {
                float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / c;
                float ringDist = Mathf.Abs(d - 0.84f);
                rTex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01((0.12f - ringDist) * 14f)));
            }
        }
        rTex.Apply();
        _ringSprite = Sprite.Create(rTex, new Rect(0f, 0f, S, S), new Vector2(0.5f, 0.5f));

        const int A = 32;
        var aTex = new Texture2D(A, A, TextureFormat.RGBA32, false);
        for (int y = 0; y < A; y++)
        {
            for (int x = 0; x < A; x++)
            {
                float u = x / (float)(A - 1);
                float v = Mathf.Abs((y / (float)(A - 1)) - 0.5f) * 2f;
                aTex.SetPixel(x, y, new Color(1f, 1f, 1f, (u >= 0.1f && v <= (1f - u) * 1.05f) ? 1f : 0f));
            }
        }
        aTex.Apply();
        _arrowHeadSprite = Sprite.Create(aTex, new Rect(0f, 0f, A, A), new Vector2(0.85f, 0.5f));
    }
}