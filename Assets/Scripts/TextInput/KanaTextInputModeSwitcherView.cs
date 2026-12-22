using System;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using KIS.Core;

/// <summary>
/// 通常入力用設定パネルのドラッグ移動・カメラ可視領域クランプの純粋幾何計算です（Phase 3.1.1 / 3.2）。
/// </summary>
public static class KanaPanelDragMath
{
    public static Vector2 ClampPanelPosition(
        Vector2 desiredAnchoredPosition,
        Rect visibleBounds,
        Vector2 panelLocalMin,
        Vector2 panelLocalMax,
        float margin = 6f)
    {
        float safeMargin = Math.Max(0f, margin);
        float minX = visibleBounds.xMin + safeMargin - panelLocalMin.x;
        float maxX = visibleBounds.xMax - safeMargin - panelLocalMax.x;
        float minY = visibleBounds.yMin + safeMargin - panelLocalMin.y;
        float maxY = visibleBounds.yMax - safeMargin - panelLocalMax.y;

        float x = minX <= maxX
            ? Math.Max(minX, Math.Min(maxX, desiredAnchoredPosition.x))
            : (minX + maxX) * 0.5f;

        float y = minY <= maxY
            ? Math.Max(minY, Math.Min(maxY, desiredAnchoredPosition.y))
            : (minY + maxY) * 0.5f;

        return new Vector2(x, y);
    }
}

/// <summary>
/// 展示運用者・実験者が物理マウスで設定パネル自体をドラッグ移動するためのハンドルです（KIS非依存）。
/// World Space Canvas の実描画カメラと親 RectTransform を使って座標変換します。
/// </summary>
public class KanaPanelDragHandle : MonoBehaviour, IPointerDownHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    private RectTransform targetPanel;
    private RectTransform parentRect;
    private Canvas targetCanvas;
    private Func<Vector2, Vector2> clampFunc;
    private Action<bool> onDragStateChanged;
    private Vector2 dragPointerOffset;
    private bool isDragging;

    public bool IsDragging => isDragging;

    public void Configure(
        RectTransform panelToMove,
        RectTransform parentSpace,
        Canvas canvas,
        Func<Vector2, Vector2> clampPosition,
        Action<bool> dragStateCallback)
    {
        targetPanel = panelToMove;
        parentRect = parentSpace;
        targetCanvas = canvas;
        clampFunc = clampPosition;
        onDragStateChanged = dragStateCallback;
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (eventData == null || eventData.button != PointerEventData.InputButton.Left)
            return;
        if (targetPanel == null || parentRect == null)
            return;

        if (TryScreenToParentLocal(eventData, out Vector2 pointerLocal))
            dragPointerOffset = targetPanel.anchoredPosition - pointerLocal;
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        if (eventData != null && eventData.button != PointerEventData.InputButton.Left)
            return;
        if (targetPanel == null || parentRect == null)
            return;

        if (!TryScreenToParentLocal(eventData, out Vector2 pointerLocal))
            return;

        isDragging = true;
        dragPointerOffset = targetPanel.anchoredPosition - pointerLocal;
        onDragStateChanged?.Invoke(true);
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (!isDragging || targetPanel == null || parentRect == null)
            return;

        if (!TryScreenToParentLocal(eventData, out Vector2 pointerLocal))
            return;

        Vector2 desired = pointerLocal + dragPointerOffset;
        targetPanel.anchoredPosition = clampFunc != null ? clampFunc(desired) : desired;
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        if (!isDragging)
            return;

        isDragging = false;
        onDragStateChanged?.Invoke(false);
    }

    private void OnDisable()
    {
        if (isDragging)
        {
            isDragging = false;
            onDragStateChanged?.Invoke(false);
        }
    }

    private bool TryScreenToParentLocal(PointerEventData eventData, out Vector2 localPos)
    {
        Camera cam = ResolveEventCamera(eventData);
        return RectTransformUtility.ScreenPointToLocalPointInRectangle(parentRect, eventData.position, cam, out localPos);
    }

    private Camera ResolveEventCamera(PointerEventData eventData)
    {
        if (targetCanvas != null && targetCanvas.renderMode == RenderMode.ScreenSpaceOverlay)
            return null;
        if (targetCanvas != null && targetCanvas.worldCamera != null)
            return targetCanvas.worldCamera;
        if (eventData != null && eventData.pressEventCamera != null)
            return eventData.pressEventCamera;
        return Camera.main;
    }
}

/// <summary>
/// 展示運用向けの小型入力設定パネルです（Phase 3.1 / 3.1.1 / 3.2）。
/// ・既定は折りたたみ表示とし、画面端に小さな『入力設定 [F4]』ボタンのみ表示します。
/// ・展開時に方式（円形/扇形/ダイヤル）、Dial倍率（1.0〜3.0倍）、入力デバイス（手/マウス）、初期位置リセットを提供します。
/// ・物理マウスで見出しをドラッグ移動でき、カメラ角度・解像度・開閉変化時にも可視領域へ自動クランプします。
/// ・非表示パネルはRaycastおよびKISブロッキング領域を自動で無効化します。
/// </summary>
public class KanaTextInputModeSwitcherView : MonoBehaviour
{
    public static readonly float[] GainPresets = { 1.0f, 1.5f, 2.0f, 2.5f, 3.0f };

    [Header("References")]
    [SerializeField] private KanaRingController ringController;
    [SerializeField] private KanaRingLayout ringLayout;
    [SerializeField] private KanaKeyboardPresenter keyboardPresenter;
    [SerializeField] private KanaTextInputEvaluationController evaluationController;
    [SerializeField] private KanaTextInputEvaluationView evaluationView;
    [SerializeField] private KanaEvaluationKISInputAdapter kisInputAdapter;
    [SerializeField] private Canvas targetCanvas;
    [SerializeField] private TMP_FontAsset fontAsset;

    [Header("Layout & Shortcuts (Canvas Local Units)")]
    [Tooltip("通常入力時の入力設定パネル（展開時）の初期配置座標。")]
    [SerializeField] private Vector2 panelPosition = new Vector2(-132f, 224f);
    [Tooltip("折りたたみ時の『入力設定 [F4]』ボタン初期配置座標（画面端へクランプ）。")]
    [SerializeField] private Vector2 collapsedButtonPosition = new Vector2(-180f, 230f);
    [Tooltip("カメラ可視領域境界からのクランプ余白（Canvasローカル単位）。")]
    [SerializeField] private float visibleBoundsMargin = 6f;
    [SerializeField] private bool showSwitcherInNormalMode = true;
    [Tooltip("起動時にパネルを展開状態にするか（展示向け既定: OFF = 折りたたみ）。")]
    [SerializeField] private bool startExpanded = false;
    [Tooltip("評価UIが存在しない環境でのショートカット有効設定（評価UIが存在する場合はその設定に同期）。")]
    [SerializeField] private bool enableMethodHotkeys = true;
    [Tooltip("ONにすると評価コントローラ/評価UIを自動検索せず、自身のringLayout/ringControllerを直接切り替えます（Presentation P10用）。")]
    [SerializeField] private bool standaloneWithoutEvaluation = false;

    private static readonly Color ActiveButtonColor = new Color(0.18f, 0.54f, 0.78f, 0.96f);
    private static readonly Color InactiveButtonColor = new Color(0.22f, 0.26f, 0.34f, 0.92f);
    private static readonly Color ActiveGainColor = new Color(0.18f, 0.58f, 0.36f, 0.96f);
    private static readonly Color ActiveDeviceColor = new Color(0.56f, 0.38f, 0.16f, 0.96f);
    private static readonly Color HandleBgColor = new Color(0.16f, 0.20f, 0.28f, 0.96f);
    private static readonly Color CollapsedButtonColor = new Color(0.18f, 0.24f, 0.34f, 0.92f);

    private const float PanelWidth = 286f;
    private const float HandleHeight = 22f;
    private const float ModeRowHeight = 46f;
    private const float DeviceRowHeight = 28f;
    private const float GainRowHeight = 26f;
    private static readonly Vector2 CollapsedButtonSize = new Vector2(118f, 28f);

    private RectTransform overlayRoot;
    private RectTransform collapsedButtonRect;
    private Button collapsedToggleButton;
    private TMP_Text collapsedToggleLabel;

    private RectTransform panelGroupRect;
    private GameObject modePanel;
    private GameObject devicePanel;
    private GameObject gainPanel;
    private TMP_Text handleTitleText;
    private TMP_Text currentModeText;
    private TMP_Text statusNoticeText;
    private KanaPanelDragHandle dragHandle;

    private Button circleButton;
    private TMP_Text circleLabel;
    private Image circleImage;
    private Button sectorButton;
    private TMP_Text sectorLabel;
    private Image sectorImage;
    private Button dialButton;
    private TMP_Text dialLabel;
    private Image dialImage;
    private Button resetPosButton;
    private Button collapseButton;

    private Button handDeviceButton;
    private Image handDeviceImage;
    private Button mouseDeviceButton;
    private Image mouseDeviceImage;

    private readonly Button[] gainButtons = new Button[GainPresets.Length];
    private readonly Image[] gainImages = new Image[GainPresets.Length];

    private bool uiBuilt;
    private bool isExpanded;
    private bool isCompletelyHidden;
    private bool isDraggingPanel;
    private float noticeClearRealtime;
    private string statusNotice = string.Empty;
    private string lastRenderedMethod = string.Empty;
    private KanaInputDeviceMode lastRenderedDevice = KanaInputDeviceMode.Hand;
    private float lastRenderedGain = -1f;
    private bool lastRenderedInteractable = true;
    private bool lastRenderedVisible = true;
    private bool lastRenderedExpanded = false;
    private bool lastRenderedHotkeys = true;

    private int lastScreenWidth;
    private int lastScreenHeight;
    private Vector3 lastCameraPos;
    private Quaternion lastCameraRot;
    private float lastCameraFovOrSize;

    public bool IsExpanded => isExpanded;
    public bool IsCompletelyHidden => isCompletelyHidden;

    private void Awake()
    {
        isExpanded = startExpanded;
        ResolveReferences();
    }

    private void OnEnable()
    {
        ResolveReferences();
        EnsureUiBuilt();
        if (evaluationController != null)
            evaluationController.OnStateChanged += RefreshView;
        CaptureViewportSnapshot();
        ClampAllToVisibleBounds();
        RefreshView();
    }

    private void OnDisable()
    {
        if (evaluationController != null)
            evaluationController.OnStateChanged -= RefreshView;
        if (kisInputAdapter != null)
            kisInputAdapter.SuppressButtonInput = false;
        isDraggingPanel = false;
    }

    private void Update()
    {
        if (!uiBuilt)
            return;

        bool inEvaluation = evaluationController != null && evaluationController.IsEvaluationModeActive;

        // F4: 入力設定パネルの展開/折りたたみ（通常入力モード時）
        if (!inEvaluation && AreHotkeysEnabled() &&
            Input.GetKeyDown(KanaEvaluationShortcutFormatter.ToggleInputSettingsKey))
        {
            if (isCompletelyHidden)
                SetCompletelyHidden(false);
            ToggleExpanded();
        }

        // 評価UIが非存在・非アクティブの場合のみ、スタンドアロンでF5/F6/F7を処理（重複発火防止）
        if ((evaluationView == null || !evaluationView.isActiveAndEnabled) &&
            AreHotkeysEnabled() &&
            !inEvaluation)
        {
            if (KanaEvaluationShortcutFormatter.TryResolveSingleMethodShortcut(
                    Input.GetKeyDown(KanaEvaluationShortcutFormatter.SwitchCircleKey),
                    Input.GetKeyDown(KanaEvaluationShortcutFormatter.SwitchSectorKey),
                    Input.GetKeyDown(KanaEvaluationShortcutFormatter.SwitchDialKey),
                    out string targetMethod))
            {
                TrySwitchMethod(targetMethod, out _);
            }
        }

        if (!string.IsNullOrEmpty(statusNotice) && Time.realtimeSinceStartup >= noticeClearRealtime)
        {
            statusNotice = string.Empty;
            if (statusNoticeText != null)
                statusNoticeText.text = string.Empty;
        }

        if (HasViewportOrCameraChanged())
        {
            CaptureViewportSnapshot();
            ClampAllToVisibleBounds();
        }

        bool visible = ShouldBeVisible();
        bool interactable = CanSwitchNow();
        string method = GetCurrentMethodId();
        KanaInputDeviceMode deviceMode = GetCurrentInputDeviceMode();
        float gain = ringController != null ? ringController.DialRotationGain : 1.0f;
        bool hotkeys = AreHotkeysEnabled();

        if (visible != lastRenderedVisible ||
            isExpanded != lastRenderedExpanded ||
            interactable != lastRenderedInteractable ||
            hotkeys != lastRenderedHotkeys ||
            deviceMode != lastRenderedDevice ||
            !string.Equals(method, lastRenderedMethod, StringComparison.Ordinal) ||
            Mathf.Abs(gain - lastRenderedGain) > 0.01f)
        {
            RefreshView();
        }
    }

    public void ToggleExpanded()
    {
        SetExpanded(!isExpanded);
    }

    public void SetExpanded(bool expanded)
    {
        if (isExpanded == expanded)
            return;

        isExpanded = expanded;
        if (!isExpanded && isDraggingPanel)
            HandlePanelDragStateChanged(false);

        RefreshView();
        ClampAllToVisibleBounds();
    }

    public void SetCompletelyHidden(bool hidden)
    {
        if (isCompletelyHidden == hidden)
            return;

        isCompletelyHidden = hidden;
        if (isCompletelyHidden && isDraggingPanel)
            HandlePanelDragStateChanged(false);
        RefreshView();
    }

    /// <summary>
    /// 入力途中・復帰中・評価セッション進行中・ドラッグ中でない安全な待機状態のみ true を返します。
    /// </summary>
    public bool CanSwitchNow()
    {
        if (isDraggingPanel)
            return false;

        if (evaluationController != null && evaluationController.IsEvaluationSessionInProgress)
            return false;

        if (ringController != null && !ringController.IsIdleForModeSwitch())
            return false;

        return true;
    }

    public bool TrySwitchMethod(string methodId)
    {
        return TrySwitchMethod(methodId, out _);
    }

    /// <summary>
    /// UIボタンおよびF5/F6/F7ショートカットの共通切替経路です（Phase 3.1.1）。
    /// 既存文字列・手役割・キー寸法・各方式の設定を保持し、失敗時は理由を表示します。
    /// </summary>
    public bool TrySwitchMethod(string methodId, out string failureReason)
    {
        failureReason = string.Empty;
        ResolveReferences();

        if (string.IsNullOrWhiteSpace(methodId))
        {
            failureReason = "切替先の方式IDが空です。";
            ShowNotice(failureReason);
            return false;
        }

        if (string.Equals(GetCurrentMethodId(), methodId, StringComparison.OrdinalIgnoreCase))
            return false;

        if (isDraggingPanel)
        {
            failureReason = "パネル移動中は方式を切り替えられません。";
            ShowNotice(failureReason);
            return false;
        }

        if (evaluationController != null)
        {
            bool switched = evaluationController.TrySwitchMethodManually(methodId, out failureReason);
            if (!switched && !string.IsNullOrEmpty(failureReason))
                ShowNotice(failureReason);
            else if (switched)
                ClearNotice();
            RefreshView();
            ClampAllToVisibleBounds();
            return switched;
        }

        if (!CanSwitchNow())
        {
            failureReason = "入力操作中または復帰中のため方式を切り替えられません。";
            ShowNotice(failureReason);
            return false;
        }

        if (ringLayout == null)
        {
            failureReason = "KanaRingLayout が見つかりません。";
            ShowNotice(failureReason);
            return false;
        }

        if (string.Equals(methodId, KanaRingInputMethodAdapter.MethodDial, StringComparison.OrdinalIgnoreCase))
        {
            ringLayout.SetInputMethodMode(KanaInputMethodMode.Dial, ringController);
            ringController?.ResetTransientStateForEvaluation();
        }
        else if (string.Equals(methodId, KanaRingInputMethodAdapter.MethodSector, StringComparison.OrdinalIgnoreCase))
        {
            ringLayout.SetInputMethodMode(KanaInputMethodMode.Standard, ringController);
            ringLayout.SetKeyShape(KanaKeyShape.Sector, ringController);
            ringController?.ResetTransientStateForEvaluation();
        }
        else if (string.Equals(methodId, KanaRingInputMethodAdapter.MethodCircle, StringComparison.OrdinalIgnoreCase))
        {
            ringLayout.SetInputMethodMode(KanaInputMethodMode.Standard, ringController);
            ringLayout.SetKeyShape(KanaKeyShape.Circle, ringController);
            ringController?.ResetTransientStateForEvaluation();
        }
        else
        {
            failureReason = $"未対応の方式ID '{methodId}' です。";
            ShowNotice(failureReason);
            return false;
        }

        ClearNotice();
        RefreshView();
        ClampAllToVisibleBounds();
        return true;
    }

    /// <summary>
    /// 入力デバイス（手 / マウス）を安全に切り替えます（Phase 3.2）。
    /// </summary>
    public bool TrySwitchInputDevice(KanaInputDeviceMode mode, out string failureReason)
    {
        failureReason = string.Empty;
        ResolveReferences();

        if (GetCurrentInputDeviceMode() == mode)
            return false;

        if (isDraggingPanel)
        {
            failureReason = "パネル移動中は入力デバイスを切り替えられません。";
            ShowNotice(failureReason);
            return false;
        }

        if (evaluationController != null)
        {
            bool switched = evaluationController.TrySwitchInputDeviceManually(mode, out failureReason);
            if (!switched && !string.IsNullOrEmpty(failureReason))
                ShowNotice(failureReason);
            else if (switched)
                ClearNotice();
            RefreshView();
            return switched;
        }

        if (ringController == null)
        {
            failureReason = "KanaRingController が見つかりません。";
            ShowNotice(failureReason);
            return false;
        }

        bool ok = ringController.TrySetInputDeviceMode(mode, out failureReason);
        if (!ok && !string.IsNullOrEmpty(failureReason))
            ShowNotice(failureReason);
        else if (ok)
            ClearNotice();

        RefreshView();
        return ok;
    }

    /// <summary>
    /// Dial選択時の回転倍率（1.0〜3.0倍）を安全に変更します。
    /// </summary>
    public bool TrySetDialGain(float gain)
    {
        ResolveReferences();
        if (!CanSwitchNow() || ringController == null || ringLayout == null || !ringLayout.IsDialMode)
        {
            ShowNotice("入力中・復帰中は倍率を変更できません。");
            return false;
        }

        bool changed = ringController.SetDialRotationGain(gain);
        if (changed)
            ClearNotice();
        RefreshView();
        return changed;
    }

    /// <summary>
    /// ドラッグ移動した設定パネルを初期位置へ戻します（可視領域内へクランプ）。
    /// </summary>
    public void ResetPanelPosition()
    {
        if (panelGroupRect == null)
            return;

        panelGroupRect.anchoredPosition = ClampPanelAnchoredPosition(panelPosition);
        ClearNotice();
    }

    public string GetCurrentMethodId()
    {
        if (ringLayout != null)
        {
            if (ringLayout.IsDialMode)
                return KanaRingInputMethodAdapter.MethodDial;
            if (ringLayout.UsesSectorShape)
                return KanaRingInputMethodAdapter.MethodSector;
        }
        return KanaRingInputMethodAdapter.MethodCircle;
    }

    public KanaInputDeviceMode GetCurrentInputDeviceMode()
    {
        return ringController != null ? ringController.InputDeviceMode : KanaInputDeviceMode.Hand;
    }

    private bool AreHotkeysEnabled()
    {
        if (evaluationView != null)
            return evaluationView.EnableExperimenterHotkeys;
        return enableMethodHotkeys;
    }

    private bool ShouldBeVisible()
    {
        if (!showSwitcherInNormalMode || isCompletelyHidden)
            return false;

        if (evaluationController != null && evaluationController.IsEvaluationModeActive)
            return false;

        return true;
    }

    public void RefreshView()
    {
        if (!uiBuilt)
            return;

        bool visible = ShouldBeVisible();
        bool showExpanded = visible && isExpanded;
        bool showCollapsed = visible && !isExpanded;
        bool interactable = CanSwitchNow();
        string method = GetCurrentMethodId();
        KanaInputDeviceMode deviceMode = GetCurrentInputDeviceMode();
        bool isDial = string.Equals(method, KanaRingInputMethodAdapter.MethodDial, StringComparison.Ordinal);
        float gain = ringController != null ? ringController.DialRotationGain : 1.0f;
        bool hotkeys = AreHotkeysEnabled();

        lastRenderedVisible = visible;
        lastRenderedExpanded = isExpanded;
        lastRenderedInteractable = interactable;
        lastRenderedMethod = method;
        lastRenderedDevice = deviceMode;
        lastRenderedGain = gain;
        lastRenderedHotkeys = hotkeys;

        if (collapsedButtonRect != null)
            collapsedButtonRect.gameObject.SetActive(showCollapsed);
        if (panelGroupRect != null)
            panelGroupRect.gameObject.SetActive(showExpanded);
        if (gainPanel != null)
            gainPanel.SetActive(showExpanded && isDial);

        if (collapsedToggleLabel != null)
        {
            collapsedToggleLabel.text = KanaEvaluationShortcutFormatter.FormatLabel(
                "入力設定",
                KanaEvaluationShortcutFormatter.ToggleInputSettingsKey,
                hotkeys);
        }

        if (!showExpanded)
            return;

        if (handleTitleText != null)
        {
            handleTitleText.text = KanaEvaluationShortcutFormatter.FormatLabel(
                "≡ 入力設定",
                KanaEvaluationShortcutFormatter.ToggleInputSettingsKey,
                hotkeys);
        }

        if (circleLabel != null)
            circleLabel.text = KanaEvaluationShortcutFormatter.FormatLabel("円形", KanaEvaluationShortcutFormatter.SwitchCircleKey, hotkeys);
        if (sectorLabel != null)
            sectorLabel.text = KanaEvaluationShortcutFormatter.FormatLabel("扇形", KanaEvaluationShortcutFormatter.SwitchSectorKey, hotkeys);
        if (dialLabel != null)
            dialLabel.text = KanaEvaluationShortcutFormatter.FormatLabel("ダイヤル", KanaEvaluationShortcutFormatter.SwitchDialKey, hotkeys);

        if (currentModeText != null)
        {
            string devLabel = deviceMode == KanaInputDeviceMode.Mouse ? "マウス" : "手";
            string methodLabel = isDial
                ? $"ダイヤル({gain.ToString("F1", CultureInfo.InvariantCulture)}x)"
                : method == KanaRingInputMethodAdapter.MethodSector ? "扇形" : "円形";
            string text = $"{methodLabel} / {devLabel}";
            currentModeText.text = interactable ? text : text + " [操作中]";
        }

        UpdateModeButtonVisual(circleButton, circleImage, method == KanaRingInputMethodAdapter.MethodCircle, interactable);
        UpdateModeButtonVisual(sectorButton, sectorImage, method == KanaRingInputMethodAdapter.MethodSector, interactable);
        UpdateModeButtonVisual(dialButton, dialImage, isDial, interactable);

        if (handDeviceButton != null)
            handDeviceButton.interactable = interactable;
        if (handDeviceImage != null)
            handDeviceImage.color = deviceMode == KanaInputDeviceMode.Hand ? ActiveDeviceColor : InactiveButtonColor;

        if (mouseDeviceButton != null)
            mouseDeviceButton.interactable = interactable;
        if (mouseDeviceImage != null)
            mouseDeviceImage.color = deviceMode == KanaInputDeviceMode.Mouse ? ActiveDeviceColor : InactiveButtonColor;

        if (resetPosButton != null)
            resetPosButton.interactable = !isDraggingPanel;
        if (collapseButton != null)
            collapseButton.interactable = !isDraggingPanel;

        if (isDial)
        {
            for (int i = 0; i < GainPresets.Length; i++)
            {
                bool selected = Mathf.Abs(gain - GainPresets[i]) < 0.05f;
                if (gainButtons[i] != null)
                    gainButtons[i].interactable = interactable;
                if (gainImages[i] != null)
                    gainImages[i].color = selected ? ActiveGainColor : InactiveButtonColor;
            }
        }
    }

    private void ClampAllToVisibleBounds()
    {
        if (collapsedButtonRect != null)
            collapsedButtonRect.anchoredPosition = ClampCollapsedButtonPosition(collapsedButtonRect.anchoredPosition);
        if (panelGroupRect != null)
            panelGroupRect.anchoredPosition = ClampPanelAnchoredPosition(panelGroupRect.anchoredPosition);
    }

    private Vector2 ClampCollapsedButtonPosition(Vector2 desiredPos)
    {
        if (overlayRoot == null)
            return desiredPos;

        Rect visibleBounds;
        if (keyboardPresenter == null || !keyboardPresenter.TryGetVisibleBoundsInRect(overlayRoot, out visibleBounds))
            visibleBounds = overlayRoot.rect;

        Vector2 half = CollapsedButtonSize * 0.5f;
        return KanaPanelDragMath.ClampPanelPosition(
            desiredPos,
            visibleBounds,
            -half,
            half,
            visibleBoundsMargin);
    }

    private Vector2 ClampPanelAnchoredPosition(Vector2 desiredPos)
    {
        if (overlayRoot == null)
            return desiredPos;

        Rect visibleBounds;
        if (keyboardPresenter == null || !keyboardPresenter.TryGetVisibleBoundsInRect(overlayRoot, out visibleBounds))
            visibleBounds = overlayRoot.rect;

        bool isDial = gainPanel != null && gainPanel.activeSelf;
        float halfW = PanelWidth * 0.5f;
        float topExtent = HandleHeight * 0.5f + 4f;
        float bottomExtent = -(HandleHeight * 0.5f + ModeRowHeight + DeviceRowHeight + (isDial ? GainRowHeight + 4f : 0f) + 8f);

        return KanaPanelDragMath.ClampPanelPosition(
            desiredPos,
            visibleBounds,
            new Vector2(-halfW, bottomExtent),
            new Vector2(halfW, topExtent),
            visibleBoundsMargin);
    }

    private bool HasViewportOrCameraChanged()
    {
        if (Screen.width != lastScreenWidth || Screen.height != lastScreenHeight)
            return true;

        Camera cam = ResolveActiveCamera();
        if (cam == null)
            return false;

        float fovOrSize = cam.orthographic ? cam.orthographicSize : cam.fieldOfView;
        return (cam.transform.position - lastCameraPos).sqrMagnitude > 0.0001f ||
               Quaternion.Angle(cam.transform.rotation, lastCameraRot) > 0.01f ||
               Mathf.Abs(fovOrSize - lastCameraFovOrSize) > 0.01f;
    }

    private void CaptureViewportSnapshot()
    {
        lastScreenWidth = Screen.width;
        lastScreenHeight = Screen.height;
        Camera cam = ResolveActiveCamera();
        if (cam != null)
        {
            lastCameraPos = cam.transform.position;
            lastCameraRot = cam.transform.rotation;
            lastCameraFovOrSize = cam.orthographic ? cam.orthographicSize : cam.fieldOfView;
        }
    }

    private Camera ResolveActiveCamera()
    {
        if (targetCanvas != null && targetCanvas.worldCamera != null)
            return targetCanvas.worldCamera;
        return Camera.main;
    }

    private void HandlePanelDragStateChanged(bool dragging)
    {
        isDraggingPanel = dragging;
        if (kisInputAdapter != null)
            kisInputAdapter.SuppressButtonInput = dragging;
        RefreshView();
    }

    private void ShowNotice(string message)
    {
        statusNotice = message ?? string.Empty;
        noticeClearRealtime = Time.realtimeSinceStartup + 2.5f;
        if (statusNoticeText != null)
            statusNoticeText.text = statusNotice;
    }

    private void ClearNotice()
    {
        statusNotice = string.Empty;
        if (statusNoticeText != null)
            statusNoticeText.text = string.Empty;
    }

    private static void UpdateModeButtonVisual(Button btn, Image img, bool isSelected, bool interactable)
    {
        if (btn != null)
            btn.interactable = interactable;
        if (img != null)
            img.color = isSelected ? ActiveButtonColor : InactiveButtonColor;
    }

    private void EnsureUiBuilt()
    {
        if (uiBuilt || targetCanvas == null)
            return;

        uiBuilt = true;

        GameObject rootObj = new GameObject("KanaModeSwitcherOverlay", typeof(RectTransform));
        rootObj.layer = targetCanvas.gameObject.layer;
        rootObj.transform.SetParent(targetCanvas.transform, false);
        overlayRoot = rootObj.GetComponent<RectTransform>();
        overlayRoot.anchorMin = Vector2.zero;
        overlayRoot.anchorMax = Vector2.one;
        overlayRoot.offsetMin = Vector2.zero;
        overlayRoot.offsetMax = Vector2.zero;
        overlayRoot.localScale = Vector3.one;
        overlayRoot.localRotation = Quaternion.identity;

        if (kisInputAdapter != null)
        {
            kisInputAdapter.SetOverlayRoot(overlayRoot);
            kisInputAdapter.ClearButtons();
            kisInputAdapter.ClearBlockingPanels();
        }

        // 折りたたみ時の小さな画面端ボタン（既定表示）
        collapsedToggleButton = CreateButton(
            overlayRoot,
            "BtnOpenInputSettings",
            KanaEvaluationShortcutFormatter.FormatLabel("入力設定", KanaEvaluationShortcutFormatter.ToggleInputSettingsKey, AreHotkeysEnabled()),
            collapsedButtonPosition,
            CollapsedButtonSize,
            CollapsedButtonColor,
            11f,
            () => SetExpanded(true));
        collapsedButtonRect = collapsedToggleButton.GetComponent<RectTransform>();
        collapsedToggleLabel = collapsedToggleButton.GetComponentInChildren<TMP_Text>(true);
        EnsureMouseBlockSurface(collapsedToggleButton.gameObject);

        // パネル全体を1つの移動コンテナへ格納（ドラッグ移動で文字盤・評価UI・手カーソルは動かさない）
        GameObject groupObj = new GameObject("ModeSwitcherPanelGroup", typeof(RectTransform));
        groupObj.layer = targetCanvas.gameObject.layer;
        groupObj.transform.SetParent(overlayRoot, false);
        panelGroupRect = groupObj.GetComponent<RectTransform>();
        panelGroupRect.anchorMin = new Vector2(0.5f, 0.5f);
        panelGroupRect.anchorMax = new Vector2(0.5f, 0.5f);
        panelGroupRect.pivot = new Vector2(0.5f, 0.5f);
        panelGroupRect.anchoredPosition = panelPosition;
        panelGroupRect.sizeDelta = new Vector2(PanelWidth, HandleHeight);
        panelGroupRect.localScale = Vector3.one;

        // 0. 物理マウス用ドラッグハンドル＋初期位置リセット＋折りたたみボタン
        GameObject handleObj = CreatePanel(panelGroupRect, "DragHandle", Vector2.zero, new Vector2(PanelWidth, HandleHeight), HandleBgColor);
        EnsureMouseBlockSurface(handleObj);
        RectTransform hRt = handleObj.GetComponent<RectTransform>();
        dragHandle = handleObj.AddComponent<KanaPanelDragHandle>();
        dragHandle.Configure(panelGroupRect, overlayRoot, targetCanvas, ClampPanelAnchoredPosition, HandlePanelDragStateChanged);
        handleTitleText = CreateLabel(hRt, "HandleTitle", "≡ 入力設定 [F4]", new Vector2(-46f, 0f), new Vector2(180f, 18f), 10f, TextAlignmentOptions.Left, new Color(0.84f, 0.90f, 0.98f, 1f));
        resetPosButton = CreateButton(hRt, "BtnResetPos", "初期位置", new Vector2(78f, 0f), new Vector2(54f, 17f), new Color(0.30f, 0.35f, 0.44f, 0.96f), 9f, ResetPanelPosition);
        collapseButton = CreateButton(hRt, "BtnCollapsePanel", "閉じる", new Vector2(124f, 0f), new Vector2(34f, 17f), new Color(0.38f, 0.28f, 0.30f, 0.96f), 9f, () => SetExpanded(false));

        // 1. 方式切替バー（円形 / 扇形 / ダイヤル）
        float modeCenterY = -(HandleHeight * 0.5f + ModeRowHeight * 0.5f);
        modePanel = CreatePanel(panelGroupRect, "ModeSwitcherBar", new Vector2(0f, modeCenterY), new Vector2(PanelWidth, ModeRowHeight), new Color(0.10f, 0.13f, 0.19f, 0.94f));
        EnsureMouseBlockSurface(modePanel);
        RectTransform mRt = modePanel.GetComponent<RectTransform>();
        currentModeText = CreateLabel(mRt, "CurrentMode", "円形 / 手", new Vector2(-56f, 14f), new Vector2(162f, 16f), 10f, TextAlignmentOptions.Left, new Color(0.82f, 0.92f, 1f, 1f));
        statusNoticeText = CreateLabel(mRt, "StatusNotice", string.Empty, new Vector2(64f, 14f), new Vector2(148f, 16f), 8.5f, TextAlignmentOptions.Right, new Color(1f, 0.68f, 0.56f, 1f));

        circleButton = CreateButton(mRt, "BtnModeCircle", "円形 [F5]", new Vector2(-92f, -8f), new Vector2(86f, 22f), ActiveButtonColor, 10f, () => TrySwitchMethod(KanaRingInputMethodAdapter.MethodCircle, out _));
        circleLabel = circleButton.GetComponentInChildren<TMP_Text>(true);
        circleImage = circleButton.GetComponent<Image>();

        sectorButton = CreateButton(mRt, "BtnModeSector", "扇形 [F6]", new Vector2(0f, -8f), new Vector2(86f, 22f), InactiveButtonColor, 10f, () => TrySwitchMethod(KanaRingInputMethodAdapter.MethodSector, out _));
        sectorLabel = sectorButton.GetComponentInChildren<TMP_Text>(true);
        sectorImage = sectorButton.GetComponent<Image>();

        dialButton = CreateButton(mRt, "BtnModeDial", "ダイヤル [F7]", new Vector2(92f, -8f), new Vector2(90f, 22f), InactiveButtonColor, 9.5f, () => TrySwitchMethod(KanaRingInputMethodAdapter.MethodDial, out _));
        dialLabel = dialButton.GetComponentInChildren<TMP_Text>(true);
        dialImage = dialButton.GetComponent<Image>();

        // 2. 入力デバイス切替バー（手 / マウス）
        float deviceCenterY = -(HandleHeight * 0.5f + ModeRowHeight + DeviceRowHeight * 0.5f + 2f);
        devicePanel = CreatePanel(panelGroupRect, "InputDeviceBar", new Vector2(0f, deviceCenterY), new Vector2(PanelWidth, DeviceRowHeight), new Color(0.10f, 0.13f, 0.19f, 0.94f));
        EnsureMouseBlockSurface(devicePanel);
        RectTransform dRt = devicePanel.GetComponent<RectTransform>();
        CreateLabel(dRt, "DeviceLabel", "入力デバイス:", new Vector2(-96f, 0f), new Vector2(82f, 18f), 9.5f, TextAlignmentOptions.Left, new Color(0.84f, 0.90f, 0.98f, 1f));

        handDeviceButton = CreateButton(dRt, "BtnDeviceHand", "手 (Hand)", new Vector2(-2f, 0f), new Vector2(88f, 20f), ActiveDeviceColor, 9.5f, () => TrySwitchInputDevice(KanaInputDeviceMode.Hand, out _));
        handDeviceImage = handDeviceButton.GetComponent<Image>();

        mouseDeviceButton = CreateButton(dRt, "BtnDeviceMouse", "マウス (Mouse)", new Vector2(90f, 0f), new Vector2(88f, 20f), InactiveButtonColor, 9.5f, () => TrySwitchInputDevice(KanaInputDeviceMode.Mouse, out _));
        mouseDeviceImage = mouseDeviceButton.GetComponent<Image>();

        // 3. Dial倍率バー（Dial選択時のみ表示: 1.0 / 1.5 / 2.0 / 2.5 / 3.0）
        float gainCenterY = -(HandleHeight * 0.5f + ModeRowHeight + DeviceRowHeight + GainRowHeight * 0.5f + 4f);
        gainPanel = CreatePanel(panelGroupRect, "DialGainBar", new Vector2(0f, gainCenterY), new Vector2(PanelWidth, GainRowHeight), new Color(0.10f, 0.13f, 0.19f, 0.94f));
        EnsureMouseBlockSurface(gainPanel);
        RectTransform gRt = gainPanel.GetComponent<RectTransform>();
        for (int i = 0; i < GainPresets.Length; i++)
        {
            float presetGain = GainPresets[i];
            float x = -108f + i * 54f;
            string lbl = $"{presetGain.ToString("F1", CultureInfo.InvariantCulture)}x";
            Button b = CreateButton(gRt, $"BtnGain_{i}", lbl, new Vector2(x, 0f), new Vector2(48f, 20f), InactiveButtonColor, 10f, () => TrySetDialGain(presetGain));
            gainButtons[i] = b;
            gainImages[i] = b.GetComponent<Image>();
        }

        if (kisInputAdapter != null)
        {
            kisInputAdapter.RegisterBlockingPanel(collapsedButtonRect);
            kisInputAdapter.RegisterBlockingPanel(hRt);
            kisInputAdapter.RegisterBlockingPanel(mRt);
            kisInputAdapter.RegisterBlockingPanel(dRt);
            kisInputAdapter.RegisterBlockingPanel(gRt);
        }

        ClampAllToVisibleBounds();
    }

    private static void EnsureMouseBlockSurface(GameObject panel)
    {
        if (panel != null && panel.GetComponent<KISStandardUIMouseBlockSurface>() == null)
            panel.AddComponent<KISStandardUIMouseBlockSurface>();
    }

    private void ResolveReferences()
    {
        if (ringController == null)
            ringController = FindObjectOfType<KanaRingController>(true);
        if (ringLayout == null && ringController != null)
            ringLayout = ringController.RingLayout;
        if (ringLayout == null)
            ringLayout = FindObjectOfType<KanaRingLayout>(true);
        if (keyboardPresenter == null && ringController != null)
            keyboardPresenter = ringController.KeyboardPresenter;
        if (keyboardPresenter == null)
            keyboardPresenter = FindObjectOfType<KanaKeyboardPresenter>(true);
        if (!standaloneWithoutEvaluation)
        {
            if (evaluationController == null)
                evaluationController = FindObjectOfType<KanaTextInputEvaluationController>(true);
            if (evaluationView == null)
                evaluationView = FindObjectOfType<KanaTextInputEvaluationView>(true);
        }
        else
        {
            evaluationController = null;
            evaluationView = null;
        }
        if (kisInputAdapter == null)
            kisInputAdapter = GetComponent<KanaEvaluationKISInputAdapter>();
        if (kisInputAdapter == null)
            kisInputAdapter = gameObject.AddComponent<KanaEvaluationKISInputAdapter>();
        if (targetCanvas == null && keyboardPresenter != null && keyboardPresenter.KeyboardRect != null)
            targetCanvas = keyboardPresenter.KeyboardRect.GetComponentInParent<Canvas>();
        if (targetCanvas == null)
            targetCanvas = FindObjectOfType<Canvas>(true);

        if (fontAsset == null)
        {
            TMP_Text[] texts = FindObjectsOfType<TMP_Text>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                if (texts[i] != null && texts[i].font != null &&
                    texts[i].font.name.IndexOf("NotoSansJP", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    fontAsset = texts[i].font;
                    break;
                }
            }
        }
    }

    private GameObject CreatePanel(RectTransform parent, string name, Vector2 anchoredPos, Vector2 size, Color bgColor)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        obj.layer = parent.gameObject.layer;
        obj.transform.SetParent(parent, false);

        RectTransform rt = obj.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;
        rt.localScale = Vector3.one;

        obj.GetComponent<Image>().color = bgColor;
        return obj;
    }

    private TMP_Text CreateLabel(RectTransform parent, string name, string text, Vector2 anchoredPos, Vector2 size, float fontSize, TextAlignmentOptions align, Color color)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        obj.layer = parent.gameObject.layer;
        obj.transform.SetParent(parent, false);

        RectTransform rt = obj.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;
        rt.localScale = Vector3.one;

        TextMeshProUGUI tmp = obj.GetComponent<TextMeshProUGUI>();
        if (fontAsset != null)
            tmp.font = fontAsset;
        tmp.text = text;
        tmp.fontSize = fontSize;
        tmp.alignment = align;
        tmp.color = color;
        tmp.enableWordWrapping = false;
        tmp.overflowMode = TextOverflowModes.Ellipsis;
        tmp.raycastTarget = false;
        return tmp;
    }

    private Button CreateButton(RectTransform parent, string name, string label, Vector2 anchoredPos, Vector2 size, Color bgColor, float fontSize, UnityEngine.Events.UnityAction onClick)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        obj.layer = parent.gameObject.layer;
        obj.transform.SetParent(parent, false);

        RectTransform rt = obj.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;
        rt.localScale = Vector3.one;

        Image img = obj.GetComponent<Image>();
        img.color = bgColor;

        Button btn = obj.GetComponent<Button>();
        btn.targetGraphic = img;
        if (onClick != null)
            btn.onClick.AddListener(onClick);

        CreateLabel(rt, "Label", label, Vector2.zero, size - new Vector2(4f, 2f), fontSize, TextAlignmentOptions.Center, Color.white);
        kisInputAdapter?.RegisterButton(btn);
        return btn;
    }
}
