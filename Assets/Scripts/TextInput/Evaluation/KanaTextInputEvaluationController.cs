using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>
/// 評価モードの進行状態を表します。
/// </summary>
public enum KanaEvaluationState
{
    NormalInput = 0,
    SessionSetup = 1,
    TrialReady = 2,
    TrialRunning = 3,
    TrialFinished = 4,
    SessionFinished = 5
}

/// <summary>
/// 文字入力評価モードのセッション進行・試行ライフサイクル・方式切替ロック・
/// 計測・自動保存を統括するコントローラです。
/// 通常の文字入力機能とは独立しており、評価モード無効時は観測イベントを購読しません。
/// </summary>
public class KanaTextInputEvaluationController : MonoBehaviour
{
    [Header("Adapter (Method-Agnostic)")]
    [Tooltip("IKanaInputMethodAdapter を実装したコンポーネント（未指定時は KanaRingInputMethodAdapter を自動検出・付与）。")]
    [SerializeField] private MonoBehaviour inputMethodAdapterComponent;

    [Header("Mode")]
    [Tooltip("既定OFF（通常入力モード）。ONにすると起動時に評価モードのセットアップ画面を開きます。")]
    [SerializeField] private bool startInEvaluationMode = false;

    [Header("Session Defaults")]
    [SerializeField] private string participantId = "P001";
    [SerializeField] private string presetId = KanaEvaluationPresetIds.StandardEval;
    [SerializeField] private string taskSetId = KanaTextInputTaskCatalog.DefaultBasicSetId;
    [SerializeField] private string[] methodOrder = { "circle", "sector" };
    [SerializeField] private int practiceSentenceCount = 2;
    [SerializeField] private int productionShortWordCount = 0;
    [SerializeField] private int productionSentenceCount = 2;
    [SerializeField] private int productionRandomCount = 2;
    [SerializeField] private int randomStringLength = 6;
    [SerializeField] private int shortWordBlockOffset = 0;
    [SerializeField] private int sentenceBlockOffset = 0;
    [SerializeField] private int randomBlockOffset = 0;

    [Header("Measurement & Policy")]
    [Tooltip("連続してトラッキング無効になった場合に喪失とみなす閾値（秒）。")]
    [SerializeField] private double trackingLossThresholdSec = 0.1;
    [Tooltip("本番試行の計測値表示タイミング（既定: SessionEndOnly）。")]
    [SerializeField] private KanaMetricsDisplayPolicy productionMetricsDisplay = KanaMetricsDisplayPolicy.SessionEndOnly;
    [Tooltip("試行中にアプリ中断・ポーズが発生した場合に試行を無効扱いにするか。")]
    [SerializeField] private bool invalidateOnApplicationPause = true;
    [Tooltip("毎フレーム座標の診断ログ（既定OFF）。距離集計はOFFでもメモリ上で常時実行されます。")]
    [SerializeField] private bool enableFrameCoordinateDiagnosticLog = false;

    [Header("Storage")]
    [Tooltip("Application.persistentDataPath 配下に作成する評価ログ用サブフォルダ名。")]
    [SerializeField] private string rootFolderName = "TextInputEvaluations";

    private IKanaInputMethodAdapter adapter;
    private readonly KanaTextInputEventRecorder recorder = new KanaTextInputEventRecorder();
    private readonly KanaTextInputEvaluationExporter exporter = new KanaTextInputEvaluationExporter();
    private readonly List<KanaScheduledTrial> schedule = new List<KanaScheduledTrial>();
    private readonly List<KanaTrialResult> completedTrials = new List<KanaTrialResult>();

    private KanaEvaluationState state = KanaEvaluationState.NormalInput;
    private KanaEvaluationSessionConfig activeConfig;
    private int currentTrialIndex = -1;
    private double sessionStartRealtimeSec;
    private string activeTrialId = string.Empty;
    private string activeTrialStartUtc = string.Empty;
    private string activeTrialConfigFingerprint = string.Empty;
    private bool trialInvalidatedByExternalChange;
    private string invalidationDetail = string.Empty;
    private string lastStatusMessage = string.Empty;
    private string lastErrorMessage = string.Empty;
    private bool adapterSubscribed;

    public KanaEvaluationState State => state;
    public bool IsEvaluationModeActive => state != KanaEvaluationState.NormalInput;
    public bool IsTrialRunning => state == KanaEvaluationState.TrialRunning;
    public bool IsEvaluationSessionInProgress =>
        state == KanaEvaluationState.TrialReady ||
        state == KanaEvaluationState.TrialRunning ||
        state == KanaEvaluationState.TrialFinished;
    public KanaEvaluationSessionConfig ActiveConfig => activeConfig;
    public IReadOnlyList<KanaScheduledTrial> Schedule => schedule;
    public IReadOnlyList<KanaTrialResult> CompletedTrials => completedTrials;
    public int CurrentTrialIndex => currentTrialIndex;
    public KanaScheduledTrial CurrentScheduledTrial =>
        currentTrialIndex >= 0 && currentTrialIndex < schedule.Count ? schedule[currentTrialIndex] : null;
    public KanaTrialResult LastTrialResult =>
        completedTrials.Count > 0 ? completedTrials[completedTrials.Count - 1] : null;
    public string SaveDirectory => exporter.SessionDirectory;
    public bool HasUnsavedData => exporter.HasPendingUnsavedData;
    public string LastStatusMessage => lastStatusMessage;
    public string LastErrorMessage => lastErrorMessage;
    public IKanaInputMethodAdapter Adapter => ResolveAdapter();

    public string ParticipantId
    {
        get => participantId;
        set { if (!IsTrialRunning) participantId = string.IsNullOrWhiteSpace(value) ? "P001" : value.Trim(); }
    }

    public string PresetId
    {
        get => string.IsNullOrWhiteSpace(presetId) ? KanaEvaluationPresetIds.StandardEval : presetId;
        set { if (!IsTrialRunning && !string.IsNullOrWhiteSpace(value)) presetId = value.Trim(); }
    }

    public int ProductionShortWordCount
    {
        get => productionShortWordCount;
        set { if (!IsTrialRunning) productionShortWordCount = Math.Max(0, value); }
    }

    public int ShortWordBlockOffset
    {
        get => shortWordBlockOffset;
        set { if (!IsTrialRunning) shortWordBlockOffset = Math.Max(0, value); }
    }

    public string[] MethodOrder
    {
        get => methodOrder;
        set { if (!IsTrialRunning && value != null) methodOrder = value; }
    }

    /// <summary>
    /// プリセット（quick_demo / simple_eval / standard_eval）を一括適用します。
    /// クイック実演・簡易評価ではランダム列を使用せず、基本ひらがな3〜5文字の短い単語を出題します。
    /// </summary>
    public bool ApplyPreset(string targetPresetId)
    {
        if (IsTrialRunning)
            return false;

        if (string.Equals(targetPresetId, KanaEvaluationPresetIds.QuickDemo, StringComparison.OrdinalIgnoreCase))
        {
            presetId = KanaEvaluationPresetIds.QuickDemo;
            practiceSentenceCount = 0;
            productionShortWordCount = 1;
            productionSentenceCount = 0;
            productionRandomCount = 0;
            randomStringLength = 6;
        }
        else if (string.Equals(targetPresetId, KanaEvaluationPresetIds.SimpleEval, StringComparison.OrdinalIgnoreCase))
        {
            presetId = KanaEvaluationPresetIds.SimpleEval;
            practiceSentenceCount = 0;
            productionShortWordCount = 1;
            productionSentenceCount = 1;
            productionRandomCount = 0;
            randomStringLength = 6;
        }
        else if (string.Equals(targetPresetId, KanaEvaluationPresetIds.StandardEval, StringComparison.OrdinalIgnoreCase))
        {
            presetId = KanaEvaluationPresetIds.StandardEval;
            practiceSentenceCount = 2;
            productionShortWordCount = 0;
            productionSentenceCount = 2;
            productionRandomCount = 2;
            randomStringLength = 6;
        }
        else
        {
            presetId = KanaEvaluationPresetIds.Custom;
        }

        OnStateChanged?.Invoke();
        return true;
    }

    /// <summary>
    /// 現在の選択方式数と各課題数から予定合計試行数を算出します。
    /// </summary>
    public int CalculatePlannedTotalTrials()
    {
        int methodCount = 0;
        if (methodOrder != null)
        {
            for (int i = 0; i < methodOrder.Length; i++)
            {
                if (!string.IsNullOrWhiteSpace(methodOrder[i]))
                    methodCount++;
            }
        }

        int perMethod = Math.Max(0, practiceSentenceCount)
                      + Math.Max(0, productionShortWordCount)
                      + Math.Max(0, productionSentenceCount)
                      + Math.Max(0, productionRandomCount);
        return methodCount * perMethod;
    }

    public int PracticeSentenceCount
    {
        get => practiceSentenceCount;
        set { if (!IsTrialRunning) practiceSentenceCount = Math.Max(0, value); }
    }

    public int ProductionSentenceCount
    {
        get => productionSentenceCount;
        set { if (!IsTrialRunning) productionSentenceCount = Math.Max(0, value); }
    }

    public int ProductionRandomCount
    {
        get => productionRandomCount;
        set { if (!IsTrialRunning) productionRandomCount = Math.Max(0, value); }
    }

    public int RandomStringLength
    {
        get => randomStringLength;
        set { if (!IsTrialRunning) randomStringLength = Math.Max(1, value); }
    }

    public int SentenceBlockOffset
    {
        get => sentenceBlockOffset;
        set { if (!IsTrialRunning) sentenceBlockOffset = Math.Max(0, value); }
    }

    public int RandomBlockOffset
    {
        get => randomBlockOffset;
        set { if (!IsTrialRunning) randomBlockOffset = Math.Max(0, value); }
    }

    public KanaMetricsDisplayPolicy ProductionMetricsDisplay
    {
        get => productionMetricsDisplay;
        set { if (!IsTrialRunning) productionMetricsDisplay = value; }
    }

    public event Action OnStateChanged;

    private void Awake()
    {
        ResolveAdapter();
    }

    private void Start()
    {
        if (startInEvaluationMode)
            EnterEvaluationMode();
        else
            ExitEvaluationMode();
    }

    private void OnDisable()
    {
        UnsubscribeAdapter();
    }

    private void Update()
    {
        if (state != KanaEvaluationState.TrialRunning || adapter == null)
            return;

        // 試行中に外部から設定（方式・手役割・補助パネル配置等）が変更された場合は試行を無効化する
        string currentFp = adapter.GetConfigFingerprint();
        if (!string.Equals(currentFp, activeTrialConfigFingerprint, StringComparison.Ordinal))
        {
            string prevFp = activeTrialConfigFingerprint;
            activeTrialConfigFingerprint = currentFp;
            InvalidateRunningTrial("external_config_changed", $"config changed: {prevFp} -> {currentFp}");
        }
    }

    private void OnApplicationPause(bool pauseStatus)
    {
        if (state != KanaEvaluationState.TrialRunning)
            return;

        double now = Time.realtimeSinceStartupAsDouble;
        recorder.RecordApplicationPaused(pauseStatus, now, pauseStatus ? "app_paused" : "app_resumed");

        if (pauseStatus && activeConfig != null && activeConfig.invalidate_on_application_pause)
        {
            InvalidateRunningTrial("application_paused", "Application paused during active trial");
        }
    }

    /// <summary>
    /// 外部テスト・DI用に任意のアダプタを注入します。
    /// </summary>
    public void SetAdapter(IKanaInputMethodAdapter customAdapter)
    {
        if (IsTrialRunning)
            return;

        UnsubscribeAdapter();
        adapter = customAdapter;
        if (IsEvaluationModeActive)
            SubscribeAdapter();
    }

    /// <summary>
    /// 通常入力モードから評価モード（セットアップ画面）へ移行します。
    /// </summary>
    public void EnterEvaluationMode()
    {
        ResolveAdapter();
        SubscribeAdapter();
        lastErrorMessage = string.Empty;
        lastStatusMessage = "評価モードを開始しました。条件を確認してセッションを開始してください。";
        SetState(KanaEvaluationState.SessionSetup);
    }

    /// <summary>
    /// 評価モードを終了し、通常入力モードへ戻ります（イベント購読を解除しログ出力を完全停止）。
    /// </summary>
    public void ExitEvaluationMode()
    {
        if (state == KanaEvaluationState.TrialRunning)
            AbortCurrentTrial("exited_evaluation_mode");

        UnsubscribeAdapter();
        lastErrorMessage = string.Empty;
        lastStatusMessage = string.Empty;
        SetState(KanaEvaluationState.NormalInput);
    }

    /// <summary>
    /// セッションを開始し、スケジュール・保存フォルダを初期化して第1試行の準備状態へ進みます。
    /// </summary>
    public bool StartSession(string customBaseDirectory = null)
    {
        if (IsTrialRunning)
        {
            lastErrorMessage = "試行中は新しいセッションを開始できません。";
            OnStateChanged?.Invoke();
            return false;
        }

        ResolveAdapter();
        if (adapter == null)
        {
            lastErrorMessage = "入力方式アダプタが見つかりません。";
            OnStateChanged?.Invoke();
            return false;
        }

        SubscribeAdapter();

        if (methodOrder == null || methodOrder.Length == 0)
        {
            lastErrorMessage = "使用方式を1つ以上選択してください。";
            OnStateChanged?.Invoke();
            return false;
        }

        // 研究データの保護: 手入力評価セッションにマウス文字入力を混入させない（開始時に手モードへ固定）
        if (adapter is KanaRingInputMethodAdapter ringAdapter &&
            ringAdapter.InputDeviceMode != KanaInputDeviceMode.Hand)
        {
            if (!ringAdapter.TrySetInputDeviceMode(KanaInputDeviceMode.Hand, out string deviceErr))
            {
                lastErrorMessage = string.IsNullOrEmpty(deviceErr)
                    ? "評価セッションは手入力モードでのみ開始できます。待機状態で再試行してください。"
                    : $"評価セッション開始前に手入力モードへ切り替えられませんでした: {deviceErr}";
                OnStateChanged?.Invoke();
                return false;
            }
        }

        activeConfig = new KanaEvaluationSessionConfig
        {
            participant_id = string.IsNullOrWhiteSpace(participantId) ? "P001" : participantId.Trim(),
            session_id = string.Empty,
            preset_id = PresetId,
            task_set_id = string.IsNullOrWhiteSpace(taskSetId) ? KanaTextInputTaskCatalog.DefaultBasicSetId : taskSetId.Trim(),
            method_order = (string[])methodOrder.Clone(),
            practice_sentence_count = Math.Max(0, practiceSentenceCount),
            production_short_word_count = Math.Max(0, productionShortWordCount),
            production_sentence_count = Math.Max(0, productionSentenceCount),
            production_random_count = Math.Max(0, productionRandomCount),
            random_string_length = Math.Max(1, randomStringLength),
            tracking_loss_threshold_sec = Math.Max(0.0, trackingLossThresholdSec),
            production_metrics_display = productionMetricsDisplay,
            invalidate_on_application_pause = invalidateOnApplicationPause,
            enable_frame_coordinate_diagnostic_log = enableFrameCoordinateDiagnosticLog
        };

        List<KanaScheduledTrial> built = KanaTextInputTaskCatalog.BuildSessionSchedule(
            activeConfig,
            sentenceBlockOffset,
            randomBlockOffset,
            shortWordBlockOffset);

        if (built.Count == 0)
        {
            lastErrorMessage = "試行数が0件です。練習または本番の試行数を1以上に設定してください。";
            OnStateChanged?.Invoke();
            return false;
        }

        // 全課題の使用可能文字を事前検証
        HashSet<char> supported = adapter.GetSupportedCharacters();
        for (int i = 0; i < built.Count; i++)
        {
            KanaEvaluationTaskItem task = built[i].task;
            if (!KanaTextInputTaskCatalog.ValidateTaskCharacters(task.target_text, supported, out List<char> badChars))
            {
                lastErrorMessage = $"課題 {task.task_id} に非対応文字（{new string(badChars.ToArray())}）が含まれているため開始できません。";
                OnStateChanged?.Invoke();
                return false;
            }
        }

        schedule.Clear();
        schedule.AddRange(built);
        completedTrials.Clear();
        currentTrialIndex = 0;
        sessionStartRealtimeSec = Time.realtimeSinceStartupAsDouble;

        string baseDir = !string.IsNullOrWhiteSpace(customBaseDirectory)
            ? customBaseDirectory
            : Path.Combine(Application.persistentDataPath, string.IsNullOrWhiteSpace(rootFolderName) ? "TextInputEvaluations" : rootFolderName);

        // 先頭試行の方式へ安全に切替
        string firstMethod = schedule[0].method_id;
        SwitchMethodBetweenTrials(firstMethod, "session_init");

        KanaInputMethodMetadata meta = adapter.CaptureMetadata();
        bool initOk = exporter.TryInitializeSession(
            baseDir,
            activeConfig,
            meta,
            Application.unityVersion,
            Application.version,
            Application.platform.ToString(),
            out string saveErr);

        if (!initOk)
        {
            lastErrorMessage = saveErr;
        }
        else
        {
            lastErrorMessage = string.Empty;
        }

        PrepareCurrentTrialForStart();
        lastStatusMessage = $"セッションを開始しました（全{schedule.Count}試行）。";
        SetState(KanaEvaluationState.TrialReady);
        return true;
    }

    /// <summary>
    /// 現在の課題の計測を開始します。入力欄を空にし、キーボードを操作可能にします。
    /// </summary>
    public bool StartCurrentTrial()
    {
        if (state != KanaEvaluationState.TrialReady)
            return false;

        KanaScheduledTrial scheduled = CurrentScheduledTrial;
        if (scheduled == null || scheduled.task == null || adapter == null)
            return false;

        // 開始直前にも使用可能文字を検証（非対応文字を含む課題は開始不可）
        HashSet<char> supported = adapter.GetSupportedCharacters();
        if (!KanaTextInputTaskCatalog.ValidateTaskCharacters(scheduled.task.target_text, supported, out List<char> badChars))
        {
            lastErrorMessage = $"課題 {scheduled.task.task_id} に非対応文字（{new string(badChars.ToArray())}）が含まれているため開始できません。";
            OnStateChanged?.Invoke();
            return false;
        }

        // 指定方式へ切替確認
        if (!string.Equals(adapter.MethodId, scheduled.method_id, StringComparison.OrdinalIgnoreCase))
        {
            if (!SwitchMethodBetweenTrials(scheduled.method_id, "trial_prepare"))
            {
                lastErrorMessage = $"方式 '{scheduled.method_id}' へ切り替えられませんでした。待機状態で再試行してください。";
                OnStateChanged?.Invoke();
                return false;
            }
        }

        // 試行外イベントがあれば保存
        FlushOutOfTrialEvents();

        adapter.ResetTransientStateForTrial();
        adapter.SetText(string.Empty);
        adapter.EnsureKeyboardReadyForTrial();

        activeTrialId = $"T{scheduled.trial_order:D3}_{scheduled.method_id}_{scheduled.task.task_id}";
        activeTrialStartUtc = DateTime.UtcNow.ToString("O");
        activeTrialConfigFingerprint = adapter.GetConfigFingerprint();
        trialInvalidatedByExternalChange = false;
        invalidationDetail = string.Empty;
        lastErrorMessage = string.Empty;

        double now = Time.realtimeSinceStartupAsDouble;
        recorder.BeginTrial(
            activeTrialId,
            adapter.MethodId,
            now,
            activeConfig != null ? activeConfig.tracking_loss_threshold_sec : trackingLossThresholdSec,
            activeConfig != null && activeConfig.enable_frame_coordinate_diagnostic_log);

        lastStatusMessage = scheduled.task.is_practice ? "練習試行を計測中です。" : "本番試行を計測中です。";
        SetState(KanaEvaluationState.TrialRunning);
        return true;
    }

    /// <summary>
    /// 明示的な「入力完了」操作で試行を終了し、結果を自動保存します。
    /// 正解と完全一致していなくても終了可能です。
    /// </summary>
    public bool CompleteCurrentTrial(string endReason = "user_completed")
    {
        if (state != KanaEvaluationState.TrialRunning)
            return false;

        KanaTrialOutcome outcome = trialInvalidatedByExternalChange
            ? KanaTrialOutcome.Invalidated
            : KanaTrialOutcome.Completed;

        string reason = trialInvalidatedByExternalChange && !string.IsNullOrEmpty(invalidationDetail)
            ? invalidationDetail
            : endReason;

        return FinishCurrentTrialInternal(outcome, reason);
    }

    /// <summary>
    /// 現在の試行を途中中止として終了し、完了と区別して保存します。
    /// </summary>
    public bool AbortCurrentTrial(string abortReason = "user_aborted")
    {
        if (state != KanaEvaluationState.TrialRunning)
            return false;

        return FinishCurrentTrialInternal(KanaTrialOutcome.Aborted, abortReason);
    }

    /// <summary>
    /// 次の課題へ進みます。すべての試行が終わっていればセッション終了画面へ遷移します。
    /// </summary>
    public void AdvanceToNextTrialOrFinish()
    {
        if (state != KanaEvaluationState.TrialFinished && state != KanaEvaluationState.TrialReady)
            return;

        currentTrialIndex++;
        if (currentTrialIndex >= schedule.Count)
        {
            FinishSession();
            return;
        }

        PrepareCurrentTrialForStart();
        SetState(KanaEvaluationState.TrialReady);
    }

    /// <summary>
    /// 現在のセッションを終了し、結果一覧・集計・保存先確認画面へ遷移します。
    /// </summary>
    public void FinishSession()
    {
        if (state == KanaEvaluationState.TrialRunning)
            AbortCurrentTrial("session_ended_early");

        FlushOutOfTrialEvents();
        adapter?.ResetTransientStateForTrial();
        lastStatusMessage = "セッションが完了しました。結果と保存先を確認できます。";
        SetState(KanaEvaluationState.SessionFinished);
    }

    /// <summary>
    /// 通常入力時またはセットアップ時に方式を手動切替します。
    /// 評価セッション進行中（試行準備・計測中・試行間）および入力操作中/復帰中は拒否します。
    /// </summary>
    public bool TrySwitchMethodManually(string methodId)
    {
        return TrySwitchMethodManually(methodId, out _);
    }

    /// <summary>
    /// 通常入力時またはセットアップ時に方式を手動切替し、失敗時は理由を返します（Phase 3.1.1）。
    /// 既に選択中の方式は何もせず false を返します（エラー扱いしません）。
    /// </summary>
    public bool TrySwitchMethodManually(string methodId, out string failureReason)
    {
        failureReason = string.Empty;
        if (string.IsNullOrWhiteSpace(methodId))
        {
            failureReason = "切替先の方式IDが空です。";
            return false;
        }

        if (IsEvaluationSessionInProgress)
        {
            failureReason = "評価セッション進行中（試行準備・計測中・試行間）は方式を手動変更できません。";
            lastErrorMessage = failureReason;
            OnStateChanged?.Invoke();
            return false;
        }

        ResolveAdapter();
        if (adapter == null)
        {
            failureReason = "入力方式アダプタが見つかりません。";
            lastErrorMessage = failureReason;
            OnStateChanged?.Invoke();
            return false;
        }

        if (string.Equals(adapter.MethodId, methodId, StringComparison.OrdinalIgnoreCase))
        {
            // 既に選択中の方式は何もしない
            return false;
        }

        if (!adapter.CanSwitchMethodNow)
        {
            failureReason = "入力操作中または復帰中のため方式を切り替えられません。待機状態で再試行してください。";
            lastErrorMessage = failureReason;
            OnStateChanged?.Invoke();
            return false;
        }

        bool ok = SwitchMethodBetweenTrials(methodId, "manual_switch");
        if (!ok)
        {
            failureReason = $"方式 '{methodId}' への切替に失敗しました。";
            lastErrorMessage = failureReason;
        }
        else
        {
            lastErrorMessage = string.Empty;
        }

        OnStateChanged?.Invoke();
        return ok;
    }

    /// <summary>
    /// 通常入力時に入力デバイス（Hand / Mouse）を手動切替します（Phase 3.2）。
    /// 評価セッション進行中（試行準備・計測中・試行間）および操作中・復帰中は拒否します。
    /// </summary>
    public bool TrySwitchInputDeviceManually(KanaInputDeviceMode mode, out string failureReason)
    {
        failureReason = string.Empty;
        if (IsEvaluationSessionInProgress)
        {
            failureReason = "評価セッション進行中は入力デバイスを変更できません。";
            lastErrorMessage = failureReason;
            OnStateChanged?.Invoke();
            return false;
        }

        ResolveAdapter();
        if (adapter is KanaRingInputMethodAdapter ringAdapter)
        {
            if (ringAdapter.InputDeviceMode == mode)
                return false;

            bool ok = ringAdapter.TrySetInputDeviceMode(mode, out failureReason);
            if (!ok && !string.IsNullOrEmpty(failureReason))
                lastErrorMessage = failureReason;
            else if (ok)
                lastErrorMessage = string.Empty;

            OnStateChanged?.Invoke();
            return ok;
        }

        failureReason = "入力デバイス切替に対応したアダプタが見つかりません。";
        return false;
    }

    /// <summary>
    /// 保存失敗時に未保存データを再保存します。
    /// </summary>
    public bool RetrySave()
    {
        bool ok = exporter.TryFlushPending(out string err);
        if (ok)
        {
            lastErrorMessage = string.Empty;
            lastStatusMessage = "未保存ログの再保存が完了しました。";
        }
        else
        {
            lastErrorMessage = err;
        }

        OnStateChanged?.Invoke();
        return ok;
    }

    /// <summary>
    /// 試行終了直後に計測値を画面表示すべきかを返します。
    /// 本番試行では既定で非表示（SessionEndOnly）とします。
    /// </summary>
    public bool ShouldShowMetricsAfterLastTrial()
    {
        KanaTrialResult last = LastTrialResult;
        if (last == null)
            return false;

        if (last.is_practice)
            return true;

        KanaMetricsDisplayPolicy policy = activeConfig != null
            ? activeConfig.production_metrics_display
            : productionMetricsDisplay;

        return policy == KanaMetricsDisplayPolicy.AfterEachTrial;
    }

    private void PrepareCurrentTrialForStart()
    {
        KanaScheduledTrial scheduled = CurrentScheduledTrial;
        if (scheduled == null || adapter == null)
            return;

        adapter.ResetTransientStateForTrial();
        adapter.SetText(string.Empty);

        if (!string.Equals(adapter.MethodId, scheduled.method_id, StringComparison.OrdinalIgnoreCase))
            SwitchMethodBetweenTrials(scheduled.method_id, "scheduled_method_switch");
    }

    private bool SwitchMethodBetweenTrials(string targetMethodId, string reason)
    {
        if (adapter == null || string.IsNullOrWhiteSpace(targetMethodId))
            return false;

        string oldMethod = adapter.MethodId;
        if (string.Equals(oldMethod, targetMethodId, StringComparison.OrdinalIgnoreCase))
            return true;

        if (!adapter.TrySwitchMethod(targetMethodId))
            return false;

        if (activeConfig != null && IsEvaluationModeActive)
        {
            double sessionElapsed = Math.Max(0.0, Time.realtimeSinceStartupAsDouble - sessionStartRealtimeSec);
            recorder.RecordModeChangedOutsideTrial(oldMethod, adapter.MethodId, sessionElapsed, reason);
            FlushOutOfTrialEvents();
        }

        return true;
    }

    private bool FinishCurrentTrialInternal(KanaTrialOutcome outcome, string endReason)
    {
        KanaScheduledTrial scheduled = CurrentScheduledTrial;
        if (scheduled == null || scheduled.task == null)
            return false;

        double endRealtime = Time.realtimeSinceStartupAsDouble;
        string finalText = adapter != null ? adapter.GetCurrentText() : string.Empty;
        string methodId = adapter != null ? adapter.MethodId : scheduled.method_id;

        KanaTrialMetrics metrics = recorder.FinishTrial(
            outcome,
            scheduled.task.target_text,
            finalText,
            endRealtime,
            endReason,
            out List<KanaEvaluationEventRecord> trialEvents);

        adapter?.ResetTransientStateForTrial();

        KanaTrialResult result = new KanaTrialResult
        {
            trial_id = activeTrialId,
            trial_order = scheduled.trial_order,
            preset_id = activeConfig != null ? activeConfig.preset_id : PresetId,
            method_id = methodId,
            is_practice = scheduled.task.is_practice,
            task_id = scheduled.task.task_id,
            set_id = scheduled.task.set_id,
            task_mode = scheduled.task.mode,
            task_seed = scheduled.task.seed,
            target_text = scheduled.task.target_text,
            final_text = finalText,
            outcome = outcome,
            end_reason = endReason ?? string.Empty,
            started_at_utc = activeTrialStartUtc,
            ended_at_utc = DateTime.UtcNow.ToString("O"),
            metrics = metrics
        };

        completedTrials.Add(result);

        bool saved = exporter.TrySaveTrial(result, trialEvents, out string saveErr);
        if (!saved)
        {
            lastErrorMessage = saveErr;
            Debug.LogError($"[KanaTextInputEvaluationController] {saveErr}", this);
        }
        else
        {
            lastErrorMessage = string.Empty;
        }

        lastStatusMessage = outcome == KanaTrialOutcome.Completed
            ? "試行を完了し、結果を保存しました。"
            : outcome == KanaTrialOutcome.Invalidated
                ? $"試行は無効として保存されました（理由: {endReason}）。"
                : "試行を中止し、記録を保存しました。";

        SetState(KanaEvaluationState.TrialFinished);
        return true;
    }

    private void InvalidateRunningTrial(string reason, string detail)
    {
        if (state != KanaEvaluationState.TrialRunning)
            return;

        trialInvalidatedByExternalChange = true;
        invalidationDetail = string.IsNullOrEmpty(detail) ? reason : $"{reason}: {detail}";
        recorder.RecordExternalModeChangedDuringTrial(
            CurrentScheduledTrial != null ? CurrentScheduledTrial.method_id : string.Empty,
            adapter != null ? adapter.MethodId : string.Empty,
            Time.realtimeSinceStartupAsDouble,
            invalidationDetail);

        FinishCurrentTrialInternal(KanaTrialOutcome.Invalidated, invalidationDetail);
    }

    private void FlushOutOfTrialEvents()
    {
        List<KanaEvaluationEventRecord> outEvents = recorder.DrainSessionOutOfTrialEvents();
        if (outEvents.Count > 0 && !string.IsNullOrEmpty(exporter.SessionDirectory))
        {
            if (!exporter.TryAppendEvents(outEvents, out string err))
                lastErrorMessage = err;
        }
    }

    private IKanaInputMethodAdapter ResolveAdapter()
    {
        if (adapter != null)
            return adapter;

        if (inputMethodAdapterComponent != null)
            adapter = inputMethodAdapterComponent as IKanaInputMethodAdapter;

        if (adapter == null)
        {
            KanaRingInputMethodAdapter existing = GetComponent<KanaRingInputMethodAdapter>();
            if (existing == null)
                existing = FindObjectOfType<KanaRingInputMethodAdapter>(true);
            if (existing == null)
                existing = gameObject.AddComponent<KanaRingInputMethodAdapter>();

            inputMethodAdapterComponent = existing;
            adapter = existing;
        }

        return adapter;
    }

    private void SubscribeAdapter()
    {
        if (adapterSubscribed || adapter == null)
            return;

        adapter.OnObservationEvent += HandleObservation;
        adapter.OnHandSampleObserved += HandleHandSample;
        adapter.OnExternalMethodChanged += HandleExternalMethodChanged;
        adapterSubscribed = true;
    }

    private void UnsubscribeAdapter()
    {
        if (!adapterSubscribed || adapter == null)
            return;

        adapter.OnObservationEvent -= HandleObservation;
        adapter.OnHandSampleObserved -= HandleHandSample;
        adapter.OnExternalMethodChanged -= HandleExternalMethodChanged;
        adapterSubscribed = false;
    }

    private void HandleObservation(KanaInputMethodObservation obs)
    {
        if (state != KanaEvaluationState.TrialRunning)
            return;

        recorder.RecordObservation(obs, Time.realtimeSinceStartupAsDouble);
    }

    private void HandleHandSample(KanaHandTrackingSample sample)
    {
        if (state != KanaEvaluationState.TrialRunning)
            return;

        recorder.RecordHandSample(sample);
    }

    private void HandleExternalMethodChanged(string oldMethodId, string newMethodId)
    {
        if (state == KanaEvaluationState.TrialRunning)
        {
            InvalidateRunningTrial("external_method_changed", $"{oldMethodId}->{newMethodId}");
        }
        else if (IsEvaluationModeActive && activeConfig != null)
        {
            double sessionElapsed = Math.Max(0.0, Time.realtimeSinceStartupAsDouble - sessionStartRealtimeSec);
            recorder.RecordModeChangedOutsideTrial(oldMethodId, newMethodId, sessionElapsed, "external_method_changed");
            FlushOutOfTrialEvents();
        }
    }

    private void SetState(KanaEvaluationState nextState)
    {
        state = nextState;
        OnStateChanged?.Invoke();
    }
}
