using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

/// <summary>
/// 評価セッションの永続化（session.json / trials.csv / events.jsonl）を担当する純粋C#クラスです。
/// 試行終了ごとの逐次保存、上書き防止、保存失敗時の未保存バッファ保持と再保存をサポートします。
/// </summary>
public class KanaTextInputEvaluationExporter
{
    public const string SchemaVersion = "1.0.0";

    public static readonly string[] TrialsCsvColumns =
    {
        "trial_id",
        "trial_order",
        "preset_id",
        "method_id",
        "is_practice",
        "task_id",
        "set_id",
        "task_mode",
        "task_seed",
        "target_text",
        "final_text",
        "outcome",
        "target_length",
        "final_length",
        "task_time_sec",
        "task_cpm",
        "entry_time_sec",
        "entry_cpm",
        "msd",
        "cer_pct",
        "if_count",
        "inf_count",
        "c_count",
        "ter_pct",
        "edit_count",
        "intentional_action_count",
        "actions_per_char",
        "tracking_loss_count",
        "tracking_loss_sec",
        "input_hand_travel",
        "aux_hand_travel",
        "end_reason"
    };

    public static int ExpectedCsvColumnCount => TrialsCsvColumns.Length;

    private static readonly Encoding Utf8WithBom = new UTF8Encoding(true);
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

    private readonly List<KanaTrialResult> pendingTrials = new List<KanaTrialResult>();
    private readonly List<KanaEvaluationEventRecord> pendingEvents = new List<KanaEvaluationEventRecord>();
    private readonly HashSet<string> savedOrQueuedTrialIds = new HashSet<string>(StringComparer.Ordinal);

    private string sessionDirectory = string.Empty;
    private string sessionJsonPath = string.Empty;
    private string trialsCsvPath = string.Empty;
    private string eventsJsonlPath = string.Empty;
    private string pendingSessionJsonContent;
    private bool sessionInitialized;
    private bool trialsHeaderWritten;
    private string lastErrorMessage = string.Empty;

    public string SessionDirectory => sessionDirectory;
    public string SessionJsonPath => sessionJsonPath;
    public string TrialsCsvPath => trialsCsvPath;
    public string EventsJsonlPath => eventsJsonlPath;
    public bool IsSessionInitialized => sessionInitialized;
    public bool HasPendingUnsavedData =>
        !string.IsNullOrEmpty(pendingSessionJsonContent) ||
        pendingTrials.Count > 0 ||
        pendingEvents.Count > 0;
    public string LastErrorMessage => lastErrorMessage;

    /// <summary>
    /// セッション用フォルダを作成し、session.json および trials.csv のヘッダを初期化します。
    /// 既存フォルダが存在する場合は連番を付与し、過去セッションを上書きしません。
    /// </summary>
    public bool TryInitializeSession(
        string baseDirectory,
        KanaEvaluationSessionConfig config,
        KanaInputMethodMetadata metadata,
        string unityVersion,
        string appVersion,
        string platform,
        out string errorMessage)
    {
        errorMessage = string.Empty;
        lastErrorMessage = string.Empty;
        pendingTrials.Clear();
        pendingEvents.Clear();
        savedOrQueuedTrialIds.Clear();
        trialsHeaderWritten = false;
        sessionInitialized = false;

        try
        {
            if (string.IsNullOrWhiteSpace(baseDirectory))
                throw new ArgumentException("保存先ベースディレクトリが空です。", nameof(baseDirectory));

            DateTime utcNow = DateTime.UtcNow;
            DateTime localNow = DateTime.Now;
            string safeParticipant = SanitizeFileToken(config != null ? config.participant_id : "P001", "P001");
            string sessionId = config != null && !string.IsNullOrWhiteSpace(config.session_id)
                ? SanitizeFileToken(config.session_id, utcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture))
                : $"{localNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture)}_{safeParticipant}";

            if (config != null && string.IsNullOrWhiteSpace(config.session_id))
                config.session_id = sessionId;

            string candidateDir = Path.Combine(baseDirectory, sessionId);
            int suffix = 2;
            while (Directory.Exists(candidateDir))
            {
                candidateDir = Path.Combine(baseDirectory, $"{sessionId}_{suffix:D2}");
                suffix++;
            }

            sessionDirectory = candidateDir;
            sessionJsonPath = Path.Combine(sessionDirectory, "session.json");
            trialsCsvPath = Path.Combine(sessionDirectory, "trials.csv");
            eventsJsonlPath = Path.Combine(sessionDirectory, "events.jsonl");

            pendingSessionJsonContent = BuildSessionJson(
                config,
                metadata,
                sessionId,
                utcNow,
                localNow,
                unityVersion,
                appVersion,
                platform);

            Directory.CreateDirectory(sessionDirectory);
            File.WriteAllText(sessionJsonPath, pendingSessionJsonContent, Utf8NoBom);
            pendingSessionJsonContent = null;

            WriteTrialsHeaderIfNeeded();
            if (!File.Exists(eventsJsonlPath))
                File.WriteAllText(eventsJsonlPath, string.Empty, Utf8NoBom);

            sessionInitialized = true;
            return true;
        }
        catch (Exception ex)
        {
            lastErrorMessage = $"セッション保存の初期化に失敗しました: {ex.Message}";
            errorMessage = lastErrorMessage;
            return false;
        }
    }

    /// <summary>
    /// 試行外イベント（ModeChanged等）を events.jsonl へ逐次追記します。
    /// </summary>
    public bool TryAppendEvents(IReadOnlyList<KanaEvaluationEventRecord> events, out string errorMessage)
    {
        errorMessage = string.Empty;
        if (events == null || events.Count == 0)
            return true;

        for (int i = 0; i < events.Count; i++)
        {
            if (events[i] != null)
                pendingEvents.Add(events[i]);
        }

        return TryFlushPending(out errorMessage);
    }

    /// <summary>
    /// 1試行分の結果とイベントを逐次保存します。同一 trial_id の二重保存を防ぎます。
    /// 保存失敗時は未保存キューに保持し、エラーメッセージを返します。
    /// </summary>
    public bool TrySaveTrial(
        KanaTrialResult trial,
        IReadOnlyList<KanaEvaluationEventRecord> events,
        out string errorMessage)
    {
        errorMessage = string.Empty;
        if (trial == null)
        {
            errorMessage = "保存対象の試行データがnullです。";
            lastErrorMessage = errorMessage;
            return false;
        }

        string tid = trial.trial_id ?? string.Empty;
        if (!string.IsNullOrEmpty(tid) && !savedOrQueuedTrialIds.Add(tid))
        {
            // 同一 trial_id の二重保存を防止
            return TryFlushPending(out errorMessage);
        }

        pendingTrials.Add(trial);
        if (events != null)
        {
            for (int i = 0; i < events.Count; i++)
            {
                if (events[i] != null)
                    pendingEvents.Add(events[i]);
            }
        }

        return TryFlushPending(out errorMessage);
    }

    /// <summary>
    /// 未保存のセッション情報・試行行・イベント行をすべてファイルへ書き出します（再保存にも使用）。
    /// </summary>
    public bool TryFlushPending(out string errorMessage)
    {
        errorMessage = string.Empty;
        lastErrorMessage = string.Empty;

        try
        {
            if (string.IsNullOrEmpty(sessionDirectory))
                throw new InvalidOperationException("保存先セッションディレクトリが初期化されていません。");

            if (!Directory.Exists(sessionDirectory))
                Directory.CreateDirectory(sessionDirectory);

            if (!string.IsNullOrEmpty(pendingSessionJsonContent))
            {
                File.WriteAllText(sessionJsonPath, pendingSessionJsonContent, Utf8NoBom);
                pendingSessionJsonContent = null;
            }

            WriteTrialsHeaderIfNeeded();

            if (pendingTrials.Count > 0)
            {
                StringBuilder csvSb = new StringBuilder();
                for (int i = 0; i < pendingTrials.Count; i++)
                {
                    csvSb.AppendLine(FormatTrialCsvRow(pendingTrials[i]));
                }

                File.AppendAllText(trialsCsvPath, csvSb.ToString(), Utf8WithBom);
                pendingTrials.Clear();
            }

            if (pendingEvents.Count > 0)
            {
                StringBuilder jsonlSb = new StringBuilder();
                for (int i = 0; i < pendingEvents.Count; i++)
                {
                    jsonlSb.AppendLine(FormatEventJsonLine(pendingEvents[i]));
                }

                File.AppendAllText(eventsJsonlPath, jsonlSb.ToString(), Utf8NoBom);
                pendingEvents.Clear();
            }

            sessionInitialized = true;
            return true;
        }
        catch (Exception ex)
        {
            lastErrorMessage = $"ログ保存に失敗しました（再保存可能です）: {ex.Message}";
            errorMessage = lastErrorMessage;
            return false;
        }
    }

    private void WriteTrialsHeaderIfNeeded()
    {
        if (trialsHeaderWritten && File.Exists(trialsCsvPath))
            return;

        if (!File.Exists(trialsCsvPath) || new FileInfo(trialsCsvPath).Length == 0)
        {
            string headerLine = string.Join(",", TrialsCsvColumns) + Environment.NewLine;
            File.WriteAllText(trialsCsvPath, headerLine, Utf8WithBom);
        }

        trialsHeaderWritten = true;
    }

    public static string FormatTrialCsvRow(KanaTrialResult trial)
    {
        KanaTrialMetrics m = trial.metrics;
        string[] cols =
        {
            EscapeCsv(trial.trial_id),
            trial.trial_order.ToString(CultureInfo.InvariantCulture),
            EscapeCsv(trial.preset_id),
            EscapeCsv(trial.method_id),
            trial.is_practice ? "true" : "false",
            EscapeCsv(trial.task_id),
            EscapeCsv(trial.set_id),
            EscapeCsv(trial.task_mode.ToString()),
            trial.task_seed.ToString(CultureInfo.InvariantCulture),
            EscapeCsv(trial.target_text),
            EscapeCsv(trial.final_text),
            EscapeCsv(trial.outcome.ToString()),
            m.TargetLength.ToString(CultureInfo.InvariantCulture),
            m.FinalLength.ToString(CultureInfo.InvariantCulture),
            FormatDouble(m.TaskTimeSec),
            FormatNullableDouble(m.TaskCPM),
            FormatNullableDouble(m.EntryTimeSec),
            FormatNullableDouble(m.EntryCPM),
            m.MSD.ToString(CultureInfo.InvariantCulture),
            FormatNullableDouble(m.CER),
            m.IF.ToString(CultureInfo.InvariantCulture),
            m.INF.ToString(CultureInfo.InvariantCulture),
            m.C.ToString(CultureInfo.InvariantCulture),
            FormatNullableDouble(m.TER),
            m.EditCount.ToString(CultureInfo.InvariantCulture),
            m.IntentionalActionCount.ToString(CultureInfo.InvariantCulture),
            FormatNullableDouble(m.ActionsPerChar),
            m.TrackingLossCount.ToString(CultureInfo.InvariantCulture),
            FormatDouble(m.TrackingLossSec),
            FormatDouble(m.InputHandTravel),
            FormatDouble(m.AuxHandTravel),
            EscapeCsv(trial.end_reason)
        };

        return string.Join(",", cols);
    }

    public static string FormatEventJsonLine(KanaEvaluationEventRecord ev)
    {
        StringBuilder sb = new StringBuilder(256);
        sb.Append('{');
        AppendJsonString(sb, "trial_id", ev.trial_id, true);
        AppendJsonInt(sb, "seq", ev.seq, false);
        AppendJsonDouble(sb, "elapsed_sec", ev.elapsed_sec, false);
        AppendJsonString(sb, "method_id", ev.method_id, false);
        AppendJsonString(sb, "event_type", ev.event_type, false);
        AppendJsonString(sb, "target_id", ev.target_id, false);
        AppendJsonString(sb, "character", ev.character, false);
        AppendJsonString(sb, "edit_kind", ev.edit_kind, false);
        AppendJsonString(sb, "before_text", ev.before_text, false);
        AppendJsonString(sb, "after_text", ev.after_text, false);
        AppendJsonInt(sb, "removed_count", ev.removed_count, false);
        AppendJsonBool(sb, "text_changed", ev.text_changed, false);
        AppendJsonString(sb, "hand_role", ev.hand_role, false);
        AppendJsonLong(sb, "operation_id", ev.operation_id, false);
        AppendJsonString(sb, "reason", ev.reason, false);
        AppendJsonString(sb, "detail", ev.detail, false);
        sb.Append('}');
        return sb.ToString();
    }

    public static string BuildSessionJson(
        KanaEvaluationSessionConfig config,
        KanaInputMethodMetadata metadata,
        string sessionId,
        DateTime utcNow,
        DateTime localNow,
        string unityVersion,
        string appVersion,
        string platform)
    {
        config = config ?? new KanaEvaluationSessionConfig();
        metadata = metadata ?? new KanaInputMethodMetadata();

        StringBuilder sb = new StringBuilder(2048);
        sb.AppendLine("{");
        sb.AppendLine($"  \"schema_version\": \"{EscapeJson(SchemaVersion)}\",");
        sb.AppendLine($"  \"participant_id\": \"{EscapeJson(config.participant_id)}\",");
        sb.AppendLine($"  \"session_id\": \"{EscapeJson(sessionId)}\",");
        sb.AppendLine($"  \"created_at_utc\": \"{EscapeJson(utcNow.ToString("O", CultureInfo.InvariantCulture))}\",");
        sb.AppendLine($"  \"created_at_local\": \"{EscapeJson(localNow.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture))}\",");
        sb.AppendLine($"  \"build\": {{");
        sb.AppendLine($"    \"unity_version\": \"{EscapeJson(unityVersion)}\",");
        sb.AppendLine($"    \"app_version\": \"{EscapeJson(appVersion)}\",");
        sb.AppendLine($"    \"platform\": \"{EscapeJson(platform)}\"");
        sb.AppendLine("  },");
        sb.AppendLine($"  \"preset_id\": \"{EscapeJson(config.preset_id)}\",");
        sb.AppendLine($"  \"is_formal_evaluation\": {(KanaEvaluationPresetIds.IsFormalEvaluationPreset(config.preset_id) ? "true" : "false")},");
        sb.AppendLine($"  \"task_set_id\": \"{EscapeJson(config.task_set_id)}\",");
        sb.Append("  \"method_order\": [");
        if (config.method_order != null)
        {
            for (int i = 0; i < config.method_order.Length; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append($"\"{EscapeJson(config.method_order[i])}\"");
            }
        }
        sb.AppendLine("],");
        sb.AppendLine("  \"session_parameters\": {");
        sb.AppendLine($"    \"practice_sentence_count\": {config.practice_sentence_count.ToString(CultureInfo.InvariantCulture)},");
        sb.AppendLine($"    \"production_short_word_count\": {config.production_short_word_count.ToString(CultureInfo.InvariantCulture)},");
        sb.AppendLine($"    \"production_sentence_count\": {config.production_sentence_count.ToString(CultureInfo.InvariantCulture)},");
        sb.AppendLine($"    \"production_random_count\": {config.production_random_count.ToString(CultureInfo.InvariantCulture)},");
        sb.AppendLine($"    \"random_string_length\": {config.random_string_length.ToString(CultureInfo.InvariantCulture)},");
        sb.AppendLine($"    \"tracking_loss_threshold_sec\": {FormatDouble(config.tracking_loss_threshold_sec)},");
        sb.AppendLine($"    \"production_metrics_display\": \"{EscapeJson(config.production_metrics_display.ToString())}\",");
        sb.AppendLine($"    \"invalidate_on_application_pause\": {(config.invalidate_on_application_pause ? "true" : "false")},");
        sb.AppendLine($"    \"enable_frame_coordinate_diagnostic_log\": {(config.enable_frame_coordinate_diagnostic_log ? "true" : "false")}");
        sb.AppendLine("  },");
        sb.AppendLine("  \"hand_settings\": {");
        sb.AppendLine($"    \"input_device_mode\": \"{EscapeJson(string.IsNullOrEmpty(metadata.input_device_mode) ? "Hand" : metadata.input_device_mode)}\",");
        sb.AppendLine($"    \"input_hand\": \"{EscapeJson(metadata.input_hand)}\",");
        sb.AppendLine($"    \"aux_hand\": \"{EscapeJson(metadata.aux_hand)}\",");
        sb.AppendLine($"    \"edit_hand_role\": \"{EscapeJson(metadata.edit_hand_role)}\",");
        sb.AppendLine($"    \"swap_hand_roles\": {(metadata.swap_hand_roles ? "true" : "false")},");
        sb.AppendLine($"    \"edit_panel_side\": \"{EscapeJson(metadata.edit_panel_side)}\"");
        sb.AppendLine("  },");
        sb.AppendLine("  \"ring_geometry\": {");
        sb.AppendLine($"    \"main_ring_radius\": {FormatDouble(metadata.main_ring_radius)},");
        sb.AppendLine($"    \"row_key_diameter\": {FormatDouble(metadata.row_key_diameter)},");
        sb.AppendLine($"    \"sub_ring_radius\": {FormatDouble(metadata.sub_ring_radius)},");
        sb.AppendLine($"    \"candidate_key_diameter\": {FormatDouble(metadata.candidate_key_diameter)},");
        sb.AppendLine($"    \"close_key_diameter\": {FormatDouble(metadata.close_key_diameter)},");
        sb.AppendLine($"    \"main_sector_inner_radius\": {FormatDouble(metadata.main_sector_inner_radius)},");
        sb.AppendLine($"    \"main_sector_outer_radius\": {FormatDouble(metadata.main_sector_outer_radius)},");
        sb.AppendLine($"    \"sub_sector_inner_radius\": {FormatDouble(metadata.sub_sector_inner_radius)},");
        sb.AppendLine($"    \"sub_sector_outer_radius\": {FormatDouble(metadata.sub_sector_outer_radius)}");
        sb.AppendLine("  },");
        sb.AppendLine("  \"filter_and_thresholds\": {");
        sb.AppendLine($"    \"hit_test_hysteresis_margin\": {FormatDouble(metadata.hit_test_hysteresis_margin)},");
        sb.AppendLine($"    \"sub_ring_expand_delay\": {FormatDouble(metadata.sub_ring_expand_delay)},");
        sb.AppendLine($"    \"sub_ring_continuous_move_threshold\": {FormatDouble(metadata.sub_ring_continuous_move_threshold)},");
        sb.AppendLine($"    \"open_hand_debounce_seconds\": {FormatDouble(metadata.open_hand_debounce_seconds)},");
        sb.AppendLine($"    \"summon_input_cooldown\": {FormatDouble(metadata.summon_input_cooldown)},");
        sb.AppendLine($"    \"enable_ring_rotation\": {(metadata.enable_ring_rotation ? "true" : "false")},");
        sb.AppendLine($"    \"use_live_cursor_transform\": {(metadata.use_live_cursor_transform ? "true" : "false")},");
        sb.AppendLine($"    \"coordinate_system\": \"{EscapeJson(metadata.coordinate_system)}\",");
        sb.AppendLine($"    \"sampling_method\": \"{EscapeJson(metadata.sampling_method)}\"");
        sb.AppendLine("  },");
        sb.AppendLine("  \"dial_settings\": {");
        sb.AppendLine($"    \"direction\": \"{EscapeJson(metadata.dial_direction)}\",");
        sb.AppendLine($"    \"rotation_gain\": {FormatDouble(metadata.dial_rotation_gain)},");
        sb.AppendLine($"    \"stopper_angle_deg\": {FormatDouble(metadata.dial_stopper_angle_deg)},");
        sb.AppendLine($"    \"arrival_tolerance_deg\": {FormatDouble(metadata.dial_arrival_tolerance_deg)},");
        sb.AppendLine($"    \"arrival_hysteresis_deg\": {FormatDouble(metadata.dial_arrival_hysteresis_deg)},");
        sb.AppendLine($"    \"return_duration_sec\": {FormatDouble(metadata.dial_return_duration_sec)},");
        sb.AppendLine($"    \"center_dead_radius\": {FormatDouble(metadata.dial_center_dead_radius)},");
        sb.AppendLine($"    \"outer_cancel_margin\": {FormatDouble(metadata.dial_outer_cancel_margin)},");
        sb.AppendLine($"    \"max_angle_jump_deg\": {FormatDouble(metadata.dial_max_angle_jump_deg)},");
        sb.AppendLine($"    \"subring_anchor_policy\": \"{EscapeJson(metadata.dial_subring_anchor_policy)}\"");
        sb.AppendLine("  },");
        sb.AppendLine("  \"metrics_definition\": {");
        sb.AppendLine("    \"normalization\": \"Unicode NFC text elements\",");
        sb.AppendLine("    \"TaskCPM\": \"60 * FinalLength / TaskTimeSec (null if TaskTimeSec <= 0)\",");
        sb.AppendLine("    \"EntryCPM\": \"60 * (FinalLength - 1) / EntryTimeSec (reference; null if FinalLength <= 1 or EntryTimeSec <= 0)\",");
        sb.AppendLine("    \"MSD\": \"Levenshtein distance between NFC(target) and NFC(final)\",");
        sb.AppendLine("    \"CER\": \"MSD / TargetLength * 100 (may exceed 100% on excess insertions)\",");
        sb.AppendLine("    \"IF\": \"Operational estimate: count of actually deleted/replaced already-entered characters (excludes no-op deletes and dakuten/small-kana composition)\",");
        sb.AppendLine("    \"INF\": \"MSD\",");
        sb.AppendLine("    \"C\": \"max(TargetLength, FinalLength) - MSD\",");
        sb.AppendLine("    \"TER\": \"(INF + IF) / (C + INF + IF) * 100\",");
        sb.AppendLine("    \"ActionsPerChar\": \"(RowSelected + CharacterCommitted + TextEdited + SelectionCancelled) / FinalLength (excludes trial start/end and idle hover)\",");
        sb.AppendLine("    \"HandTravel\": \"Cumulative Euclidean distance in smoothed Keyboard Canvas local units (NOT physical cm/m); tracking-loss gaps are never connected\"");
        sb.AppendLine("  }");
        sb.AppendLine("}");
        return sb.ToString();
    }

    public static string EscapeCsv(string value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        bool needsQuote = value.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0;
        if (!needsQuote)
            return value;

        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    public static string EscapeJson(string value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        StringBuilder sb = new StringBuilder(value.Length + 8);
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            switch (c)
            {
                case '\\': sb.Append("\\\\"); break;
                case '"': sb.Append("\\\""); break;
                case '\b': sb.Append("\\b"); break;
                case '\f': sb.Append("\\f"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < 0x20)
                        sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    else
                        sb.Append(c);
                    break;
            }
        }
        return sb.ToString();
    }

    private static string FormatDouble(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
            return string.Empty;
        return value.ToString("0.####", CultureInfo.InvariantCulture);
    }

    private static string FormatNullableDouble(double? value)
    {
        if (!value.HasValue || double.IsNaN(value.Value) || double.IsInfinity(value.Value))
            return string.Empty;
        return value.Value.ToString("0.####", CultureInfo.InvariantCulture);
    }

    private static void AppendJsonString(StringBuilder sb, string key, string value, bool first)
    {
        if (!first) sb.Append(',');
        sb.Append('"').Append(key).Append("\":\"").Append(EscapeJson(value)).Append('"');
    }

    private static void AppendJsonInt(StringBuilder sb, string key, int value, bool first)
    {
        if (!first) sb.Append(',');
        sb.Append('"').Append(key).Append("\":").Append(value.ToString(CultureInfo.InvariantCulture));
    }

    private static void AppendJsonLong(StringBuilder sb, string key, long value, bool first)
    {
        if (!first) sb.Append(',');
        sb.Append('"').Append(key).Append("\":").Append(value.ToString(CultureInfo.InvariantCulture));
    }

    private static void AppendJsonBool(StringBuilder sb, string key, bool value, bool first)
    {
        if (!first) sb.Append(',');
        sb.Append('"').Append(key).Append("\":").Append(value ? "true" : "false");
    }

    private static void AppendJsonDouble(StringBuilder sb, string key, double value, bool first)
    {
        if (!first) sb.Append(',');
        string num = (double.IsNaN(value) || double.IsInfinity(value))
            ? "0"
            : value.ToString("0.####", CultureInfo.InvariantCulture);
        sb.Append('"').Append(key).Append("\":").Append(num);
    }

    private static string SanitizeFileToken(string raw, string fallback)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return fallback;

        char[] invalid = Path.GetInvalidFileNameChars();
        StringBuilder sb = new StringBuilder(raw.Length);
        for (int i = 0; i < raw.Length; i++)
        {
            char c = raw[i];
            if (char.IsWhiteSpace(c) || Array.IndexOf(invalid, c) >= 0)
                sb.Append('_');
            else
                sb.Append(c);
        }

        string token = sb.ToString().Trim('_');
        return string.IsNullOrEmpty(token) ? fallback : token;
    }
}
