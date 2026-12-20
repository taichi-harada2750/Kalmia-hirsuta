using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 試行中の構造化イベント記録、トラッキング喪失検出、および手移動距離（HandTravel）の
/// メモリ上集計を担当する純粋ロジッククラスです。
/// </summary>
public class KanaTextInputEventRecorder
{
    private struct HandTrackingTracker
    {
        public bool HasLastTrackedPosition;
        public Vector2 LastTrackedPosition;
        public bool HasUntrackedStart;
        public double UntrackedStartRealtime;
        public bool IsConfirmedLost;
        public double ConfirmedLostStartRealtime;
        public double TravelDistance;

        public void Reset()
        {
            HasLastTrackedPosition = false;
            LastTrackedPosition = Vector2.zero;
            HasUntrackedStart = false;
            UntrackedStartRealtime = 0.0;
            IsConfirmedLost = false;
            ConfirmedLostStartRealtime = 0.0;
            TravelDistance = 0.0;
        }
    }

    private readonly List<KanaEvaluationEventRecord> trialEvents = new List<KanaEvaluationEventRecord>(128);
    private readonly List<KanaEvaluationEventRecord> sessionOutOfTrialEvents = new List<KanaEvaluationEventRecord>(16);

    private bool isTrialActive;
    private string activeTrialId = string.Empty;
    private string activeMethodId = string.Empty;
    private double trialStartRealtimeSec;
    private double trackingLossThresholdSec = 0.1;
    private int nextSeq;
    private int outOfTrialSeq;

    private double? firstInsertElapsedSec;
    private double? lastInsertElapsedSec;
    private int insertCount;
    private int incorrectFixedChars;
    private int editCount;
    private int intentionalActionCount;
    private int trackingLossCount;
    private double trackingLossSec;
    private string lastCandidateKey;
    private bool enableFrameCoordinateDiagnosticLog;

    private HandTrackingTracker inputHandTracker;
    private HandTrackingTracker auxHandTracker;

    public bool IsTrialActive => isTrialActive;
    public string ActiveTrialId => activeTrialId;
    public IReadOnlyList<KanaEvaluationEventRecord> CurrentTrialEvents => trialEvents;

    /// <summary>
    /// 新しい試行の計測を開始します。前回の試行状態・バッファを完全にクリアします。
    /// </summary>
    public void BeginTrial(
        string trialId,
        string methodId,
        double startRealtimeSec,
        double lossThresholdSec = 0.1,
        bool enableFrameCoordLog = false)
    {
        trialEvents.Clear();
        isTrialActive = true;
        activeTrialId = trialId ?? string.Empty;
        activeMethodId = methodId ?? string.Empty;
        trialStartRealtimeSec = startRealtimeSec;
        trackingLossThresholdSec = Math.Max(0.0, lossThresholdSec);
        enableFrameCoordinateDiagnosticLog = enableFrameCoordLog;
        nextSeq = 0;

        firstInsertElapsedSec = null;
        lastInsertElapsedSec = null;
        insertCount = 0;
        incorrectFixedChars = 0;
        editCount = 0;
        intentionalActionCount = 0;
        trackingLossCount = 0;
        trackingLossSec = 0.0;
        lastCandidateKey = null;

        inputHandTracker.Reset();
        auxHandTracker.Reset();

        AppendTrialEvent(
            KanaInputEventType.TrialStarted,
            0.0,
            activeMethodId,
            targetId: string.Empty,
            character: string.Empty,
            editKind: KanaTextEditKind.None,
            beforeText: string.Empty,
            afterText: string.Empty,
            removedCount: 0,
            textChanged: false,
            handRole: KanaEvaluationHandRole.Unknown,
            operationId: 0,
            reason: "trial_started",
            detail: string.Empty);
    }

    /// <summary>
    /// 試行外で発生した入力方式切替（ModeChanged）を記録します。
    /// </summary>
    public KanaEvaluationEventRecord RecordModeChangedOutsideTrial(
        string oldMethodId,
        string newMethodId,
        double sessionElapsedSec,
        string reason = "mode_changed")
    {
        outOfTrialSeq++;
        KanaEvaluationEventRecord rec = new KanaEvaluationEventRecord
        {
            trial_id = string.Empty,
            seq = outOfTrialSeq,
            elapsed_sec = Math.Max(0.0, sessionElapsedSec),
            method_id = newMethodId ?? string.Empty,
            event_type = KanaInputEventType.ModeChanged.ToString(),
            target_id = $"{oldMethodId ?? string.Empty}->{newMethodId ?? string.Empty}",
            character = string.Empty,
            edit_kind = KanaTextEditKind.None.ToString(),
            before_text = oldMethodId ?? string.Empty,
            after_text = newMethodId ?? string.Empty,
            removed_count = 0,
            text_changed = false,
            hand_role = KanaEvaluationHandRole.Unknown.ToString(),
            operation_id = 0,
            reason = reason ?? string.Empty,
            detail = string.Empty
        };

        sessionOutOfTrialEvents.Add(rec);
        return rec;
    }

    /// <summary>
    /// 試行中に発生した入力方式からの観測イベントを記録・集計します。
    /// </summary>
    public void RecordObservation(KanaInputMethodObservation obs, double realtimeSec)
    {
        if (!isTrialActive)
            return;

        double elapsed = Math.Max(0.0, realtimeSec - trialStartRealtimeSec);
        string methodId = string.IsNullOrEmpty(obs.MethodId) ? activeMethodId : obs.MethodId;

        // CandidateChanged は候補IDが実際に変わった時点のみ記録
        if (obs.EventType == KanaInputEventType.CandidateChanged)
        {
            string candidateKey = $"{obs.TargetId ?? string.Empty}:{obs.Character ?? string.Empty}";
            if (string.Equals(lastCandidateKey, candidateKey, StringComparison.Ordinal))
                return;
            lastCandidateKey = candidateKey;
        }
        else if (obs.EventType == KanaInputEventType.CharacterCommitted ||
                 obs.EventType == KanaInputEventType.SelectionCancelled)
        {
            lastCandidateKey = null;
        }

        if (KanaTextInputMetrics.IsIntentionalInputAction(obs.EventType))
            intentionalActionCount++;

        switch (obs.EventType)
        {
            case KanaInputEventType.CharacterCommitted:
                if (obs.TextChanged)
                {
                    if (!firstInsertElapsedSec.HasValue)
                        firstInsertElapsedSec = elapsed;
                    lastInsertElapsedSec = elapsed;
                    insertCount++;
                }
                break;

            case KanaInputEventType.TextEdited:
                if (obs.TextChanged)
                {
                    editCount++;
                    if (KanaTextInputMetrics.IsCorrectionEditKind(obs.EditKind))
                    {
                        int removed = obs.RemovedCharCount;
                        if (removed <= 0 && obs.EditKind == KanaTextEditKind.Replace)
                            removed = 1;
                        incorrectFixedChars += Math.Max(0, removed);
                    }
                }
                break;
        }

        AppendTrialEvent(
            obs.EventType,
            elapsed,
            methodId,
            obs.TargetId,
            obs.Character,
            obs.EditKind,
            obs.BeforeText,
            obs.AfterText,
            obs.RemovedCharCount,
            obs.TextChanged,
            obs.HandRole,
            obs.OperationId,
            obs.Reason,
            obs.Detail);
    }

    /// <summary>
    /// 手のトラッキング状態・平滑化済みローカル座標を受け取り、
    /// トラッキング喪失イベントと役割別累積移動距離（HandTravel）を更新します。
    /// 喪失前後の座標は絶対に直線接続しません。
    /// </summary>
    public void RecordHandSample(KanaHandTrackingSample sample)
    {
        if (!isTrialActive)
            return;

        if (sample.HandRole == KanaEvaluationHandRole.InputHand)
        {
            UpdateHandTracker(ref inputHandTracker, KanaEvaluationHandRole.InputHand, sample);
        }
        else if (sample.HandRole == KanaEvaluationHandRole.AuxHand)
        {
            UpdateHandTracker(ref auxHandTracker, KanaEvaluationHandRole.AuxHand, sample);
        }
    }

    /// <summary>
    /// アプリ中断・ポーズ発生をログへ明示記録します。
    /// </summary>
    public void RecordApplicationPaused(bool paused, double realtimeSec, string detail = "")
    {
        if (!isTrialActive)
            return;

        double elapsed = Math.Max(0.0, realtimeSec - trialStartRealtimeSec);
        AppendTrialEvent(
            KanaInputEventType.ApplicationPaused,
            elapsed,
            activeMethodId,
            targetId: paused ? "paused" : "resumed",
            character: string.Empty,
            editKind: KanaTextEditKind.None,
            beforeText: string.Empty,
            afterText: string.Empty,
            removedCount: 0,
            textChanged: false,
            handRole: KanaEvaluationHandRole.Unknown,
            operationId: 0,
            reason: paused ? "application_paused" : "application_resumed",
            detail: detail ?? string.Empty);
    }

    /// <summary>
    /// 試行中に外部から方式や設定が変更されたイベントを記録します。
    /// </summary>
    public void RecordExternalModeChangedDuringTrial(string oldMethodId, string newMethodId, double realtimeSec, string detail = "")
    {
        if (!isTrialActive)
            return;

        double elapsed = Math.Max(0.0, realtimeSec - trialStartRealtimeSec);
        AppendTrialEvent(
            KanaInputEventType.ModeChanged,
            elapsed,
            newMethodId ?? activeMethodId,
            targetId: $"{oldMethodId ?? string.Empty}->{newMethodId ?? string.Empty}",
            character: string.Empty,
            editKind: KanaTextEditKind.None,
            beforeText: oldMethodId ?? string.Empty,
            afterText: newMethodId ?? string.Empty,
            removedCount: 0,
            textChanged: false,
            handRole: KanaEvaluationHandRole.Unknown,
            operationId: 0,
            reason: "external_mode_or_config_changed_during_trial",
            detail: detail ?? string.Empty);
    }

    /// <summary>
    /// 試行を終了し、最終指標と記録済みイベント列のコピーを返します。
    /// </summary>
    public KanaTrialMetrics FinishTrial(
        KanaTrialOutcome outcome,
        string targetText,
        string finalText,
        double endRealtimeSec,
        string endReason,
        out List<KanaEvaluationEventRecord> recordedEvents)
    {
        double taskTimeSec = isTrialActive ? Math.Max(0.0, endRealtimeSec - trialStartRealtimeSec) : 0.0;

        if (isTrialActive)
        {
            FinalizeActiveTrackingLoss(ref inputHandTracker, endRealtimeSec);
            FinalizeActiveTrackingLoss(ref auxHandTracker, endRealtimeSec);

            KanaInputEventType endEventType;
            switch (outcome)
            {
                case KanaTrialOutcome.Completed:
                    endEventType = KanaInputEventType.TrialCompleted;
                    break;
                case KanaTrialOutcome.Invalidated:
                    endEventType = KanaInputEventType.TrialInvalidated;
                    break;
                default:
                    endEventType = KanaInputEventType.TrialAborted;
                    break;
            }

            AppendTrialEvent(
                endEventType,
                taskTimeSec,
                activeMethodId,
                targetId: outcome.ToString(),
                character: string.Empty,
                editKind: KanaTextEditKind.None,
                beforeText: string.Empty,
                afterText: finalText ?? string.Empty,
                removedCount: 0,
                textChanged: false,
                handRole: KanaEvaluationHandRole.Unknown,
                operationId: 0,
                reason: endReason ?? string.Empty,
                detail: string.Empty);

            isTrialActive = false;
        }

        double? entryTimeSec = insertCount >= 2 && firstInsertElapsedSec.HasValue && lastInsertElapsedSec.HasValue
            ? (double?)Math.Max(0.0, lastInsertElapsedSec.Value - firstInsertElapsedSec.Value)
            : null;

        KanaTrialMetrics metrics = KanaTextInputMetrics.ComputeTrialMetrics(
            targetText,
            finalText,
            taskTimeSec,
            entryTimeSec,
            incorrectFixedChars,
            editCount,
            intentionalActionCount,
            trackingLossCount,
            trackingLossSec,
            inputHandTracker.TravelDistance,
            auxHandTracker.TravelDistance);

        recordedEvents = new List<KanaEvaluationEventRecord>(trialEvents);
        return metrics;
    }

    public List<KanaEvaluationEventRecord> DrainSessionOutOfTrialEvents()
    {
        List<KanaEvaluationEventRecord> copy = new List<KanaEvaluationEventRecord>(sessionOutOfTrialEvents);
        sessionOutOfTrialEvents.Clear();
        return copy;
    }

    private void UpdateHandTracker(
        ref HandTrackingTracker tracker,
        KanaEvaluationHandRole role,
        KanaHandTrackingSample sample)
    {
        if (!sample.IsTracked)
        {
            // 喪失が発生した時点で直前位置を破棄し、復帰後に直結されないようにする
            tracker.HasLastTrackedPosition = false;

            if (!tracker.HasUntrackedStart)
            {
                tracker.HasUntrackedStart = true;
                tracker.UntrackedStartRealtime = sample.RealtimeSeconds;
            }

            double untrackedDuration = Math.Max(0.0, sample.RealtimeSeconds - tracker.UntrackedStartRealtime);
            if (!tracker.IsConfirmedLost && untrackedDuration >= trackingLossThresholdSec)
            {
                tracker.IsConfirmedLost = true;
                tracker.ConfirmedLostStartRealtime = tracker.UntrackedStartRealtime;
                trackingLossCount++;

                double lostElapsed = Math.Max(0.0, tracker.UntrackedStartRealtime - trialStartRealtimeSec);
                AppendTrialEvent(
                    KanaInputEventType.TrackingLost,
                    lostElapsed,
                    activeMethodId,
                    targetId: role.ToString(),
                    character: string.Empty,
                    editKind: KanaTextEditKind.None,
                    beforeText: string.Empty,
                    afterText: string.Empty,
                    removedCount: 0,
                    textChanged: false,
                    handRole: role,
                    operationId: 0,
                    reason: "tracking_lost",
                    detail: $"threshold_sec={trackingLossThresholdSec.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)}");
            }
            return;
        }

        // トラッキング有効
        if (tracker.IsConfirmedLost)
        {
            double lossDur = Math.Max(0.0, sample.RealtimeSeconds - tracker.ConfirmedLostStartRealtime);
            trackingLossSec += lossDur;
            tracker.IsConfirmedLost = false;
            tracker.HasUntrackedStart = false;

            double recElapsed = Math.Max(0.0, sample.RealtimeSeconds - trialStartRealtimeSec);
            AppendTrialEvent(
                KanaInputEventType.TrackingRecovered,
                recElapsed,
                activeMethodId,
                targetId: role.ToString(),
                character: string.Empty,
                editKind: KanaTextEditKind.None,
                beforeText: string.Empty,
                afterText: string.Empty,
                removedCount: 0,
                textChanged: false,
                handRole: role,
                operationId: 0,
                reason: "tracking_recovered",
                detail: $"loss_sec={lossDur.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)}");
        }
        else if (tracker.HasUntrackedStart)
        {
            tracker.HasUntrackedStart = false;
        }

        // 連続して追跡できた座標間のみ距離を積算
        if (tracker.HasLastTrackedPosition)
        {
            float dist = Vector2.Distance(tracker.LastTrackedPosition, sample.LocalPosition);
            if (!float.IsNaN(dist) && !float.IsInfinity(dist) && dist > 0f)
                tracker.TravelDistance += dist;
        }

        tracker.LastTrackedPosition = sample.LocalPosition;
        tracker.HasLastTrackedPosition = true;

        if (enableFrameCoordinateDiagnosticLog)
        {
            double elapsed = Math.Max(0.0, sample.RealtimeSeconds - trialStartRealtimeSec);
            AppendTrialEvent(
                KanaInputEventType.MethodCustom,
                elapsed,
                activeMethodId,
                targetId: "diag_hand_pos",
                character: string.Empty,
                editKind: KanaTextEditKind.None,
                beforeText: string.Empty,
                afterText: string.Empty,
                removedCount: 0,
                textChanged: false,
                handRole: role,
                operationId: 0,
                reason: "diagnostic_frame_coord",
                detail: $"{sample.LocalPosition.x.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)},{sample.LocalPosition.y.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)}");
        }
    }

    private void FinalizeActiveTrackingLoss(ref HandTrackingTracker tracker, double endRealtimeSec)
    {
        if (tracker.IsConfirmedLost)
        {
            double lossDur = Math.Max(0.0, endRealtimeSec - tracker.ConfirmedLostStartRealtime);
            trackingLossSec += lossDur;
            tracker.IsConfirmedLost = false;
            tracker.HasUntrackedStart = false;
        }
    }

    private void AppendTrialEvent(
        KanaInputEventType eventType,
        double elapsedSec,
        string methodId,
        string targetId,
        string character,
        KanaTextEditKind editKind,
        string beforeText,
        string afterText,
        int removedCount,
        bool textChanged,
        KanaEvaluationHandRole handRole,
        long operationId,
        string reason,
        string detail)
    {
        nextSeq++;
        trialEvents.Add(new KanaEvaluationEventRecord
        {
            trial_id = activeTrialId,
            seq = nextSeq,
            elapsed_sec = elapsedSec,
            method_id = methodId ?? string.Empty,
            event_type = eventType.ToString(),
            target_id = targetId ?? string.Empty,
            character = character ?? string.Empty,
            edit_kind = editKind.ToString(),
            before_text = beforeText ?? string.Empty,
            after_text = afterText ?? string.Empty,
            removed_count = removedCount,
            text_changed = textChanged,
            hand_role = handRole.ToString(),
            operation_id = operationId,
            reason = reason ?? string.Empty,
            detail = detail ?? string.Empty
        });
    }
}
