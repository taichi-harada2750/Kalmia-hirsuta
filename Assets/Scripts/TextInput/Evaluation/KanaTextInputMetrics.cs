using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

/// <summary>
/// 文字入力評価の純粋な指標計算クラスです（Unity UI非依存・単体テスト可能）。
/// すべての文字列比較・文字数計算は Unicode NFC 正規化後のテキスト要素単位で統一します。
/// </summary>
public static class KanaTextInputMetrics
{
    /// <summary>
    /// 文字列を Unicode NFC 正規化します（null は空文字列）。
    /// </summary>
    public static string NormalizeNfc(string text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        return text.Normalize(NormalizationForm.FormC);
    }

    /// <summary>
    /// Unicode NFC 正規化後の文字（テキスト要素）配列へ分解します。
    /// </summary>
    public static List<string> SplitTextElements(string text)
    {
        List<string> elements = new List<string>();
        if (string.IsNullOrEmpty(text))
            return elements;

        string normalized = NormalizeNfc(text);
        TextElementEnumerator enumerator = StringInfo.GetTextElementEnumerator(normalized);
        while (enumerator.MoveNext())
        {
            elements.Add(enumerator.GetTextElement());
        }

        return elements;
    }

    /// <summary>
    /// Unicode NFC 正規化後の文字数（テキスト要素数）を返します。
    /// </summary>
    public static int CountTextElements(string text)
    {
        if (string.IsNullOrEmpty(text))
            return 0;

        string normalized = NormalizeNfc(text);
        int count = 0;
        TextElementEnumerator enumerator = StringInfo.GetTextElementEnumerator(normalized);
        while (enumerator.MoveNext())
            count++;

        return count;
    }

    /// <summary>
    /// Unicode NFC 正規化後のテキスト要素単位でレーベンシュタイン距離（MSD）を計算します。
    /// </summary>
    public static int ComputeLevenshteinDistance(string targetText, string actualText)
    {
        List<string> a = SplitTextElements(targetText);
        List<string> b = SplitTextElements(actualText);

        int n = a.Count;
        int m = b.Count;

        if (n == 0) return m;
        if (m == 0) return n;

        int[] prev = new int[m + 1];
        int[] curr = new int[m + 1];

        for (int j = 0; j <= m; j++)
            prev[j] = j;

        for (int i = 1; i <= n; i++)
        {
            curr[0] = i;
            for (int j = 1; j <= m; j++)
            {
                int cost = string.Equals(a[i - 1], b[j - 1], StringComparison.Ordinal) ? 0 : 1;
                int deletion = prev[j] + 1;
                int insertion = curr[j - 1] + 1;
                int substitution = prev[j - 1] + cost;
                curr[j] = Math.Min(Math.Min(deletion, insertion), substitution);
            }

            int[] tmp = prev;
            prev = curr;
            curr = tmp;
        }

        return prev[m];
    }

    /// <summary>
    /// 1試行分の計測指標を純粋計算します。
    /// 0秒、空の目標、出力0/1文字、分母0等では NaN/Infinity を出さず null を返します。
    /// </summary>
    public static KanaTrialMetrics ComputeTrialMetrics(
        string targetText,
        string finalText,
        double taskTimeSec,
        double? entryTimeSec,
        int incorrectFixedChars,
        int editCount,
        int intentionalActionCount,
        int trackingLossCount,
        double trackingLossSec,
        double inputHandTravel,
        double auxHandTravel)
    {
        int targetLen = CountTextElements(targetText);
        int finalLen = CountTextElements(finalText);
        int msd = ComputeLevenshteinDistance(targetText, finalText);

        double safeTaskTime = double.IsNaN(taskTimeSec) || double.IsInfinity(taskTimeSec) || taskTimeSec < 0.0
            ? 0.0
            : taskTimeSec;

        double? safeEntryTime = null;
        if (entryTimeSec.HasValue && !double.IsNaN(entryTimeSec.Value) && !double.IsInfinity(entryTimeSec.Value) && entryTimeSec.Value >= 0.0)
        {
            safeEntryTime = entryTimeSec.Value;
        }

        double? taskCpm = safeTaskTime > 0.0
            ? (double?)(60.0 * finalLen / safeTaskTime)
            : null;

        // EntryCPM: 60 * (FinalLength - 1) / EntryTimeSec（出力0/1文字やEntryTimeSec<=0は算出不能としてnull）
        double? entryCpm = safeEntryTime.HasValue && safeEntryTime.Value > 0.0 && finalLen > 1
            ? (double?)(60.0 * (finalLen - 1) / safeEntryTime.Value)
            : null;

        // CER: MSD / TargetLength * 100（挿入超過時は100%を超え得る）
        double? cer = targetLen > 0
            ? (double?)(msd / (double)targetLen * 100.0)
            : null;

        int safeIf = Math.Max(0, incorrectFixedChars);
        int inf = msd;
        int c = Math.Max(targetLen, finalLen) - msd;
        if (c < 0) c = 0;

        int terDenom = c + inf + safeIf;
        double? ter = terDenom > 0
            ? (double?)((inf + safeIf) / (double)terDenom * 100.0)
            : null;

        double? actionsPerChar = finalLen > 0
            ? (double?)(Math.Max(0, intentionalActionCount) / (double)finalLen)
            : null;

        return new KanaTrialMetrics
        {
            TargetLength = targetLen,
            FinalLength = finalLen,
            TaskTimeSec = safeTaskTime,
            TaskCPM = SanitizeNullable(taskCpm),
            EntryTimeSec = SanitizeNullable(safeEntryTime),
            EntryCPM = SanitizeNullable(entryCpm),
            MSD = msd,
            CER = SanitizeNullable(cer),
            IF = safeIf,
            INF = inf,
            C = c,
            TER = SanitizeNullable(ter),
            EditCount = Math.Max(0, editCount),
            IntentionalActionCount = Math.Max(0, intentionalActionCount),
            ActionsPerChar = SanitizeNullable(actionsPerChar),
            TrackingLossCount = Math.Max(0, trackingLossCount),
            TrackingLossSec = SanitizeNonNegative(trackingLossSec),
            InputHandTravel = SanitizeNonNegative(inputHandTravel),
            AuxHandTravel = SanitizeNonNegative(auxHandTravel)
        };
    }

    /// <summary>
    /// 指定されたイベントが ActionsPerChar の分子（意図的な文字入力関連操作）に加算されるかを判定します。
    /// 開始/完了/中止/候補Hover移動/トラッキング喪失/モード切替は除外します。
    /// </summary>
    public static bool IsIntentionalInputAction(KanaInputEventType eventType)
    {
        switch (eventType)
        {
            case KanaInputEventType.RowSelected:
            case KanaInputEventType.CharacterCommitted:
            case KanaInputEventType.TextEdited:
            case KanaInputEventType.SelectionCancelled:
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// 指定された編集種別が IF（訂正済み誤り）の加算対象となる削除・置換操作かを判定します。
    /// 濁点・半濁点・小文字変換など通常の文字構成操作は訂正として数えません。
    /// </summary>
    public static bool IsCorrectionEditKind(KanaTextEditKind editKind)
    {
        switch (editKind)
        {
            case KanaTextEditKind.Backspace:
            case KanaTextEditKind.Delete:
            case KanaTextEditKind.Replace:
            case KanaTextEditKind.ClearAll:
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// 保存済みイベント列（events.jsonl 相当）から最終入力文字列と基本指標を再計算します。
    /// </summary>
    public static KanaTrialMetrics RecomputeFromEvents(
        string targetText,
        IReadOnlyList<KanaEvaluationEventRecord> events,
        out string reconstructedFinalText,
        double inputHandTravel = 0.0,
        double auxHandTravel = 0.0)
    {
        reconstructedFinalText = string.Empty;
        if (events == null || events.Count == 0)
        {
            return ComputeTrialMetrics(targetText, string.Empty, 0.0, null, 0, 0, 0, 0, 0.0, inputHandTravel, auxHandTravel);
        }

        double taskTimeSec = 0.0;
        double? firstInsertTime = null;
        double? lastInsertTime = null;
        int insertCount = 0;
        int incorrectFixed = 0;
        int editCount = 0;
        int intentionalActions = 0;
        int trackingLossCount = 0;
        double trackingLossSec = 0.0;
        Dictionary<string, double> activeLossStart = new Dictionary<string, double>();

        for (int i = 0; i < events.Count; i++)
        {
            KanaEvaluationEventRecord ev = events[i];
            if (ev == null)
                continue;

            if (ev.elapsed_sec > taskTimeSec)
                taskTimeSec = ev.elapsed_sec;

            if (!Enum.TryParse(ev.event_type, out KanaInputEventType evType))
                continue;

            if (IsIntentionalInputAction(evType))
                intentionalActions++;

            switch (evType)
            {
                case KanaInputEventType.CharacterCommitted:
                    if (ev.text_changed)
                    {
                        reconstructedFinalText = ev.after_text ?? (reconstructedFinalText + (ev.character ?? string.Empty));
                        if (!firstInsertTime.HasValue)
                            firstInsertTime = ev.elapsed_sec;
                        lastInsertTime = ev.elapsed_sec;
                        insertCount++;
                    }
                    break;

                case KanaInputEventType.TextEdited:
                    if (ev.text_changed)
                    {
                        reconstructedFinalText = ev.after_text ?? reconstructedFinalText;
                        editCount++;

                        if (Enum.TryParse(ev.edit_kind, out KanaTextEditKind editKind) &&
                            IsCorrectionEditKind(editKind))
                        {
                            int removed = ev.removed_count;
                            if (removed <= 0 && editKind == KanaTextEditKind.Replace)
                                removed = 1;
                            incorrectFixed += Math.Max(0, removed);
                        }
                    }
                    break;

                case KanaInputEventType.TrackingLost:
                    trackingLossCount++;
                    activeLossStart[ev.hand_role ?? string.Empty] = ev.elapsed_sec;
                    break;

                case KanaInputEventType.TrackingRecovered:
                    {
                        string roleKey = ev.hand_role ?? string.Empty;
                        if (activeLossStart.TryGetValue(roleKey, out double lostAt))
                        {
                            trackingLossSec += Math.Max(0.0, ev.elapsed_sec - lostAt);
                            activeLossStart.Remove(roleKey);
                        }
                    }
                    break;

                case KanaInputEventType.TrialCompleted:
                case KanaInputEventType.TrialAborted:
                case KanaInputEventType.TrialInvalidated:
                    taskTimeSec = Math.Max(taskTimeSec, ev.elapsed_sec);
                    break;
            }
        }

        // 未復帰のまま終了したトラッキング喪失の経過時間を加算
        foreach (KeyValuePair<string, double> pair in activeLossStart)
        {
            trackingLossSec += Math.Max(0.0, taskTimeSec - pair.Value);
        }

        double? entryTimeSec = insertCount >= 2 && firstInsertTime.HasValue && lastInsertTime.HasValue
            ? (double?)Math.Max(0.0, lastInsertTime.Value - firstInsertTime.Value)
            : null;

        return ComputeTrialMetrics(
            targetText,
            reconstructedFinalText,
            taskTimeSec,
            entryTimeSec,
            incorrectFixed,
            editCount,
            intentionalActions,
            trackingLossCount,
            trackingLossSec,
            inputHandTravel,
            auxHandTravel);
    }

    private static double? SanitizeNullable(double? value)
    {
        if (!value.HasValue || double.IsNaN(value.Value) || double.IsInfinity(value.Value))
            return null;
        return value.Value;
    }

    private static double SanitizeNonNegative(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value) || value < 0.0)
            return 0.0;
        return value;
    }
}

/// <summary>
/// 方式別の本番試行集計結果です（練習・中止・無効を除外）。
/// </summary>
public struct KanaMethodSummaryStats
{
    public string MethodId;
    public int ProductionCompletedCount;
    public int PracticeCount;
    public int AbortedCount;
    public int InvalidatedCount;
    public double? MeanTaskCPM;
    public double? MeanEntryCPM;
    public double? MeanCER;
    public double? MeanTER;
    public double? MeanActionsPerChar;
    public double TotalTrackingLossSec;
    public double TotalInputHandTravel;
    public double TotalAuxHandTravel;

    public static List<KanaMethodSummaryStats> SummarizeByMethod(
        IReadOnlyList<KanaTrialResult> results,
        bool formalOnly = false)
    {
        List<KanaMethodSummaryStats> summaries = new List<KanaMethodSummaryStats>();
        if (results == null || results.Count == 0)
            return summaries;

        List<string> methodOrder = new List<string>();
        for (int i = 0; i < results.Count; i++)
        {
            KanaTrialResult item = results[i];
            if (item == null)
                continue;
            if (formalOnly && !KanaEvaluationPresetIds.IsFormalEvaluationPreset(item.preset_id))
                continue;

            string m = item.method_id ?? string.Empty;
            if (!methodOrder.Contains(m))
                methodOrder.Add(m);
        }

        for (int mIdx = 0; mIdx < methodOrder.Count; mIdx++)
        {
            string method = methodOrder[mIdx];
            int prodCount = 0;
            int practiceCount = 0;
            int abortedCount = 0;
            int invalidatedCount = 0;

            double sumTaskCpm = 0.0; int nTaskCpm = 0;
            double sumEntryCpm = 0.0; int nEntryCpm = 0;
            double sumCer = 0.0; int nCer = 0;
            double sumTer = 0.0; int nTer = 0;
            double sumApc = 0.0; int nApc = 0;
            double totalLossSec = 0.0;
            double totalInTravel = 0.0;
            double totalAuxTravel = 0.0;

            for (int i = 0; i < results.Count; i++)
            {
                KanaTrialResult r = results[i];
                if (r == null || !string.Equals(r.method_id, method, StringComparison.Ordinal))
                    continue;
                if (formalOnly && !KanaEvaluationPresetIds.IsFormalEvaluationPreset(r.preset_id))
                    continue;

                if (r.is_practice)
                    practiceCount++;
                else if (r.outcome == KanaTrialOutcome.Aborted)
                    abortedCount++;
                else if (r.outcome == KanaTrialOutcome.Invalidated)
                    invalidatedCount++;
                else if (r.IsIncludedInProductionSummary)
                {
                    prodCount++;
                    if (r.metrics.TaskCPM.HasValue) { sumTaskCpm += r.metrics.TaskCPM.Value; nTaskCpm++; }
                    if (r.metrics.EntryCPM.HasValue) { sumEntryCpm += r.metrics.EntryCPM.Value; nEntryCpm++; }
                    if (r.metrics.CER.HasValue) { sumCer += r.metrics.CER.Value; nCer++; }
                    if (r.metrics.TER.HasValue) { sumTer += r.metrics.TER.Value; nTer++; }
                    if (r.metrics.ActionsPerChar.HasValue) { sumApc += r.metrics.ActionsPerChar.Value; nApc++; }
                    totalLossSec += r.metrics.TrackingLossSec;
                    totalInTravel += r.metrics.InputHandTravel;
                    totalAuxTravel += r.metrics.AuxHandTravel;
                }
            }

            summaries.Add(new KanaMethodSummaryStats
            {
                MethodId = method,
                ProductionCompletedCount = prodCount,
                PracticeCount = practiceCount,
                AbortedCount = abortedCount,
                InvalidatedCount = invalidatedCount,
                MeanTaskCPM = nTaskCpm > 0 ? (double?)(sumTaskCpm / nTaskCpm) : null,
                MeanEntryCPM = nEntryCpm > 0 ? (double?)(sumEntryCpm / nEntryCpm) : null,
                MeanCER = nCer > 0 ? (double?)(sumCer / nCer) : null,
                MeanTER = nTer > 0 ? (double?)(sumTer / nTer) : null,
                MeanActionsPerChar = nApc > 0 ? (double?)(sumApc / nApc) : null,
                TotalTrackingLossSec = totalLossSec,
                TotalInputHandTravel = totalInTravel,
                TotalAuxHandTravel = totalAuxTravel
            });
        }

        return summaries;
    }
}
