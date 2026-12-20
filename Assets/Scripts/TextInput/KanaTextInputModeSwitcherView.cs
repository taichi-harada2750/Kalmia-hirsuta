using System;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 通常入力用設定パネルのドラッグ移動・カメラ可視領域クランプの純粋幾何計算です（Phase 3.1.1）。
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
/// 実験者が物理マウスで設定パネル自体をドラッグ移動するためのハンドルです（KIS非依存）。
/// World Space Canvas の実描画カメラと親 RectTransform を使って座標変換します。
/// </summary>
public class KanaPanelDragHandle : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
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

    public void OnBeginDrag(PointerEventData eventData)
    {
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
/// 通常文字入力中に円形（Circle）/ 扇形（Sector）/ ダイヤル（Dial）および
/// Dial選択時の回転倍率（1.0〜3.0倍）を安全に切り替えられる小型ゲーム内設定パネルです（Phase 3.1 / 3.1.1）。
/// ・KanaEvaluationKISInputAdapter を流用し、KISジェスチャー・マウス両方に対応します。
/// ・専用ハンドルから物理マウスでパネル自体をドラッグ移動でき、カメラ可視領域へクランプ・初期位置復帰できます。
/// ・F5/F6/F7 のショートカット表示・処理を KanaEvaluationShortcutFormatter と一元化します。
/// ・切替時に既存文字列・手役割・キー寸法・各方式の設定を破壊しません。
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
    [Tooltip("通常入力時の小型方式切替パネルの初期配置座標。")]
    [SerializeField] private Vector2 panelPosition = new Vector2(-132f, 224f);
    [Tooltip("カメラ可視領域境界からのクランプ余白（Canvasローカル単位）。")]
    [SerializeField] private float visibleBoundsMargin = 6f;
    [SerializeField] private bool showSwitcherInNormalMode = true;
    [Tooltip("評価UIが存在しない環境でのF5/F6/F7ショートカット有効設定（評価UIが存在する場合はその設定に同期）。")]
    [SerializeField] private bool enableMethodHotkeys = true;

    private static readonly Color ActiveButtonColor = new Color(0.18f, 0.54f, 0.78f, 0.96f);
    private static readonly Color InactiveButtonColor = new Color(0.22f, 0.26f, 0.34f, 0.92f);
    private static readonly Color ActiveGainColor = new Color(0.18f, 0.58f, 0.36f, 0.96f);
    private static readonly Color HandleBgColor = new Color(0.16f, 0.20f, 0.28f, 0.96f);

    private const float PanelWidth = 286f;
    private const float HandleHeight = 20f;
    private const float ModeRowHeight = 46f;
    private const float GainRowHeight = 26f;

    private RectTransform overlayRoot;
    private RectTransform panelGroupRect;
    private GameObject modePanel;
    private GameObject gainPanel;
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

    private readonly Button[] gainButtons = new Button[GainPresets.Length];
    private readonly Image[] gainImages = new Image[GainPresets.Length];

    private bool uiBuilt;
    private bool isDraggingPanel;
    private float noticeClearRealtime;
    private string statusNotice = string.Empty;
    private string lastRenderedMethod = string.Empty;
    private float lastRenderedGain = -1f;
    private bool lastRenderedInteractable = true;
    private bool lastRenderedVisible = true;
    private bool lastRenderedHotkeys = true;

    private void Awake()
    {
        ResolveReferences();
    }

    private void OnEnable()
    {
        ResolveReferences();
        EnsureUiBuilt();
        if (evaluationController != null)
            evaluationController.OnStateChanged += RefreshView;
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

        // 評価UIが非存在・非アクティブの場合のみ、スタンドアロンでF5/F6/F7を処理（重複発火防止）
        if ((evaluationView == null || !evaluationView.isActiveAndEnabled) &&
            AreHotkeysEnabled() &&
            (evaluationController == null || !evaluationController.IsEvaluationModeActive))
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

        bool visible = ShouldBeVisible();
        bool interactable = CanSwitchNow();
        string method = GetCurrentMethodId();
        float gain = ringController != null ? ringController.DialRotationGain : 1.0f;
        bool hotkeys = AreHotkeysEnabled();

        if (visible != lastRenderedVisible ||
            interactable != lastRenderedInteractable ||
            hotkeys != lastRenderedHotkeys ||
            !string.Equals(method, lastRenderedMethod, StringComparison.Ordinal) ||
            Mathf.Abs(gain - lastRenderedGain) > 0.01f)
        {
            RefreshView();
        }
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

        // 既に選択中の方式は何もしない
        if (string.Equals(GetCurrentMethodId(), methodId, StringComparison.OrdinalIgnoreCase))
            return false;

        if (isDraggingPanel)
        {
            failureReason = "パネル移動中は方式を切り替えられません。";
            ShowNotice(failureReason);
            return false;
        }

        // 評価コントローラが存在する場合は既存の統一経路（TrySwitchMethodManually）を経由
        if (evaluationController != null)
        {
            bool switched = evaluationController.TrySwitchMethodManually(methodId, out failureReason);
            if (!switched && !string.IsNullOrEmpty(failureReason))
                ShowNotice(failureReason);
            else if (switched)
                ClearNotice();
            RefreshView();
            return switched;
        }

        // 評価コントローラ未使用時のフォールバック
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
        return true;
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

    private bool AreHotkeysEnabled()
    {
        if (evaluationView != null)
            return evaluationView.EnableExperimenterHotkeys;
        return enableMethodHotkeys;
    }

    private bool ShouldBeVisible()
    {
        if (!showSwitcherInNormalMode)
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
        bool interactable = CanSwitchNow();
        string method = GetCurrentMethodId();
        bool isDial = string.Equals(method, KanaRingInputMethodAdapter.MethodDial, StringComparison.Ordinal);
        float gain = ringController != null ? ringController.DialRotationGain : 1.0f;
        bool hotkeys = AreHotkeysEnabled();

        lastRenderedVisible = visible;
        lastRenderedInteractable = interactable;
        lastRenderedMethod = method;
        lastRenderedGain = gain;
        lastRenderedHotkeys = hotkeys;

        if (panelGroupRect != null)
            panelGroupRect.gameObject.SetActive(visible);
        if (gainPanel != null)
            gainPanel.SetActive(visible && isDial);

        if (!visible)
            return;

        if (circleLabel != null)
            circleLabel.text = KanaEvaluationShortcutFormatter.FormatLabel("円形", KanaEvaluationShortcutFormatter.SwitchCircleKey, hotkeys);
        if (sectorLabel != null)
            sectorLabel.text = KanaEvaluationShortcutFormatter.FormatLabel("扇形", KanaEvaluationShortcutFormatter.SwitchSectorKey, hotkeys);
        if (dialLabel != null)
            dialLabel.text = KanaEvaluationShortcutFormatter.FormatLabel("ダイヤル", KanaEvaluationShortcutFormatter.SwitchDialKey, hotkeys);

        if (currentModeText != null)
        {
            string label = isDial
                ? $"方式: ダイヤル ({gain.ToString("F1", CultureInfo.InvariantCulture)}x)"
                : method == KanaRingInputMethodAdapter.MethodSector ? "方式: 扇形" : "方式: 円形";
            currentModeText.text = interactable ? label : label + " [操作中]";
        }

        UpdateModeButtonVisual(circleButton, circleImage, method == KanaRingInputMethodAdapter.MethodCircle, interactable);
        UpdateModeButtonVisual(sectorButton, sectorImage, method == KanaRingInputMethodAdapter.MethodSector, interactable);
        UpdateModeButtonVisual(dialButton, dialImage, isDial, interactable);

        if (resetPosButton != null)
            resetPosButton.interactable = !isDraggingPanel;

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

    private Vector2 ClampPanelAnchoredPosition(Vector2 desiredPos)
    {
        if (overlayRoot == null)
            return desiredPos;

        Rect visibleBounds;
        if (keyboardPresenter == null || !keyboardPresenter.TryGetVisibleBoundsInRect(overlayRoot, out visibleBounds))
            visibleBounds = overlayRoot.rect;

        bool isDial = gainPanel != null && gainPanel.activeSelf;
        float halfW = PanelWidth * 0.5f;
        float topExtent = HandleHeight * 0.5f + 10f;
        float bottomExtent = -(ModeRowHeight + (isDial ? GainRowHeight + 4f : 0f) + 14f);

        return KanaPanelDragMath.ClampPanelPosition(
            desiredPos,
            visibleBounds,
            new Vector2(-halfW, bottomExtent),
            new Vector2(halfW, topExtent),
            visibleBoundsMargin);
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

        // パネル全体を1つの移動コンテナへ格納（ドラッグ移動で文字盤・評価UIは動かさない）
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

        // 0. 物理マウス用ドラッグハンドル＋初期位置リセットボタン
        GameObject handleObj = CreatePanel(panelGroupRect, "DragHandle", Vector2.zero, new Vector2(PanelWidth, HandleHeight), HandleBgColor);
        RectTransform hRt = handleObj.GetComponent<RectTransform>();
        dragHandle = handleObj.AddComponent<KanaPanelDragHandle>();
        dragHandle.Configure(panelGroupRect, overlayRoot, targetCanvas, ClampPanelAnchoredPosition, HandlePanelDragStateChanged);
        CreateLabel(hRt, "HandleTitle", "≡ 入力設定 (ドラッグ移動)", new Vector2(-28f, 0f), new Vector2(210f, 18f), 10f, TextAlignmentOptions.Left, new Color(0.84f, 0.90f, 0.98f, 1f));
        resetPosButton = CreateButton(hRt, "BtnResetPos", "初期位置", new Vector2(114f, 0f), new Vector2(52f, 16f), new Color(0.30f, 0.35f, 0.44f, 0.96f), 9f, ResetPanelPosition);

        // 1. 方式切替バー（円形 / 扇形 / ダイヤル）
        modePanel = CreatePanel(panelGroupRect, "ModeSwitcherBar", new Vector2(0f, -(HandleHeight * 0.5f + ModeRowHeight * 0.5f)), new Vector2(PanelWidth, ModeRowHeight), new Color(0.10f, 0.13f, 0.19f, 0.92f));
        RectTransform mRt = modePanel.GetComponent<RectTransform>();
        currentModeText = CreateLabel(mRt, "CurrentMode", "方式: 円形", new Vector2(-52f, 14f), new Vector2(170f, 16f), 10.5f, TextAlignmentOptions.Left, new Color(0.82f, 0.92f, 1f, 1f));
        statusNoticeText = CreateLabel(mRt, "StatusNotice", string.Empty, new Vector2(62f, 14f), new Vector2(150f, 16f), 9f, TextAlignmentOptions.Right, new Color(1f, 0.68f, 0.56f, 1f));

        circleButton = CreateButton(mRt, "BtnModeCircle", "円形 [F5]", new Vector2(-92f, -8f), new Vector2(86f, 22f), ActiveButtonColor, 10f, () => TrySwitchMethod(KanaRingInputMethodAdapter.MethodCircle, out _));
        circleLabel = circleButton.GetComponentInChildren<TMP_Text>(true);
        circleImage = circleButton.GetComponent<Image>();

        sectorButton = CreateButton(mRt, "BtnModeSector", "扇形 [F6]", new Vector2(0f, -8f), new Vector2(86f, 22f), InactiveButtonColor, 10f, () => TrySwitchMethod(KanaRingInputMethodAdapter.MethodSector, out _));
        sectorLabel = sectorButton.GetComponentInChildren<TMP_Text>(true);
        sectorImage = sectorButton.GetComponent<Image>();

        dialButton = CreateButton(mRt, "BtnModeDial", "ダイヤル [F7]", new Vector2(92f, -8f), new Vector2(90f, 22f), InactiveButtonColor, 9.5f, () => TrySwitchMethod(KanaRingInputMethodAdapter.MethodDial, out _));
        dialLabel = dialButton.GetComponentInChildren<TMP_Text>(true);
        dialImage = dialButton.GetComponent<Image>();

        // 2. Dial倍率バー（Dial選択時のみ表示: 1.0 / 1.5 / 2.0 / 2.5 / 3.0）
        gainPanel = CreatePanel(panelGroupRect, "DialGainBar", new Vector2(0f, -(HandleHeight * 0.5f + ModeRowHeight + GainRowHeight * 0.5f + 2f)), new Vector2(PanelWidth, GainRowHeight), new Color(0.10f, 0.13f, 0.19f, 0.92f));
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
            kisInputAdapter.RegisterBlockingPanel(hRt);
            kisInputAdapter.RegisterBlockingPanel(mRt);
            kisInputAdapter.RegisterBlockingPanel(gRt);
        }

        // 初期配置もカメラ可視領域内に収める
        panelGroupRect.anchoredPosition = ClampPanelAnchoredPosition(panelPosition);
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
        if (evaluationController == null)
            evaluationController = FindObjectOfType<KanaTextInputEvaluationController>(true);
        if (evaluationView == null)
            evaluationView = FindObjectOfType<KanaTextInputEvaluationView>(true);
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
