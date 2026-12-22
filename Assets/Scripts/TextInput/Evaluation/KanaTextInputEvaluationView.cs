using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using KIS.Core;

/// <summary>
/// 評価UI・入力設定パネルのショートカット定義とボタンラベル整形を一元管理します（表示と実動作の単一ソース）。
/// </summary>
public static class KanaEvaluationShortcutFormatter
{
    public const KeyCode ToggleInputSettingsKey = KeyCode.F4;
    public const KeyCode SwitchCircleKey = KeyCode.F5;
    public const KeyCode SwitchSectorKey = KeyCode.F6;
    public const KeyCode SwitchDialKey = KeyCode.F7;
    public const KeyCode PrimaryActionKey = KeyCode.F8;
    public const KeyCode ToggleModeKey = KeyCode.F9;
    public const KeyCode AbortTrialKey = KeyCode.Escape;

    public static string FormatKeyName(KeyCode key)
    {
        if (key == KeyCode.None)
            return string.Empty;
        if (key == KeyCode.Escape)
            return "Esc";
        return key.ToString();
    }

    public static string FormatLabel(string baseLabel, KeyCode shortcutKey, bool shortcutsEnabled)
    {
        string safeBase = baseLabel ?? string.Empty;
        if (!shortcutsEnabled || shortcutKey == KeyCode.None)
            return safeBase;

        string keyText = FormatKeyName(shortcutKey);
        return string.IsNullOrEmpty(keyText) ? safeBase : $"{safeBase} [{keyText}]";
    }

    /// <summary>
    /// F5/F6/F7 の押下状態から単一の切替先方式IDを解決します。
    /// 同時押し（2キー以上）や未押下時は多重切替を防ぐため false を返します。
    /// </summary>
    public static bool TryResolveSingleMethodShortcut(
        bool circleKeyDown,
        bool sectorKeyDown,
        bool dialKeyDown,
        out string methodId)
    {
        int count = (circleKeyDown ? 1 : 0) + (sectorKeyDown ? 1 : 0) + (dialKeyDown ? 1 : 0);
        if (count != 1)
        {
            methodId = string.Empty;
            return false;
        }

        if (circleKeyDown)
            methodId = KanaRingInputMethodAdapter.MethodCircle;
        else if (sectorKeyDown)
            methodId = KanaRingInputMethodAdapter.MethodSector;
        else
            methodId = KanaRingInputMethodAdapter.MethodDial;
        return true;
    }
}

/// <summary>
/// 文字入力評価モード用のオーバーレイUIを構築・更新します。
/// ・通常入力時は評価UIを非表示とし、既存キーボード・入力欄のサイズや配置を縮小・変更しません。
/// ・本番試行中は速度・誤り率・正誤色・自動補完を一切表示せず、課題文・進捗・開始/完了/中止操作のみを表示します。
/// ・入力完了/中止操作は文字入力キーと完全に分離し、文字入力イベントとして混入させません。
/// ・全ボタンを KanaEvaluationKISInputAdapter へ登録し、KIS・マウス・ショートカットのすべてに対応します。
/// </summary>
public class KanaTextInputEvaluationView : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private KanaTextInputEvaluationController controller;
    [SerializeField] private KanaKeyboardPresenter keyboardPresenter;
    [SerializeField] private KanaEvaluationKISInputAdapter kisInputAdapter;
    [SerializeField] private KanaTextInputModeSwitcherView modeSwitcherView;
    [SerializeField] private Canvas targetCanvas;
    [SerializeField] private TMP_FontAsset fontAsset;

    [Header("Entry & Shortcuts")]
    [Tooltip("ONにするとCanvas右上に小さな『評価モード』切替ボタンを表示します（通常入力の邪魔にならない位置）。")]
    [SerializeField] private bool showModeToggleButton = true;
    [Tooltip("実験者向けキーボードショートカット（F9: 評価モード切替、F8: 試行開始/入力完了/次へ、Esc: 試行中止）。OFF時はボタンのショートカット表記も省略します。")]
    [SerializeField] private bool enableExperimenterHotkeys = true;

    [Header("Layout (Canvas Local Units)")]
    [Tooltip("試行中の課題文バーのY位置。既存InputField(y≈192)の上側余白に収まるよう配置します。")]
    [SerializeField] private float promptBarY = 230f;
    [SerializeField] private Vector2 promptBarSize = new Vector2(490f, 54f);

    private static readonly Color ActiveToggleColor = new Color(0.18f, 0.56f, 0.36f, 1f);
    private static readonly Color InactiveToggleColor = new Color(0.30f, 0.33f, 0.39f, 1f);
    private static readonly Color SelectedPresetColor = new Color(0.20f, 0.50f, 0.78f, 1f);
    private static readonly Color UnselectedPresetColor = new Color(0.22f, 0.30f, 0.42f, 1f);

    private RectTransform overlayRoot;
    private Button modeToggleButton;
    private TMP_Text modeToggleLabel;

    // 1. Setup Panel
    private GameObject setupPanel;
    private TMP_InputField participantInput;
    private Button circleToggleButton;
    private TMP_Text circleToggleLabel;
    private Image circleToggleImage;
    private Button sectorToggleButton;
    private TMP_Text sectorToggleLabel;
    private Image sectorToggleImage;
    private Button dialToggleButton;
    private TMP_Text dialToggleLabel;
    private Image dialToggleImage;
    private TMP_Text methodOrderValueText;
    private Button cycleOrderButton;
    private TMP_Text countsValueText;
    private Button presetQuickDemoButton;
    private Image presetQuickDemoImage;
    private Button presetSimpleEvalButton;
    private Image presetSimpleEvalImage;
    private Button presetStandardEvalButton;
    private Image presetStandardEvalImage;
    private TMP_Text setupErrorText;

    private bool circleSelected = true;
    private bool sectorSelected = true;
    private bool dialSelected = false;
    private int selectedOrderPresetIndex;
    private string localSetupNotice = string.Empty;

    // 2. Trial Bar (TrialReady / TrialRunning / TrialFinished)
    private GameObject trialBar;
    private TMP_Text trialProgressText;
    private TMP_Text promptText;
    private TMP_Text trialStatusText;
    private Button startTrialButton;
    private TMP_Text startTrialLabel;
    private Button completeTrialButton;
    private TMP_Text completeTrialLabel;
    private Button abortTrialButton;
    private TMP_Text abortTrialLabel;
    private Button nextTrialButton;
    private TMP_Text nextTrialLabel;
    private Button retrySaveBarButton;

    // 3. Result / Summary Panel (SessionFinished)
    private GameObject summaryPanel;
    private TMP_Text summaryTitleText;
    private TMP_Text summaryBodyText;
    private TMP_Text savePathText;
    private Button summaryRetrySaveButton;
    private Button summaryNewSessionButton;
    private Button summaryExitButton;

    private bool uiBuilt;

    public bool EnableExperimenterHotkeys
    {
        get => enableExperimenterHotkeys;
        set
        {
            if (enableExperimenterHotkeys != value)
            {
                enableExperimenterHotkeys = value;
                RefreshView();
            }
        }
    }

    private void Awake()
    {
        ResolveReferences();
    }

    private void OnEnable()
    {
        ResolveReferences();
        SyncMethodSelectionFromController();
        EnsureUiBuilt();
        if (controller != null)
            controller.OnStateChanged += RefreshView;
        RefreshView();
    }

    private void OnDisable()
    {
        if (controller != null)
            controller.OnStateChanged -= RefreshView;
    }

    private void Update()
    {
        if (!enableExperimenterHotkeys || controller == null)
            return;

        if (Input.GetKeyDown(KanaEvaluationShortcutFormatter.ToggleModeKey))
        {
            if (controller.IsEvaluationModeActive)
                controller.ExitEvaluationMode();
            else
                controller.EnterEvaluationMode();
            return;
        }

        // 通常入力時の方式直接切替ショートカット（F5: 円形 / F6: 扇形 / F7: ダイヤル）
        // 評価モードの早期returnより前に処理する（長押し多重切替・同時押し防止）
        if (!controller.IsEvaluationModeActive)
        {
            if (KanaEvaluationShortcutFormatter.TryResolveSingleMethodShortcut(
                    Input.GetKeyDown(KanaEvaluationShortcutFormatter.SwitchCircleKey),
                    Input.GetKeyDown(KanaEvaluationShortcutFormatter.SwitchSectorKey),
                    Input.GetKeyDown(KanaEvaluationShortcutFormatter.SwitchDialKey),
                    out string targetMethod))
            {
                if (modeSwitcherView != null)
                    modeSwitcherView.TrySwitchMethod(targetMethod, out _);
                else
                    controller.TrySwitchMethodManually(targetMethod, out _);
            }
            return;
        }

        if (Input.GetKeyDown(KanaEvaluationShortcutFormatter.PrimaryActionKey))
        {
            if (controller.State == KanaEvaluationState.TrialReady)
                controller.StartCurrentTrial();
            else if (controller.State == KanaEvaluationState.TrialRunning)
                controller.CompleteCurrentTrial("hotkey_completed");
            else if (controller.State == KanaEvaluationState.TrialFinished)
                controller.AdvanceToNextTrialOrFinish();
        }
        else if (Input.GetKeyDown(KanaEvaluationShortcutFormatter.AbortTrialKey) &&
                 controller.State == KanaEvaluationState.TrialRunning)
        {
            controller.AbortCurrentTrial("hotkey_aborted");
        }
    }

    private void ResolveReferences()
    {
        if (controller == null)
            controller = GetComponent<KanaTextInputEvaluationController>();
        if (controller == null)
            controller = FindObjectOfType<KanaTextInputEvaluationController>(true);
        if (keyboardPresenter == null)
            keyboardPresenter = FindObjectOfType<KanaKeyboardPresenter>(true);
        if (kisInputAdapter == null)
            kisInputAdapter = GetComponent<KanaEvaluationKISInputAdapter>();
        if (kisInputAdapter == null)
            kisInputAdapter = FindObjectOfType<KanaEvaluationKISInputAdapter>(true);
        if (kisInputAdapter == null)
            kisInputAdapter = gameObject.AddComponent<KanaEvaluationKISInputAdapter>();
        if (modeSwitcherView == null)
            modeSwitcherView = FindObjectOfType<KanaTextInputModeSwitcherView>(true);
        if (targetCanvas == null)
            targetCanvas = GetComponentInParent<Canvas>();
        if (targetCanvas == null && keyboardPresenter != null && keyboardPresenter.KeyboardRect != null)
            targetCanvas = keyboardPresenter.KeyboardRect.GetComponentInParent<Canvas>();
        if (targetCanvas == null)
            targetCanvas = FindObjectOfType<Canvas>(true);

        ResolveFontAsset();
    }

    private void ResolveFontAsset()
    {
        if (fontAsset != null)
            return;

        TMP_Text[] texts = FindObjectsOfType<TMP_Text>(true);
        for (int i = 0; i < texts.Length; i++)
        {
            if (texts[i] != null && texts[i].font != null &&
                texts[i].font.name.IndexOf("NotoSansJP", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                fontAsset = texts[i].font;
                return;
            }
        }
    }

    private void SyncMethodSelectionFromController()
    {
        if (controller == null || controller.MethodOrder == null || controller.MethodOrder.Length == 0)
        {
            circleSelected = true;
            sectorSelected = true;
            return;
        }

        bool hasCircle = false;
        bool hasSector = false;
        bool hasDial = false;
        for (int i = 0; i < controller.MethodOrder.Length; i++)
        {
            string m = controller.MethodOrder[i];
            if (string.Equals(m, KanaRingInputMethodAdapter.MethodCircle, StringComparison.OrdinalIgnoreCase))
                hasCircle = true;
            else if (string.Equals(m, KanaRingInputMethodAdapter.MethodSector, StringComparison.OrdinalIgnoreCase))
                hasSector = true;
            else if (string.Equals(m, KanaRingInputMethodAdapter.MethodDial, StringComparison.OrdinalIgnoreCase))
                hasDial = true;
        }

        circleSelected = hasCircle || (!hasSector && !hasDial);
        sectorSelected = hasSector;
        dialSelected = hasDial;
    }

    private void EnsureUiBuilt()
    {
        if (uiBuilt || targetCanvas == null)
            return;

        uiBuilt = true;

        GameObject rootObj = new GameObject("KanaEvaluationOverlay", typeof(RectTransform));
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

        BuildModeToggleButton();
        BuildSetupPanel();
        BuildTrialBar();
        BuildSummaryPanel();

        if (kisInputAdapter != null)
        {
            kisInputAdapter.RegisterBlockingPanel(setupPanel.GetComponent<RectTransform>());
            kisInputAdapter.RegisterBlockingPanel(trialBar.GetComponent<RectTransform>());
            kisInputAdapter.RegisterBlockingPanel(summaryPanel.GetComponent<RectTransform>());
        }

        // 標準EventSystem経由のマウスクリックが評価パネル背景から背後KISへ貫通しないようにする
        EnsureMouseBlockSurface(setupPanel);
        EnsureMouseBlockSurface(trialBar);
        EnsureMouseBlockSurface(summaryPanel);
    }

    private static void EnsureMouseBlockSurface(GameObject panel)
    {
        if (panel != null && panel.GetComponent<KISStandardUIMouseBlockSurface>() == null)
            panel.AddComponent<KISStandardUIMouseBlockSurface>();
    }

    private void BuildModeToggleButton()
    {
        modeToggleButton = CreateButton(
            overlayRoot,
            "Btn_ToggleEvaluationMode",
            KanaEvaluationShortcutFormatter.FormatLabel("評価モード", KanaEvaluationShortcutFormatter.ToggleModeKey, enableExperimenterHotkeys),
            new Vector2(180f, 230f),
            new Vector2(118f, 28f),
            new Color(0.16f, 0.34f, 0.56f, 0.92f),
            Color.white,
            11.5f,
            OnClickToggleEvaluationMode);
        modeToggleLabel = modeToggleButton.GetComponentInChildren<TMP_Text>(true);
        modeToggleButton.gameObject.SetActive(showModeToggleButton);
    }

    private void BuildSetupPanel()
    {
        setupPanel = CreatePanel(overlayRoot, "EvaluationSetupPanel", Vector2.zero, new Vector2(430f, 330f), new Color(0.11f, 0.14f, 0.2f, 0.96f));
        RectTransform rt = setupPanel.GetComponent<RectTransform>();

        CreateLabel(rt, "Title", "文字入力評価モード — セッション設定", new Vector2(0f, 138f), new Vector2(400f, 26f), 16f, TextAlignmentOptions.Center, Color.white);

        CreateLabel(rt, "LblParticipant", "被験者ID (匿名コード):", new Vector2(-115f, 98f), new Vector2(155f, 24f), 12.5f, TextAlignmentOptions.Left, new Color(0.85f, 0.9f, 1f, 1f));
        participantInput = CreateSimpleInputField(rt, "InputParticipantId", new Vector2(72f, 98f), new Vector2(185f, 26f), controller != null ? controller.ParticipantId : "P001");

        // 方式の個別選択（円形 / 扇形 / ダイヤル）
        CreateLabel(rt, "LblMethods", "使用方式 (1〜3方式):", new Vector2(-132f, 60f), new Vector2(130f, 24f), 12f, TextAlignmentOptions.Left, new Color(0.85f, 0.9f, 1f, 1f));
        circleToggleButton = CreateButton(rt, "BtnToggleCircle", "円形: ON", new Vector2(-14f, 60f), new Vector2(78f, 26f), ActiveToggleColor, Color.white, 11f, OnClickToggleCircle);
        circleToggleLabel = circleToggleButton.GetComponentInChildren<TMP_Text>(true);
        circleToggleImage = circleToggleButton.GetComponent<Image>();

        sectorToggleButton = CreateButton(rt, "BtnToggleSector", "扇形: ON", new Vector2(68f, 60f), new Vector2(78f, 26f), ActiveToggleColor, Color.white, 11f, OnClickToggleSector);
        sectorToggleLabel = sectorToggleButton.GetComponentInChildren<TMP_Text>(true);
        sectorToggleImage = sectorToggleButton.GetComponent<Image>();

        dialToggleButton = CreateButton(rt, "BtnToggleDial", "ダイヤル: OFF", new Vector2(156f, 60f), new Vector2(92f, 26f), InactiveToggleColor, Color.white, 10.5f, OnClickToggleDial);
        dialToggleLabel = dialToggleButton.GetComponentInChildren<TMP_Text>(true);
        dialToggleImage = dialToggleButton.GetComponent<Image>();

        // 方式順（均衡化）
        CreateLabel(rt, "LblOrder", "方式順 (均衡化):", new Vector2(-115f, 24f), new Vector2(155f, 24f), 12.5f, TextAlignmentOptions.Left, new Color(0.85f, 0.9f, 1f, 1f));
        methodOrderValueText = CreateLabel(rt, "ValOrder", "circle -> sector", new Vector2(22f, 24f), new Vector2(138f, 24f), 12.5f, TextAlignmentOptions.Left, Color.white);
        cycleOrderButton = CreateButton(rt, "BtnCycleOrder", "順序切替", new Vector2(142f, 24f), new Vector2(82f, 26f), new Color(0.24f, 0.44f, 0.68f, 1f), Color.white, 11.5f, OnClickCycleMethodOrder);

        // プリセット選択（クイック実演 / 簡易評価 / 標準評価）
        CreateLabel(rt, "LblPresets", "プリセット選択:", new Vector2(-115f, -12f), new Vector2(155f, 22f), 12.5f, TextAlignmentOptions.Left, new Color(0.85f, 0.9f, 1f, 1f));

        presetQuickDemoButton = CreateButton(rt, "BtnPresetQuickDemo", "クイック実演\n(単語1)", new Vector2(-132f, -46f), new Vector2(124f, 36f), UnselectedPresetColor, Color.white, 11f, () => OnClickSelectPreset(KanaEvaluationPresetIds.QuickDemo));
        presetQuickDemoImage = presetQuickDemoButton.GetComponent<Image>();

        presetSimpleEvalButton = CreateButton(rt, "BtnPresetSimpleEval", "簡易評価\n(単語1 / 文1)", new Vector2(0f, -46f), new Vector2(124f, 36f), UnselectedPresetColor, Color.white, 11f, () => OnClickSelectPreset(KanaEvaluationPresetIds.SimpleEval));
        presetSimpleEvalImage = presetSimpleEvalButton.GetComponent<Image>();

        presetStandardEvalButton = CreateButton(rt, "BtnPresetStandardEval", "標準評価\n(2 / 0 / 2 / 2)", new Vector2(132f, -46f), new Vector2(124f, 36f), SelectedPresetColor, Color.white, 11f, () => OnClickSelectPreset(KanaEvaluationPresetIds.StandardEval));
        presetStandardEvalImage = presetStandardEvalButton.GetComponent<Image>();

        countsValueText = CreateLabel(rt, "ValCounts", string.Empty, new Vector2(0f, -82f), new Vector2(396f, 24f), 11.5f, TextAlignmentOptions.Center, new Color(0.88f, 0.95f, 1f, 1f));
        setupErrorText = CreateLabel(rt, "ErrorText", string.Empty, new Vector2(0f, -104f), new Vector2(396f, 24f), 11f, TextAlignmentOptions.Center, new Color(1f, 0.58f, 0.58f, 1f));

        CreateButton(rt, "BtnStartSession", "セッション開始", new Vector2(-84f, -138f), new Vector2(148f, 34f), new Color(0.18f, 0.58f, 0.34f, 1f), Color.white, 13.5f, OnClickStartSession);
        CreateButton(rt, "BtnBackToNormal", "通常入力へ戻る", new Vector2(84f, -138f), new Vector2(148f, 34f), new Color(0.36f, 0.38f, 0.44f, 1f), Color.white, 13f, OnClickExitEvaluationMode);
    }

    private void BuildTrialBar()
    {
        trialBar = CreatePanel(overlayRoot, "EvaluationTrialBar", new Vector2(-10f, promptBarY), promptBarSize, new Color(0.1f, 0.13f, 0.19f, 0.94f));
        RectTransform rt = trialBar.GetComponent<RectTransform>();

        trialProgressText = CreateLabel(rt, "Progress", "方式: Circle | 1/6 [文章]", new Vector2(-115f, 16f), new Vector2(245f, 18f), 11f, TextAlignmentOptions.Left, new Color(0.76f, 0.88f, 1f, 1f));
        trialStatusText = CreateLabel(rt, "Status", string.Empty, new Vector2(120f, 16f), new Vector2(230f, 18f), 10f, TextAlignmentOptions.Right, new Color(1f, 0.86f, 0.52f, 1f));

        promptText = CreateLabel(rt, "PromptText", "課題文", new Vector2(-95f, -8f), new Vector2(280f, 28f), 17.5f, TextAlignmentOptions.Left, Color.white);

        startTrialButton = CreateButton(rt, "BtnStartTrial", "計測開始", new Vector2(168f, -8f), new Vector2(120f, 26f), new Color(0.18f, 0.58f, 0.34f, 1f), Color.white, 11.5f, () => controller?.StartCurrentTrial());
        startTrialLabel = startTrialButton.GetComponentInChildren<TMP_Text>(true);

        completeTrialButton = CreateButton(rt, "BtnCompleteTrial", "入力完了", new Vector2(106f, -8f), new Vector2(106f, 26f), new Color(0.16f, 0.52f, 0.78f, 1f), Color.white, 11.5f, () => controller?.CompleteCurrentTrial("button_completed"));
        completeTrialLabel = completeTrialButton.GetComponentInChildren<TMP_Text>(true);

        abortTrialButton = CreateButton(rt, "BtnAbortTrial", "中止", new Vector2(200f, -8f), new Vector2(76f, 26f), new Color(0.68f, 0.24f, 0.24f, 1f), Color.white, 11.5f, () => controller?.AbortCurrentTrial("button_aborted"));
        abortTrialLabel = abortTrialButton.GetComponentInChildren<TMP_Text>(true);

        nextTrialButton = CreateButton(rt, "BtnNextTrial", "次へ", new Vector2(174f, -8f), new Vector2(104f, 26f), new Color(0.18f, 0.58f, 0.34f, 1f), Color.white, 11.5f, () => controller?.AdvanceToNextTrialOrFinish());
        nextTrialLabel = nextTrialButton.GetComponentInChildren<TMP_Text>(true);

        retrySaveBarButton = CreateButton(rt, "BtnRetrySaveBar", "再保存", new Vector2(80f, -8f), new Vector2(72f, 26f), new Color(0.75f, 0.45f, 0.14f, 1f), Color.white, 11f, () => controller?.RetrySave());
    }

    private void BuildSummaryPanel()
    {
        summaryPanel = CreatePanel(overlayRoot, "EvaluationSummaryPanel", Vector2.zero, new Vector2(470f, 305f), new Color(0.1f, 0.13f, 0.19f, 0.96f));
        RectTransform rt = summaryPanel.GetComponent<RectTransform>();

        summaryTitleText = CreateLabel(rt, "SummaryTitle", "評価セッション結果", new Vector2(0f, 128f), new Vector2(440f, 26f), 15.5f, TextAlignmentOptions.Center, Color.white);
        summaryBodyText = CreateLabel(rt, "SummaryBody", string.Empty, new Vector2(0f, 18f), new Vector2(440f, 174f), 11.5f, TextAlignmentOptions.TopLeft, new Color(0.92f, 0.95f, 1f, 1f));
        summaryBodyText.enableWordWrapping = true;

        savePathText = CreateLabel(rt, "SavePath", string.Empty, new Vector2(0f, -86f), new Vector2(440f, 26f), 10f, TextAlignmentOptions.Left, new Color(0.72f, 0.88f, 0.78f, 1f));
        savePathText.enableWordWrapping = true;

        summaryRetrySaveButton = CreateButton(rt, "BtnRetrySave", "再保存", new Vector2(-148f, -124f), new Vector2(100f, 30f), new Color(0.75f, 0.45f, 0.14f, 1f), Color.white, 12f, () => controller?.RetrySave());
        summaryNewSessionButton = CreateButton(rt, "BtnNewSession", "新規セッション", new Vector2(0f, -124f), new Vector2(130f, 30f), new Color(0.18f, 0.58f, 0.34f, 1f), Color.white, 12f, () => controller?.EnterEvaluationMode());
        summaryExitButton = CreateButton(rt, "BtnExitSummary", "通常入力へ戻る", new Vector2(148f, -124f), new Vector2(128f, 30f), new Color(0.36f, 0.38f, 0.44f, 1f), Color.white, 12f, OnClickExitEvaluationMode);
    }

    public void RefreshView()
    {
        if (!uiBuilt || controller == null)
            return;

        KanaEvaluationState st = controller.State;

        if (modeToggleButton != null)
        {
            modeToggleButton.gameObject.SetActive(showModeToggleButton && st != KanaEvaluationState.TrialRunning);
            if (modeToggleLabel != null)
            {
                string baseToggle = controller.IsEvaluationModeActive ? "通常入力へ" : "評価モード";
                modeToggleLabel.text = KanaEvaluationShortcutFormatter.FormatLabel(
                    baseToggle,
                    KanaEvaluationShortcutFormatter.ToggleModeKey,
                    enableExperimenterHotkeys);
            }
        }

        // ショートカット割当のある試行操作ボタンのラベルを同期（無効時は省略）
        if (startTrialLabel != null)
            startTrialLabel.text = KanaEvaluationShortcutFormatter.FormatLabel("計測開始", KanaEvaluationShortcutFormatter.PrimaryActionKey, enableExperimenterHotkeys);
        if (completeTrialLabel != null)
            completeTrialLabel.text = KanaEvaluationShortcutFormatter.FormatLabel("入力完了", KanaEvaluationShortcutFormatter.PrimaryActionKey, enableExperimenterHotkeys);
        if (abortTrialLabel != null)
            abortTrialLabel.text = KanaEvaluationShortcutFormatter.FormatLabel("中止", KanaEvaluationShortcutFormatter.AbortTrialKey, enableExperimenterHotkeys);
        if (nextTrialLabel != null)
            nextTrialLabel.text = KanaEvaluationShortcutFormatter.FormatLabel("次へ", KanaEvaluationShortcutFormatter.PrimaryActionKey, enableExperimenterHotkeys);

        setupPanel.SetActive(st == KanaEvaluationState.SessionSetup);
        trialBar.SetActive(st == KanaEvaluationState.TrialReady || st == KanaEvaluationState.TrialRunning || st == KanaEvaluationState.TrialFinished);
        summaryPanel.SetActive(st == KanaEvaluationState.SessionFinished);

        if (st == KanaEvaluationState.SessionSetup)
        {
            RefreshSetupPanel();
        }
        else if (st == KanaEvaluationState.TrialReady || st == KanaEvaluationState.TrialRunning || st == KanaEvaluationState.TrialFinished)
        {
            KanaScheduledTrial scheduled = controller.CurrentScheduledTrial;
            if (scheduled != null && scheduled.task != null)
            {
                string modeLabel = scheduled.task.is_practice
                    ? "練習"
                    : scheduled.task.mode == KanaEvaluationMode.ShortWord
                        ? "単語"
                        : scheduled.task.mode == KanaEvaluationMode.RandomString ? "ランダム" : "文章";
                trialProgressText.text = $"方式: {scheduled.method_id} | {controller.CurrentTrialIndex + 1}/{controller.Schedule.Count} [{modeLabel}] ({scheduled.task.task_id})";
                // 本番中に正誤色・補完は一切出さず、純粋な目標文のみ白文字で提示
                promptText.color = Color.white;
                promptText.text = scheduled.task.target_text;
            }

            if (st == KanaEvaluationState.TrialRunning)
            {
                // 本番計測中は速度・誤り率を一切表示しない
                trialStatusText.text = "計測中";
            }
            else if (st == KanaEvaluationState.TrialFinished && controller.ShouldShowMetricsAfterLastTrial() && controller.LastTrialResult != null)
            {
                KanaTrialMetrics m = controller.LastTrialResult.metrics;
                string cpmStr = m.TaskCPM.HasValue ? m.TaskCPM.Value.ToString("F1", CultureInfo.InvariantCulture) : "-";
                string cerStr = m.CER.HasValue ? m.CER.Value.ToString("F1", CultureInfo.InvariantCulture) + "%" : "-";
                trialStatusText.text = $"TaskCPM:{cpmStr} CER:{cerStr}";
            }
            else
            {
                trialStatusText.text = !string.IsNullOrEmpty(controller.LastErrorMessage)
                    ? controller.LastErrorMessage
                    : controller.LastStatusMessage;
            }

            startTrialButton.gameObject.SetActive(st == KanaEvaluationState.TrialReady);
            completeTrialButton.gameObject.SetActive(st == KanaEvaluationState.TrialRunning);
            abortTrialButton.gameObject.SetActive(st == KanaEvaluationState.TrialRunning);
            nextTrialButton.gameObject.SetActive(st == KanaEvaluationState.TrialFinished);
            retrySaveBarButton.gameObject.SetActive(st == KanaEvaluationState.TrialFinished && controller.HasUnsavedData);
        }
        else if (st == KanaEvaluationState.SessionFinished)
        {
            string activePreset = controller.ActiveConfig != null ? controller.ActiveConfig.preset_id : controller.PresetId;
            string presetDisplay = KanaEvaluationPresetIds.GetDisplayName(activePreset);
            summaryTitleText.text = $"評価セッション結果 ({presetDisplay} / 被験者: {controller.ActiveConfig?.participant_id ?? controller.ParticipantId})";
            summaryBodyText.text = BuildSessionSummaryText();
            savePathText.text = controller.HasUnsavedData
                ? $"保存エラーあり: {controller.LastErrorMessage}\n保存先: {controller.SaveDirectory}"
                : $"保存先: {controller.SaveDirectory}";
            summaryRetrySaveButton.gameObject.SetActive(controller.HasUnsavedData);
        }
    }

    private void RefreshSetupPanel()
    {
        if (circleToggleLabel != null)
            circleToggleLabel.text = circleSelected ? "円形: ON" : "円形: OFF";
        if (circleToggleImage != null)
            circleToggleImage.color = circleSelected ? ActiveToggleColor : InactiveToggleColor;

        if (sectorToggleLabel != null)
            sectorToggleLabel.text = sectorSelected ? "扇形: ON" : "扇形: OFF";
        if (sectorToggleImage != null)
            sectorToggleImage.color = sectorSelected ? ActiveToggleColor : InactiveToggleColor;

        if (dialToggleLabel != null)
            dialToggleLabel.text = dialSelected ? "ダイヤル: ON" : "ダイヤル: OFF";
        if (dialToggleImage != null)
            dialToggleImage.color = dialSelected ? ActiveToggleColor : InactiveToggleColor;

        int methodCount = controller.MethodOrder != null ? controller.MethodOrder.Length : 0;
        if (methodOrderValueText != null)
        {
            if (methodCount == 0)
                methodOrderValueText.text = "(未選択)";
            else if (methodCount == 1)
                methodOrderValueText.text = $"{controller.MethodOrder[0]} (単独)";
            else
                methodOrderValueText.text = string.Join(" -> ", controller.MethodOrder);
        }

        if (cycleOrderButton != null)
            cycleOrderButton.interactable = methodCount >= 2;

        string activePreset = controller.PresetId;
        if (presetQuickDemoImage != null)
            presetQuickDemoImage.color = string.Equals(activePreset, KanaEvaluationPresetIds.QuickDemo, StringComparison.OrdinalIgnoreCase)
                ? SelectedPresetColor : UnselectedPresetColor;
        if (presetSimpleEvalImage != null)
            presetSimpleEvalImage.color = string.Equals(activePreset, KanaEvaluationPresetIds.SimpleEval, StringComparison.OrdinalIgnoreCase)
                ? SelectedPresetColor : UnselectedPresetColor;
        if (presetStandardEvalImage != null)
            presetStandardEvalImage.color = string.Equals(activePreset, KanaEvaluationPresetIds.StandardEval, StringComparison.OrdinalIgnoreCase)
                ? SelectedPresetColor : UnselectedPresetColor;

        int totalTrials = controller.CalculatePlannedTotalTrials();
        if (countsValueText != null)
        {
            string presetLabel = KanaEvaluationPresetIds.GetDisplayName(activePreset);
            countsValueText.text =
                $"[{presetLabel}] 練習{controller.PracticeSentenceCount} / 単語{controller.ProductionShortWordCount} / 文{controller.ProductionSentenceCount} / ランダム{controller.ProductionRandomCount} | 合計 {totalTrials}問 ({methodCount}方式)";
        }

        if (setupErrorText != null)
        {
            setupErrorText.text = !string.IsNullOrEmpty(controller.LastErrorMessage)
                ? controller.LastErrorMessage
                : localSetupNotice;
        }
    }

    private string BuildSessionSummaryText()
    {
        IReadOnlyList<KanaTrialResult> results = controller.CompletedTrials;
        List<KanaMethodSummaryStats> stats = KanaMethodSummaryStats.SummarizeByMethod(results);
        string activePreset = controller.ActiveConfig != null ? controller.ActiveConfig.preset_id : controller.PresetId;
        bool isFormal = KanaEvaluationPresetIds.IsFormalEvaluationPreset(activePreset);

        StringBuilder sb = new StringBuilder(512);
        sb.AppendLine($"【区分】{KanaEvaluationPresetIds.GetDisplayName(activePreset)} (preset_id={activePreset} / {(isFormal ? "正式評価" : "実演・簡易評価（正式集計と区分）")})");
        sb.AppendLine("【方式別 集計（練習・中止・無効を除外）】");
        if (stats.Count == 0)
        {
            sb.AppendLine("記録された試行はありません。");
        }
        else
        {
            for (int i = 0; i < stats.Count; i++)
            {
                KanaMethodSummaryStats s = stats[i];
                sb.AppendLine(
                    $"・{s.MethodId}: 完了={s.ProductionCompletedCount} (練習={s.PracticeCount}, 中止={s.AbortedCount}, 無効={s.InvalidatedCount}) | " +
                    $"TaskCPM={Fmt(s.MeanTaskCPM)} / EntryCPM={Fmt(s.MeanEntryCPM)} / CER={FmtPct(s.MeanCER)} / TER={FmtPct(s.MeanTER)} / APC={Fmt(s.MeanActionsPerChar)}");
            }
        }

        sb.AppendLine();
        sb.AppendLine("【試行一覧】");
        int maxRows = Math.Min(results.Count, 8);
        for (int i = 0; i < maxRows; i++)
        {
            KanaTrialResult r = results[i];
            string tag = r.is_practice ? "練習" : r.outcome.ToString();
            sb.AppendLine(
                $"#{r.trial_order} [{r.method_id}/{tag}] {r.task_id}: " +
                $"CPM={Fmt(r.metrics.TaskCPM)} CER={FmtPct(r.metrics.CER)} TER={FmtPct(r.metrics.TER)} Time={r.metrics.TaskTimeSec.ToString("F1", CultureInfo.InvariantCulture)}s");
        }

        if (results.Count > maxRows)
            sb.AppendLine($"...他 {results.Count - maxRows} 試行（詳細は trials.csv を参照）");

        return sb.ToString();
    }

    private static string Fmt(double? value)
    {
        return value.HasValue ? value.Value.ToString("F1", CultureInfo.InvariantCulture) : "-";
    }

    private static string FmtPct(double? value)
    {
        return value.HasValue ? value.Value.ToString("F1", CultureInfo.InvariantCulture) + "%" : "-";
    }

    private void OnClickToggleEvaluationMode()
    {
        if (controller == null)
            return;

        if (controller.IsEvaluationModeActive)
            controller.ExitEvaluationMode();
        else
            controller.EnterEvaluationMode();
    }

    private void OnClickToggleCircle()
    {
        if (controller == null || controller.IsTrialRunning)
            return;

        if (circleSelected && !sectorSelected && !dialSelected)
        {
            localSetupNotice = "使用方式は最低1つ選択してください。";
            RefreshView();
            return;
        }

        circleSelected = !circleSelected;
        localSetupNotice = string.Empty;
        ApplySelectedMethodsToController();
    }

    private void OnClickToggleSector()
    {
        if (controller == null || controller.IsTrialRunning)
            return;

        if (sectorSelected && !circleSelected && !dialSelected)
        {
            localSetupNotice = "使用方式は最低1つ選択してください。";
            RefreshView();
            return;
        }

        sectorSelected = !sectorSelected;
        localSetupNotice = string.Empty;
        ApplySelectedMethodsToController();
    }

    private void OnClickToggleDial()
    {
        if (controller == null || controller.IsTrialRunning)
            return;

        if (dialSelected && !circleSelected && !sectorSelected)
        {
            localSetupNotice = "使用方式は最低1つ選択してください。";
            RefreshView();
            return;
        }

        dialSelected = !dialSelected;
        localSetupNotice = string.Empty;
        ApplySelectedMethodsToController();
    }

    private void ApplySelectedMethodsToController()
    {
        if (controller == null)
            return;

        List<string> selected = BuildSelectedMethodList();
        List<string[]> orders = KanaTextInputTaskCatalog.GetCounterbalancedMethodOrders(selected);
        if (orders.Count > 0)
        {
            selectedOrderPresetIndex %= orders.Count;
            controller.MethodOrder = orders[selectedOrderPresetIndex];
        }
        else
        {
            controller.MethodOrder = selected.ToArray();
        }

        RefreshView();
    }

    private List<string> BuildSelectedMethodList()
    {
        List<string> list = new List<string>(3);
        if (circleSelected)
            list.Add(KanaRingInputMethodAdapter.MethodCircle);
        if (sectorSelected)
            list.Add(KanaRingInputMethodAdapter.MethodSector);
        if (dialSelected)
            list.Add(KanaRingInputMethodAdapter.MethodDial);
        return list;
    }

    private void OnClickCycleMethodOrder()
    {
        if (controller == null || controller.IsTrialRunning)
            return;

        List<string> selected = BuildSelectedMethodList();
        if (selected.Count < 2)
            return;

        List<string[]> orders = KanaTextInputTaskCatalog.GetCounterbalancedMethodOrders(selected);
        if (orders.Count == 0)
            return;

        selectedOrderPresetIndex = (selectedOrderPresetIndex + 1) % orders.Count;
        controller.MethodOrder = orders[selectedOrderPresetIndex];
        localSetupNotice = string.Empty;
        RefreshView();
    }

    private void OnClickSelectPreset(string presetId)
    {
        if (controller == null || controller.IsTrialRunning)
            return;

        localSetupNotice = string.Empty;
        controller.ApplyPreset(presetId);
    }

    private void OnClickStartSession()
    {
        if (controller == null)
            return;

        localSetupNotice = string.Empty;
        if (participantInput != null && !string.IsNullOrWhiteSpace(participantInput.text))
            controller.ParticipantId = participantInput.text.Trim();

        controller.StartSession();
    }

    private void OnClickExitEvaluationMode()
    {
        controller?.ExitEvaluationMode();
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

        Image img = obj.GetComponent<Image>();
        img.color = bgColor;
        return obj;
    }

    private TMP_Text CreateLabel(
        RectTransform parent,
        string name,
        string text,
        Vector2 anchoredPos,
        Vector2 size,
        float fontSize,
        TextAlignmentOptions align,
        Color color)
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

    private Button CreateButton(
        RectTransform parent,
        string name,
        string label,
        Vector2 anchoredPos,
        Vector2 size,
        Color bgColor,
        Color textColor,
        float fontSize,
        UnityEngine.Events.UnityAction onClick)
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

        CreateLabel(rt, "Label", label, Vector2.zero, size - new Vector2(6f, 4f), fontSize, TextAlignmentOptions.Center, textColor);
        kisInputAdapter?.RegisterButton(btn);
        return btn;
    }

    private TMP_InputField CreateSimpleInputField(
        RectTransform parent,
        string name,
        Vector2 anchoredPos,
        Vector2 size,
        string initialText)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(TMP_InputField));
        obj.layer = parent.gameObject.layer;
        obj.transform.SetParent(parent, false);

        RectTransform rt = obj.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;
        rt.localScale = Vector3.one;

        Image bg = obj.GetComponent<Image>();
        bg.color = new Color(0.95f, 0.96f, 0.99f, 1f);

        GameObject textArea = new GameObject("Text Area", typeof(RectTransform));
        textArea.layer = obj.layer;
        textArea.transform.SetParent(obj.transform, false);
        RectTransform taRt = textArea.GetComponent<RectTransform>();
        taRt.anchorMin = Vector2.zero;
        taRt.anchorMax = Vector2.one;
        taRt.offsetMin = new Vector2(6f, 2f);
        taRt.offsetMax = new Vector2(-6f, -2f);

        TMP_Text txt = CreateLabel(taRt, "Text", initialText, Vector2.zero, size - new Vector2(12f, 4f), 13f, TextAlignmentOptions.Left, new Color(0.12f, 0.14f, 0.2f, 1f));
        TMP_InputField field = obj.GetComponent<TMP_InputField>();
        field.textViewport = taRt;
        field.textComponent = txt;
        field.text = initialText;
        return field;
    }
}
