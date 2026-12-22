using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 文字入力評価モードの課題種別を表します。
/// 特定の入力方式（Circle/Sector/Dial等）に依存しません。
/// </summary>
public enum KanaEvaluationMode
{
    Practice = 0,
    Sentence = 1,
    RandomString = 2,
    ShortWord = 3
}

/// <summary>
/// 1試行の終了状態を表します。
/// </summary>
public enum KanaTrialOutcome
{
    Completed = 0,
    Aborted = 1,
    Invalidated = 2
}

/// <summary>
/// 評価計測用の構造化イベント種別です。
/// </summary>
public enum KanaInputEventType
{
    TrialStarted = 0,
    TrialCompleted = 1,
    TrialAborted = 2,
    TrialInvalidated = 3,
    RowSelected = 4,
    CandidateChanged = 5,
    CharacterCommitted = 6,
    TextEdited = 7,
    SelectionCancelled = 8,
    SelectionRejected = 9,
    TrackingLost = 10,
    TrackingRecovered = 11,
    ModeChanged = 12,
    ApplicationPaused = 13,
    MethodCustom = 14
}

/// <summary>
/// 文字列編集の種別です。
/// 訂正系（Backspace/Delete/Replace/ClearAll）と通常の文字構成系（Dakuten/SmallKana）を区別します。
/// </summary>
public enum KanaTextEditKind
{
    None = 0,
    Insert = 1,
    Backspace = 2,
    Delete = 3,
    Replace = 4,
    ClearAll = 5,
    Dakuten = 6,
    SmallKana = 7
}

/// <summary>
/// 評価計測における手の役割（入力主手・補助手）を表します。
/// 具体的な左右割当とは独立して記録できます。
/// </summary>
public enum KanaEvaluationHandRole
{
    Unknown = 0,
    InputHand = 1,
    AuxHand = 2,
    Other = 3
}

/// <summary>
/// 試行結果の表示タイミング設定です。
/// </summary>
public enum KanaMetricsDisplayPolicy
{
    /// <summary>本番ではセッション終了後のみ表示（既定）。</summary>
    SessionEndOnly = 0,
    /// <summary>各試行の終了後およびセッション終了後に表示。</summary>
    AfterEachTrial = 1
}

/// <summary>
/// 入力方式層から評価基盤へ通知される、方式非依存の観測イベントです。
/// </summary>
public struct KanaInputMethodObservation
{
    public KanaInputEventType EventType;
    public string MethodId;
    public string TargetId;
    public string Character;
    public KanaTextEditKind EditKind;
    public string BeforeText;
    public string AfterText;
    public int RemovedCharCount;
    public bool TextChanged;
    public KanaEvaluationHandRole HandRole;
    public long OperationId;
    public string Reason;
    public string Detail;
}

/// <summary>
/// トラッキング喪失検出および累積移動距離（HandTravel）算出用の手座標サンプルです。
/// 座標は既存の平滑化後の共通UI/入力ローカル座標単位です（物理的なcm/mではありません）。
/// </summary>
public struct KanaHandTrackingSample
{
    public KanaEvaluationHandRole HandRole;
    public bool IsTracked;
    public Vector2 LocalPosition;
    public double RealtimeSeconds;
}

/// <summary>
/// events.jsonl に1行ずつ保存される構造化イベントレコードです。
/// </summary>
[Serializable]
public class KanaEvaluationEventRecord
{
    public string trial_id;
    public int seq;
    public double elapsed_sec;
    public string method_id;
    public string event_type;
    public string target_id;
    public string character;
    public string edit_kind;
    public string before_text;
    public string after_text;
    public int removed_count;
    public bool text_changed;
    public string hand_role;
    public long operation_id;
    public string reason;
    public string detail;
}

/// <summary>
/// 1課題分の定義（課題ID・セットID・種別・目標文字列・seed・練習フラグ）を保持します。
/// </summary>
[Serializable]
public class KanaEvaluationTaskItem
{
    public string task_id;
    public string set_id;
    public KanaEvaluationMode mode;
    public string target_text;
    public int seed;
    public bool is_practice;

    public KanaEvaluationTaskItem()
    {
    }

    public KanaEvaluationTaskItem(
        string taskId,
        string setId,
        KanaEvaluationMode mode,
        string targetText,
        int seed,
        bool isPractice)
    {
        task_id = taskId ?? string.Empty;
        set_id = setId ?? string.Empty;
        this.mode = mode;
        target_text = targetText ?? string.Empty;
        this.seed = seed;
        is_practice = isPractice;
    }
}

/// <summary>
/// 1試行分のスケジュール項目（使用方式＋課題）です。
/// </summary>
[Serializable]
public class KanaScheduledTrial
{
    public int trial_order;
    public string method_id;
    public KanaEvaluationTaskItem task;
}

/// <summary>
/// 1試行分の計測指標（純粋計算結果）です。
/// 計算不能な指標は NaN/Infinity を出さず null として保持します。
/// </summary>
public struct KanaTrialMetrics
{
    public int TargetLength;
    public int FinalLength;
    public double TaskTimeSec;
    public double? TaskCPM;
    public double? EntryTimeSec;
    public double? EntryCPM;
    public int MSD;
    public double? CER;
    public int IF;
    public int INF;
    public int C;
    public double? TER;
    public int EditCount;
    public int IntentionalActionCount;
    public double? ActionsPerChar;
    public int TrackingLossCount;
    public double TrackingLossSec;
    public double InputHandTravel;
    public double AuxHandTravel;
}

/// <summary>
/// 評価セッションのプリセット定義です（Phase 2.12.2）。
/// 実演・簡易評価を正式評価（standard_eval）と区別して保存・集計します。
/// </summary>
public static class KanaEvaluationPresetIds
{
    public const string QuickDemo = "quick_demo";
    public const string SimpleEval = "simple_eval";
    public const string StandardEval = "standard_eval";
    public const string Custom = "custom";

    public static bool IsFormalEvaluationPreset(string presetId)
    {
        return string.Equals(presetId, StandardEval, StringComparison.OrdinalIgnoreCase);
    }

    public static string GetDisplayName(string presetId)
    {
        if (string.Equals(presetId, QuickDemo, StringComparison.OrdinalIgnoreCase))
            return "クイック実演";
        if (string.Equals(presetId, SimpleEval, StringComparison.OrdinalIgnoreCase))
            return "簡易評価";
        if (string.Equals(presetId, StandardEval, StringComparison.OrdinalIgnoreCase))
            return "標準評価";
        return "カスタム";
    }
}

/// <summary>
/// 1試行分の結果（trials.csv の1行に対応）です。
/// </summary>
[Serializable]
public class KanaTrialResult
{
    public string trial_id;
    public int trial_order;
    public string preset_id = KanaEvaluationPresetIds.StandardEval;
    public string method_id;
    public bool is_practice;
    public string task_id;
    public string set_id;
    public KanaEvaluationMode task_mode;
    public int task_seed;
    public string target_text;
    public string final_text;
    public KanaTrialOutcome outcome;
    public string end_reason;
    public string started_at_utc;
    public string ended_at_utc;
    public KanaTrialMetrics metrics;

    /// <summary>
    /// 本番集計の対象かどうか（練習・中止・無効を除外）。
    /// </summary>
    public bool IsIncludedInProductionSummary => !is_practice && outcome == KanaTrialOutcome.Completed;

    /// <summary>
    /// 正式評価（standard_eval）かつ本番完了試行かどうか。
    /// 実演（quick_demo）・簡易評価（simple_eval）との混同を防止します。
    /// </summary>
    public bool IsFormalProductionTrial =>
        IsIncludedInProductionSummary && KanaEvaluationPresetIds.IsFormalEvaluationPreset(preset_id);
}

/// <summary>
/// 入力方式ごとのメタデータ（session.json 記録用）。
/// 方式固有の寸法や閾値はディクショナリ/構造化フィールドで柔軟に記録します。
/// </summary>
[Serializable]
public class KanaInputMethodMetadata
{
    public string active_method_id;
    public string active_method_display_name;
    public string[] available_methods;
    public string input_device_mode;
    public string input_hand;
    public string aux_hand;
    public string edit_hand_role;
    public bool swap_hand_roles;
    public string edit_panel_side;
    public float main_ring_radius;
    public float row_key_diameter;
    public float sub_ring_radius;
    public float candidate_key_diameter;
    public float close_key_diameter;
    public float main_sector_inner_radius;
    public float main_sector_outer_radius;
    public float sub_sector_inner_radius;
    public float sub_sector_outer_radius;
    public float hit_test_hysteresis_margin;
    public float sub_ring_expand_delay;
    public float sub_ring_continuous_move_threshold;
    public float open_hand_debounce_seconds;
    public float summon_input_cooldown;
    public bool enable_ring_rotation;
    public bool use_live_cursor_transform;
    public string coordinate_system;
    public string sampling_method;
    // Phase 3.0 / 3.1: Dial固有設定
    public string dial_direction;
    public float dial_rotation_gain;
    public float dial_stopper_angle_deg;
    public float dial_arrival_tolerance_deg;
    public float dial_arrival_hysteresis_deg;
    public float dial_return_duration_sec;
    public float dial_center_dead_radius;
    public float dial_outer_cancel_margin;
    public float dial_max_angle_jump_deg;
    public string dial_subring_anchor_policy;
}

/// <summary>
/// 評価セッションの設定情報です。
/// </summary>
[Serializable]
public class KanaEvaluationSessionConfig
{
    public string participant_id = "P001";
    public string session_id = string.Empty;
    public string preset_id = KanaEvaluationPresetIds.StandardEval;
    public string task_set_id = "basic_hiragana_v1";
    public string[] method_order = { "circle", "sector" };
    public int practice_sentence_count = 2;
    public int production_short_word_count = 0;
    public int production_sentence_count = 2;
    public int production_random_count = 2;
    public int random_string_length = 6;
    public double tracking_loss_threshold_sec = 0.1;
    public KanaMetricsDisplayPolicy production_metrics_display = KanaMetricsDisplayPolicy.SessionEndOnly;
    public bool invalidate_on_application_pause = true;
    public bool enable_frame_coordinate_diagnostic_log = false;
}

/// <summary>
/// 評価基盤から各文字入力方式（Circle / Sector / 将来の Dial 等）を統一的に扱うためのインターフェースです。
/// </summary>
public interface IKanaInputMethodAdapter
{
    string MethodId { get; }
    string DisplayName { get; }
    IReadOnlyList<string> AvailableMethodIds { get; }
    bool CanSwitchMethodNow { get; }

    bool TrySwitchMethod(string methodId);
    HashSet<char> GetSupportedCharacters();
    string GetCurrentText();
    void SetText(string text);
    void EnsureKeyboardReadyForTrial();
    void ResetTransientStateForTrial();
    KanaInputMethodMetadata CaptureMetadata();
    string GetConfigFingerprint();

    event Action<KanaInputMethodObservation> OnObservationEvent;
    event Action<KanaHandTrackingSample> OnHandSampleObserved;
    event Action<string, string> OnExternalMethodChanged;
}
