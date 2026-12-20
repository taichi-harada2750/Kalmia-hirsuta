using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 文字入力評価モード用のオーバーレイUIを構築・更新します。
/// ・通常入力時は評価UIを非表示とし、既存キーボード・入力欄のサイズや配置を縮小・変更しません。
/// ・本番試行中は速度・誤り率・正誤色・自動補完を一切表示せず、課題文・進捗・開始/完了/中止操作のみを表示します。
/// ・入力完了/中止操作は文字入力キーと完全に分離し、文字入力イベントとして混入させません。
/// </summary>
public class KanaTextInputEvaluationView : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private KanaTextInputEvaluationController controller;
    [SerializeField] private KanaKeyboardPresenter keyboardPresenter;
    [SerializeField] private Canvas targetCanvas;
    [SerializeField] private TMP_FontAsset fontAsset;

    [Header("Entry & Shortcuts")]
    [Tooltip("ONにするとCanvas右上に小さな『評価モード』切替ボタンを表示します（通常入力の邪魔にならない位置）。")]
    [SerializeField] private bool showModeToggleButton = true;
    [Tooltip("実験者向けキーボードショートカット（F9: 評価モード切替、F8: 試行開始/入力完了、Esc: 試行中止）。")]
    [SerializeField] private bool enableExperimenterHotkeys = true;

    [Header("Layout (Canvas Local Units)")]
    [Tooltip("試行中の課題文バーのY位置。既存InputField(y≈192)の上側余白に収まるよう配置します。")]
    [SerializeField] private float promptBarY = 230f;
    [SerializeField] private Vector2 promptBarSize = new Vector2(460f, 52f);

    private RectTransform overlayRoot;
    private Button modeToggleButton;
    private TMP_Text modeToggleLabel;

    // 1. Setup Panel
    private GameObject setupPanel;
    private TMP_InputField participantInput;
    private TMP_Text methodOrderValueText;
    private TMP_Text countsValueText;
    private TMP_Text setupErrorText;
    private int selectedOrderPresetIndex;

    // 2. Trial Bar (TrialReady / TrialRunning / TrialFinished)
    private GameObject trialBar;
    private TMP_Text trialProgressText;
    private TMP_Text promptText;
    private TMP_Text trialStatusText;
    private Button startTrialButton;
    private Button completeTrialButton;
    private Button abortTrialButton;
    private Button nextTrialButton;
    private Button retrySaveBarButton;

    // 3. Result / Summary Panel (TrialFinished optional / SessionFinished)
    private GameObject summaryPanel;
    private TMP_Text summaryTitleText;
    private TMP_Text summaryBodyText;
    private TMP_Text savePathText;
    private Button summaryRetrySaveButton;
    private Button summaryNewSessionButton;
    private Button summaryExitButton;

    private bool uiBuilt;

    private void Awake()
    {
        ResolveReferences();
    }

    private void OnEnable()
    {
        ResolveReferences();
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

        if (Input.GetKeyDown(KeyCode.F9))
        {
            if (controller.IsEvaluationModeActive)
                controller.ExitEvaluationMode();
            else
                controller.EnterEvaluationMode();
            return;
        }

        if (!controller.IsEvaluationModeActive)
            return;

        if (Input.GetKeyDown(KeyCode.F8))
        {
            if (controller.State == KanaEvaluationState.TrialReady)
                controller.StartCurrentTrial();
            else if (controller.State == KanaEvaluationState.TrialRunning)
                controller.CompleteCurrentTrial("hotkey_completed");
            else if (controller.State == KanaEvaluationState.TrialFinished)
                controller.AdvanceToNextTrialOrFinish();
        }
        else if (Input.GetKeyDown(KeyCode.Escape) && controller.State == KanaEvaluationState.TrialRunning)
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

        BuildModeToggleButton();
        BuildSetupPanel();
        BuildTrialBar();
        BuildSummaryPanel();
    }

    private void BuildModeToggleButton()
    {
        modeToggleButton = CreateButton(
            overlayRoot,
            "Btn_ToggleEvaluationMode",
            "評価モード",
            new Vector2(185f, 230f),
            new Vector2(94f, 28f),
            new Color(0.16f, 0.34f, 0.56f, 0.92f),
            Color.white,
            12f,
            OnClickToggleEvaluationMode);
        modeToggleLabel = modeToggleButton.GetComponentInChildren<TMP_Text>(true);
        modeToggleButton.gameObject.SetActive(showModeToggleButton);
    }

    private void BuildSetupPanel()
    {
        setupPanel = CreatePanel(overlayRoot, "EvaluationSetupPanel", Vector2.zero, new Vector2(400f, 290f), new Color(0.11f, 0.14f, 0.2f, 0.96f));
        RectTransform rt = setupPanel.GetComponent<RectTransform>();

        CreateLabel(rt, "Title", "文字入力評価モード — セッション設定", new Vector2(0f, 118f), new Vector2(370f, 28f), 16f, TextAlignmentOptions.Center, Color.white);

        CreateLabel(rt, "LblParticipant", "被験者ID (匿名コード):", new Vector2(-105f, 76f), new Vector2(150f, 24f), 13f, TextAlignmentOptions.Left, new Color(0.85f, 0.9f, 1f, 1f));
        participantInput = CreateSimpleInputField(rt, "InputParticipantId", new Vector2(65f, 76f), new Vector2(170f, 28f), controller != null ? controller.ParticipantId : "P001");

        CreateLabel(rt, "LblOrder", "方式順 (均衡化):", new Vector2(-105f, 36f), new Vector2(150f, 24f), 13f, TextAlignmentOptions.Left, new Color(0.85f, 0.9f, 1f, 1f));
        methodOrderValueText = CreateLabel(rt, "ValOrder", "circle -> sector", new Vector2(20f, 36f), new Vector2(130f, 24f), 13f, TextAlignmentOptions.Left, Color.white);
        CreateButton(rt, "BtnCycleOrder", "順序切替", new Vector2(132f, 36f), new Vector2(80f, 26f), new Color(0.24f, 0.44f, 0.68f, 1f), Color.white, 12f, OnClickCycleMethodOrder);

        CreateLabel(rt, "LblCounts", "課題プリセット:", new Vector2(-105f, -4f), new Vector2(150f, 24f), 13f, TextAlignmentOptions.Left, new Color(0.85f, 0.9f, 1f, 1f));
        countsValueText = CreateLabel(rt, "ValCounts", "練習2 / 文2 / ランダム2", new Vector2(55f, -4f), new Vector2(210f, 24f), 12f, TextAlignmentOptions.Left, Color.white);

        CreateButton(rt, "BtnPresetStandard", "標準(2/2/2)", new Vector2(-115f, -40f), new Vector2(105f, 26f), new Color(0.22f, 0.35f, 0.5f, 1f), Color.white, 11f, () => ApplyPreset(2, 2, 2));
        CreateButton(rt, "BtnPresetPractice", "練習のみ(2/0/0)", new Vector2(0f, -40f), new Vector2(110f, 26f), new Color(0.22f, 0.35f, 0.5f, 1f), Color.white, 11f, () => ApplyPreset(2, 0, 0));
        CreateButton(rt, "BtnPresetRandom", "ランダム(0/0/4)", new Vector2(115f, -40f), new Vector2(110f, 26f), new Color(0.22f, 0.35f, 0.5f, 1f), Color.white, 11f, () => ApplyPreset(0, 0, 4));

        setupErrorText = CreateLabel(rt, "ErrorText", string.Empty, new Vector2(0f, -74f), new Vector2(360f, 32f), 11f, TextAlignmentOptions.Center, new Color(1f, 0.55f, 0.55f, 1f));

        CreateButton(rt, "BtnStartSession", "セッション開始", new Vector2(-78f, -114f), new Vector2(140f, 34f), new Color(0.18f, 0.58f, 0.34f, 1f), Color.white, 14f, OnClickStartSession);
        CreateButton(rt, "BtnBackToNormal", "通常入力へ戻る", new Vector2(78f, -114f), new Vector2(140f, 34f), new Color(0.36f, 0.38f, 0.44f, 1f), Color.white, 13f, OnClickExitEvaluationMode);
    }

    private void BuildTrialBar()
    {
        trialBar = CreatePanel(overlayRoot, "EvaluationTrialBar", new Vector2(-20f, promptBarY), promptBarSize, new Color(0.1f, 0.13f, 0.19f, 0.94f));
        RectTransform rt = trialBar.GetComponent<RectTransform>();

        trialProgressText = CreateLabel(rt, "Progress", "方式: Circle | 1/6 [文章]", new Vector2(-115f, 15f), new Vector2(215f, 18f), 11f, TextAlignmentOptions.Left, new Color(0.76f, 0.88f, 1f, 1f));
        trialStatusText = CreateLabel(rt, "Status", string.Empty, new Vector2(110f, 15f), new Vector2(220f, 18f), 10f, TextAlignmentOptions.Right, new Color(1f, 0.86f, 0.52f, 1f));

        promptText = CreateLabel(rt, "PromptText", "課題文", new Vector2(-55f, -7f), new Vector2(330f, 28f), 18f, TextAlignmentOptions.Left, Color.white);

        startTrialButton = CreateButton(rt, "BtnStartTrial", "計測開始", new Vector2(150f, -7f), new Vector2(82f, 26f), new Color(0.18f, 0.58f, 0.34f, 1f), Color.white, 12f, () => controller?.StartCurrentTrial());
        completeTrialButton = CreateButton(rt, "BtnCompleteTrial", "入力完了", new Vector2(115f, -7f), new Vector2(74f, 26f), new Color(0.16f, 0.52f, 0.78f, 1f), Color.white, 12f, () => controller?.CompleteCurrentTrial("button_completed"));
        abortTrialButton = CreateButton(rt, "BtnAbortTrial", "中止", new Vector2(194f, -7f), new Vector2(58f, 26f), new Color(0.68f, 0.24f, 0.24f, 1f), Color.white, 12f, () => controller?.AbortCurrentTrial("button_aborted"));
        nextTrialButton = CreateButton(rt, "BtnNextTrial", "次へ", new Vector2(150f, -7f), new Vector2(76f, 26f), new Color(0.18f, 0.58f, 0.34f, 1f), Color.white, 12f, () => controller?.AdvanceToNextTrialOrFinish());
        retrySaveBarButton = CreateButton(rt, "BtnRetrySaveBar", "再保存", new Vector2(68f, -7f), new Vector2(68f, 26f), new Color(0.75f, 0.45f, 0.14f, 1f), Color.white, 11f, () => controller?.RetrySave());
    }

    private void BuildSummaryPanel()
    {
        summaryPanel = CreatePanel(overlayRoot, "EvaluationSummaryPanel", Vector2.zero, new Vector2(460f, 300f), new Color(0.1f, 0.13f, 0.19f, 0.96f));
        RectTransform rt = summaryPanel.GetComponent<RectTransform>();

        summaryTitleText = CreateLabel(rt, "SummaryTitle", "評価セッション結果", new Vector2(0f, 126f), new Vector2(430f, 26f), 16f, TextAlignmentOptions.Center, Color.white);
        summaryBodyText = CreateLabel(rt, "SummaryBody", string.Empty, new Vector2(0f, 18f), new Vector2(430f, 170f), 11.5f, TextAlignmentOptions.TopLeft, new Color(0.92f, 0.95f, 1f, 1f));
        summaryBodyText.enableWordWrapping = true;

        savePathText = CreateLabel(rt, "SavePath", string.Empty, new Vector2(0f, -84f), new Vector2(430f, 26f), 10f, TextAlignmentOptions.Left, new Color(0.72f, 0.88f, 0.78f, 1f));
        savePathText.enableWordWrapping = true;

        summaryRetrySaveButton = CreateButton(rt, "BtnRetrySave", "再保存", new Vector2(-145f, -122f), new Vector2(100f, 30f), new Color(0.75f, 0.45f, 0.14f, 1f), Color.white, 12f, () => controller?.RetrySave());
        summaryNewSessionButton = CreateButton(rt, "BtnNewSession", "新規セッション", new Vector2(0f, -122f), new Vector2(130f, 30f), new Color(0.18f, 0.58f, 0.34f, 1f), Color.white, 12f, () => controller?.EnterEvaluationMode());
        summaryExitButton = CreateButton(rt, "BtnExitSummary", "通常入力へ戻る", new Vector2(145f, -122f), new Vector2(125f, 30f), new Color(0.36f, 0.38f, 0.44f, 1f), Color.white, 12f, OnClickExitEvaluationMode);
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
                modeToggleLabel.text = controller.IsEvaluationModeActive ? "通常入力へ" : "評価モード";
        }

        setupPanel.SetActive(st == KanaEvaluationState.SessionSetup);
        trialBar.SetActive(st == KanaEvaluationState.TrialReady || st == KanaEvaluationState.TrialRunning || st == KanaEvaluationState.TrialFinished);
        summaryPanel.SetActive(st == KanaEvaluationState.SessionFinished);

        if (st == KanaEvaluationState.SessionSetup)
        {
            if (methodOrderValueText != null && controller.MethodOrder != null)
                methodOrderValueText.text = string.Join(" -> ", controller.MethodOrder);
            if (countsValueText != null)
                countsValueText.text = $"練習{controller.PracticeSentenceCount} / 文{controller.ProductionSentenceCount} / ランダム{controller.ProductionRandomCount} (各{controller.RandomStringLength}文字)";
            if (setupErrorText != null)
                setupErrorText.text = controller.LastErrorMessage ?? string.Empty;
        }
        else if (st == KanaEvaluationState.TrialReady || st == KanaEvaluationState.TrialRunning || st == KanaEvaluationState.TrialFinished)
        {
            KanaScheduledTrial scheduled = controller.CurrentScheduledTrial;
            if (scheduled != null && scheduled.task != null)
            {
                string modeLabel = scheduled.task.is_practice
                    ? "練習"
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
            summaryTitleText.text = $"評価セッション結果 (被験者: {controller.ActiveConfig?.participant_id ?? controller.ParticipantId})";
            summaryBodyText.text = BuildSessionSummaryText();
            savePathText.text = controller.HasUnsavedData
                ? $"保存エラーあり: {controller.LastErrorMessage}\n保存先: {controller.SaveDirectory}"
                : $"保存先: {controller.SaveDirectory}";
            summaryRetrySaveButton.gameObject.SetActive(controller.HasUnsavedData);
        }
    }

    private string BuildSessionSummaryText()
    {
        IReadOnlyList<KanaTrialResult> results = controller.CompletedTrials;
        List<KanaMethodSummaryStats> stats = KanaMethodSummaryStats.SummarizeByMethod(results);

        StringBuilder sb = new StringBuilder(512);
        sb.AppendLine("【方式別 本番集計（練習・中止・無効を除外）】");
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
                    $"・{s.MethodId}: 本番完了={s.ProductionCompletedCount} (練習={s.PracticeCount}, 中止={s.AbortedCount}, 無効={s.InvalidatedCount}) | " +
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

    private void OnClickCycleMethodOrder()
    {
        if (controller == null || controller.Adapter == null)
            return;

        List<string[]> orders = KanaTextInputTaskCatalog.GetCounterbalancedMethodOrders(controller.Adapter.AvailableMethodIds);
        if (orders.Count == 0)
            return;

        selectedOrderPresetIndex = (selectedOrderPresetIndex + 1) % orders.Count;
        controller.MethodOrder = orders[selectedOrderPresetIndex];
        RefreshView();
    }

    private void ApplyPreset(int practice, int sentence, int random)
    {
        if (controller == null)
            return;

        controller.PracticeSentenceCount = practice;
        controller.ProductionSentenceCount = sentence;
        controller.ProductionRandomCount = random;
        RefreshView();
    }

    private void OnClickStartSession()
    {
        if (controller == null)
            return;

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
