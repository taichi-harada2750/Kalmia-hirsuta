using System;
using System.Collections.Generic;
using UnityEngine;
using KIS.Core;
using KIS.Output;

/// <summary>
/// かな文字盤の入力状態機械を表します。
/// 既存enumのシリアライズ互換を保つため、0..10 の番号は変更しません。
/// </summary>
public enum KanaInputState
{
    Hidden = 0,
    AwaitRelease = 1,
    Ready = 2,
    RowGrabbed = 3,
    FlickSelecting = 4,
    ActionGrabbed = 5,
    RingRotating = 6,
    Closing = 7,
    SubRingWaiting = 8,
    SubRingCandidateGrabbed = 9,
    SubRingCancelGrabbed = 10,
    DialDragging = 11,
    DialStopReached = 12,
    DialReturning = 13
}

public enum KanaInputDeviceMode
{
    Hand = 0,
    Mouse = 1
}

/// <summary>
/// 座標ベースHitTest、両手役割分担（文字入力担当手と回転・補助担当手）、
/// 補助キー優先＋既存リングUI同一作用機序の回転操作、
/// および連続フリック＋展開後直接選択＋外側取消を一元管理します。
/// </summary>
public class KanaRingController : MonoBehaviour
{
    [Header("KIS")]
    [SerializeField] private UnityUIOutputAdapter kisAdapter;
    [SerializeField] private KISManager kisManager;

    [Header("Input Device (Phase 3.2)")]
    [Tooltip("文字入力に使用する入力デバイス（既定: Hand = 従来の両手操作。Mouse = 物理マウス単一操作）。")]
    [SerializeField] private KanaInputDeviceMode inputDeviceMode = KanaInputDeviceMode.Hand;

    [Header("Hand Roles (Phase 2.7 / 2.10)")]
    [Tooltip("文字・サブリング・中央閉じるキーを担当する手（既定: Right）。")]
    [SerializeField] private KISHand inputHand = KISHand.Right;
    [Tooltip("メインリング回転および既定の補助・編集キーを担当する手（既定: Left）。")]
    [SerializeField] private KISHand rotationHand = KISHand.Left;
    [Tooltip("補助・編集キーを担当する役割。RotationHand（既定）で両手分担、InputHandでPhase 2.9同等の片手方式に戻せます。")]
    [SerializeField] private KanaEditHandRole editHandRole = KanaEditHandRole.RotationHand;
    [Tooltip("ONにすると文字入力担当手と回転・補助担当手を左右まとめて入れ替えます（待機・非表示時のみ反映）。")]
    [SerializeField] private bool swapHandRoles = false;
    [Tooltip("ONにするとシーン内のアクティブなPalmVisualizer Transformからライブカーソル中心を取得し、見た目と判定を完全一致させます。")]
    [SerializeField] private bool useLiveCursorTransform = true;

    [Header("Keyboard")]
    [SerializeField] private KanaKeyboardPresenter keyboardPresenter;
    [SerializeField] private TextInputController textInputController;
    [SerializeField] private KanaRingLayout ringLayout;

    [Header("Kana Table (Externalizable)")]
    [SerializeField] private KanaRowEntry[] kanaRows;

    [Header("Summon Safety")]
    [Tooltip("召喚完了フレームからの共通入力禁止時間（秒）。各手ごとに追跡中OpenHand確認後の新規Grabから操作を許可します。")]
    [SerializeField] private float summonInputCooldown = 0.5f;
    [Tooltip("Release後に次の新規Grabを受け付けるまでに必要な、追跡中の安定したOpenHand継続時間（秒）。")]
    [SerializeField] private float openHandDebounceSeconds = 0.06f;

    [Header("Coordinate HitTest Tuning (Phase 2.7)")]
    [Tooltip("前候補の領域境界でチラつきを防ぐヒステリシス余白（Canvasローカル単位）。")]
    [SerializeField] private float hitTestHysteresisMargin = 3f;
    [Tooltip("Grab開始瞬間の座標揺れで境界外へ外れた場合に直近の安定Hover候補を許容する最大秒数。")]
    [SerializeField] private float grabHoverGraceSeconds = 0.12f;

    [Header("Sub Ring & Direct/Continuous Selection (Phase 2.9)")]
    [Tooltip("行を掴んでからサブリングを展開するまでの短い猶予時間（秒）。展開前に正常Releaseした場合は中央文字を確定します。")]
    [SerializeField] private float subRingExpandDelay = 0.15f;
    [Tooltip("展開後に連続フリック操作とみなすための意図的な移動閾値（Canvasローカル単位）。")]
    [SerializeField] private float subRingContinuousMoveThreshold = 10f;
    [Tooltip("サブリング候補キーの円形HitTest境界ヒステリシス余白（Canvasローカル単位）。")]
    [SerializeField] private float subRingCandidateHysteresis = 4f;
    [Tooltip("展開中の候補外接範囲から外側取消領域が始まるまでの余白（Canvasローカル単位）。")]
    [SerializeField] private float subRingCancelOuterMargin = 18f;

    [Header("Sector HitTest Tuning (Phase 2.11 / Sector Mode Only)")]
    [Tooltip("Sectorモード時のメインリング角度境界ヒステリシス（度）。Circleモードには影響しません。")]
    [SerializeField] private float sectorMainAngleHysteresisDeg = 3f;
    [Tooltip("Sectorモード時のメインリング内外半径ヒステリシス（Canvasローカル単位）。")]
    [SerializeField] private float sectorMainRadialHysteresis = 3f;
    [Tooltip("Sectorモード時のサブリング外周角度ヒステリシス（度）。")]
    [SerializeField] private float sectorSubAngleHysteresisDeg = 5f;
    [Tooltip("Sectorモード時のサブリング内外半径ヒステリシス（Canvasローカル単位）。")]
    [SerializeField] private float sectorSubRadialHysteresis = 4f;

    [Header("Main Ring Rotation (RingScrollController_Angular Compatible)")]
    [SerializeField] private bool enableRingRotation = true;
    [SerializeField] private float rotationAngleThreshold = 1.5f;
    [SerializeField] private float rotationMultiplier = 1.2f;
    [SerializeField] private float rotationDamping = 6f;
    [Tooltip("リング中心付近での角度飛びを防ぐ最小半径（ローカル単位）。")]
    [SerializeField] private float rotationCenterDeadRadius = 12f;
    [SerializeField] private string scrollSEKey = "scroll";

    [Header("Edit Action Tuning")]
    [Tooltip("全消去キーの誤操作防止用長押し時間（秒）。")]
    [SerializeField] private float clearAllHoldDuration = 0.8f;

    [Header("Dial Mode Tuning (Phase 3.0 / 3.1)")]
    [Tooltip("手の角度変化に対するダイヤル回転倍率（1.0〜3.0倍。旧互換値=1.0、試作用推奨値=2.0）。回転中は変更不可。")]
    [Range(1.0f, 3.0f)]
    [SerializeField] private float dialRotationGain = 2.0f;
    [Tooltip("ストッパー到達とみなす許容角（度）。")]
    [SerializeField] private float dialArrivalToleranceDeg = 3f;
    [Tooltip("一度到達した後に逆戻りして到達解除となる追加ヒステリシス角（度）。")]
    [SerializeField] private float dialArrivalHysteresisDeg = 5f;
    [Tooltip("行確定または取消後にリングを基準角へ復帰させるアニメーション時間（秒）。")]
    [SerializeField] private float dialReturnDuration = 0.2f;
    [Tooltip("リング中心付近で角度計算を無視する半径（Canvasローカル単位）。")]
    [SerializeField] private float dialCenterDeadRadius = 24f;
    [Tooltip("メインリング外縁からこの距離を超えた明確な外側離脱時にダイヤル操作を取消します（Canvasローカル単位）。")]
    [SerializeField] private float dialOuterCancelMargin = 65f;
    [Tooltip("1フレームあたりの異常な角度ジャンプを無視する閾値（度）。")]
    [SerializeField] private float dialMaxAngleJumpPerFrameDeg = 90f;

    [Header("Audio (Optional)")]
    [SerializeField] private string confirmSEKey = "click";

    [Header("Diagnostics (Default OFF)")]
    [SerializeField] private bool enableDiagnosticLogs = false;
    [SerializeField] private bool showDebugGizmos = false;

    private readonly Dictionary<KanaRow, KanaRowTrigger> rowTriggerMap =
        new Dictionary<KanaRow, KanaRowTrigger>();
    private readonly Dictionary<KanaEditAction, KanaActionKeyTrigger> actionTriggerMap =
        new Dictionary<KanaEditAction, KanaActionKeyTrigger>();

    private readonly List<KanaCircleHitArea> circleHitBuffer = new List<KanaCircleHitArea>(12);
    private readonly List<KanaSectorHitArea> sectorHitBuffer = new List<KanaSectorHitArea>(12);
    private readonly List<KanaRectHitArea> rectHitBuffer = new List<KanaRectHitArea>(12);
    private readonly List<KanaCandidateHitArea> candidateHitBuffer = new List<KanaCandidateHitArea>(5);
    private readonly List<KanaSubRingSectorCandidate> subSectorCandidateBuffer = new List<KanaSubRingSectorCandidate>(4);
    private readonly Dictionary<KISHand, Transform> liveCursorCache = new Dictionary<KISHand, Transform>();
    private readonly List<Func<KISHand, Vector3, bool>> externalGrabBlockers = new List<Func<KISHand, Vector3, bool>>(2);

    private KanaInputState state = KanaInputState.Hidden;
    private KISHand effectiveInputHand = KISHand.Right;
    private KISHand effectiveRotationHand = KISHand.Left;
    private KISHand effectiveEditHand = KISHand.Left;
    private KanaEditHandRole appliedEditHandRole = KanaEditHandRole.RotationHand;

    private KanaSummonGuard inputHandGuard;
    private KanaSummonGuard rotationHandGuard;
    private KanaInputOperationGate inputOperationGate;
    private KanaInputOperationGate rotationOperationGate;
    private KanaRingRotationLogic rotationLogic;

    // 手別の独立Hover状態（役割を越えた再利用を防止）
    private KanaHitTarget inputHoverTarget = KanaHitTarget.None;
    private KanaHitTarget lastStableInputHover = KanaHitTarget.None;
    private float lastStableInputHoverTime = -10f;

    private KanaHitTarget editHoverTarget = KanaHitTarget.None;
    private KanaHitTarget lastStableEditHover = KanaHitTarget.None;
    private float lastStableEditHoverTime = -10f;

    private KanaSubRingHitResult currentSubRingHit = KanaSubRingHitResult.None;
    private KanaSubRingHitResult lastStableSubRingCandidate = KanaSubRingHitResult.None;
    private float lastStableSubRingCandidateTime = -10f;

    private long globalNextOperationId;
    private long activeOperationId;
    private KISHand? activeOperationOwnerHand;
    private Vector2 grabStartLocalPosition;
    private Vector2 flickOriginLocalPosition;
    private Vector2 subRingExpandHandLocalPosition;
    private bool hasIntentionalFlickMove;
    private Vector2 lastTrackedInputHandLocal;
    private Vector2 lastTrackedRotationHandLocal;
    private float grabStartTime;
    private KanaRow? selectedRow;
    private KanaRowEntry activeRowEntry;
    private KanaFlickDirection selectedDirection = KanaFlickDirection.Center;
    private string selectedCharacter;
    private KanaEditAction? activeAction;
    private bool subscribed;
    private string lastObservedCandidateId;

    // Phase 3.0: 黒電話型ダイヤル実行状態
    private KanaDialDragSession dialSession;
    private double dialDragStartRealtime;
    private float dialReturnStartAngleZ;
    private float dialReturnTargetAngleZ;
    private float dialReturnElapsed;
    private bool dialReturnOpenSubRing;

    /// <summary>
    /// 評価基盤向けの観測イベント（未購読時は一切発火・確保しません）。
    /// 入力の成否には影響を与えません。
    /// </summary>
    public event Action<KanaInputMethodObservation> OnObservationEvent;

    /// <summary>
    /// 評価基盤向けのトラッキング・移動距離計測サンプル（未購読時は発火しません）。
    /// </summary>
    public event Action<KanaHandTrackingSample> OnHandSampleObserved;

    public KanaInputState State => state;
    public KanaInputDeviceMode InputDeviceMode => inputDeviceMode;
    public bool IsMouseInputMode => inputDeviceMode == KanaInputDeviceMode.Mouse;
    public KanaFlickDirection SelectedDirection => selectedDirection;
    public string SelectedCharacter => selectedCharacter;
    public KISHand EffectiveInputHand => effectiveInputHand;
    public KISHand EffectiveRotationHand => effectiveRotationHand;
    public KISHand EffectiveEditHand => effectiveEditHand;
    public KanaEditHandRole EditHandRole => appliedEditHandRole;
    public bool SwapHandRoles => swapHandRoles;
    public bool EnableRingRotation => enableRingRotation;
    public bool UseLiveCursorTransform => useLiveCursorTransform;
    public float HitTestHysteresisMargin => hitTestHysteresisMargin;
    public float SubRingExpandDelay => subRingExpandDelay;
    public float SubRingContinuousMoveThreshold => subRingContinuousMoveThreshold;
    public float OpenHandDebounceSeconds => openHandDebounceSeconds;
    public float SummonInputCooldown => summonInputCooldown;
    public KanaRingLayout RingLayout => ringLayout;
    public KanaKeyboardPresenter KeyboardPresenter => keyboardPresenter;
    public TextInputController TextInput => textInputController;
    public KISHand? ActiveOperationOwnerHand => activeOperationOwnerHand;
    public KanaHitTarget CurrentHoverTarget => inputHoverTarget;
    public KanaHitTarget CurrentEditHoverTarget => editHoverTarget;
    public KanaSubRingHitResult CurrentSubRingHit => currentSubRingHit;
    public float SubRingCandidateHysteresis => subRingCandidateHysteresis;
    public float SubRingCancelOuterMargin => subRingCancelOuterMargin;
    public float DialRotationGain => Mathf.Clamp(dialRotationGain, 1.0f, 3.0f);
    public float DialArrivalToleranceDeg => dialArrivalToleranceDeg;
    public float DialArrivalHysteresisDeg => dialArrivalHysteresisDeg;
    public float DialReturnDuration => dialReturnDuration;
    public float DialCenterDeadRadius => dialCenterDeadRadius;
    public float DialOuterCancelMargin => dialOuterCancelMargin;
    public float DialMaxAngleJumpPerFrameDeg => dialMaxAngleJumpPerFrameDeg;
    public bool IsDialMode => ringLayout != null && ringLayout.IsDialMode;

    /// <summary>
    /// 試行開始前・試行間のモード切替が安全に行える待機状態かを返します。
    /// </summary>
    public bool IsIdleForModeSwitch()
    {
        return CanChangeHandRolesNow();
    }

    /// <summary>
    /// ダイヤル回転倍率（1.0〜3.0倍）を設定します。回転中・入力途中・復帰中は変更を拒否します（Phase 3.1）。
    /// </summary>
    public bool SetDialRotationGain(float gain)
    {
        if (!IsIdleForModeSwitch())
            return false;

        dialRotationGain = Mathf.Clamp(gain, 1.0f, 3.0f);
        return true;
    }

    /// <summary>
    /// 評価UI等の前面オーバーレイがKIS入力を占有する間、背後の文字選択・リング回転を抑止するためのブロッカーを登録します。
    /// 未登録時（通常入力時）は一切影響しません。
    /// </summary>
    public void RegisterExternalGrabBlocker(Func<KISHand, Vector3, bool> blocker)
    {
        if (blocker != null && !externalGrabBlockers.Contains(blocker))
            externalGrabBlockers.Add(blocker);
    }

    public void UnregisterExternalGrabBlocker(Func<KISHand, Vector3, bool> blocker)
    {
        if (blocker != null)
            externalGrabBlockers.Remove(blocker);
    }

    private bool IsBlockedByExternalUI(KISHand hand, Vector3 worldPosition)
    {
        for (int i = 0; i < externalGrabBlockers.Count; i++)
        {
            Func<KISHand, Vector3, bool> blocker = externalGrabBlockers[i];
            if (blocker != null && blocker(hand, worldPosition))
                return true;
        }
        return false;
    }

    /// <summary>
    /// 評価試行の開始・終了時に一時的な選択状態やサブリングを安全に待機状態へ戻します。
    /// </summary>
    public void ResetTransientStateForEvaluation()
    {
        if (!IsKeyboardVisible())
        {
            ResetToHiddenState();
            return;
        }

        rotationLogic.StopImmediately();
        dialSession.Reset();
        dialReturnOpenSubRing = false;
        if (IsDialMode)
        {
            rotationLogic.Reset(0f);
            ringLayout?.ApplyRowRingRotation(0f);
            ringLayout?.SetDialStopperVisualState(false, false);
        }
        inputOperationGate.CancelOperation();
        rotationOperationGate.CancelOperation();
        ClearAllHoverTargets();
        TransitionToReady();
    }

    public KanaRowEntry[] GetRowEntries()
    {
        EnsureDefaultRows();
        return kanaRows;
    }

    public void SetTargetTextInputController(TextInputController target)
    {
        if (target != null)
            textInputController = target;
    }

    public void SetActiveSessionHand(KISHand hand)
    {
        LogDiag($"Summon hand noted: {hand} (input={effectiveInputHand}, rot={effectiveRotationHand}, edit={effectiveEditHand})");
    }

    public bool SetSwapHandRoles(bool swap)
    {
        if (!CanChangeHandRolesNow())
            return false;

        swapHandRoles = swap;
        SyncHandRoles();
        return true;
    }

    public bool SetEditHandRole(KanaEditHandRole role)
    {
        if (!CanChangeHandRolesNow())
            return false;

        editHandRole = role;
        SyncHandRoles();
        return true;
    }

    /// <summary>
    /// 入力デバイス（Hand / Mouse）をランタイムで安全に切り替えます（Phase 3.2）。
    /// 既存入力文・方式・Dial倍率・手役割設定を維持し、操作中・復帰中・サブリング待機中は拒否します。
    /// 切替時に旧Grabが漏れないようホバー・ゲート・ガードを安全に再アームします。
    /// </summary>
    public bool TrySetInputDeviceMode(KanaInputDeviceMode mode, out string failureReason)
    {
        failureReason = string.Empty;
        if (inputDeviceMode == mode)
            return false;

        if (!IsIdleForModeSwitch())
        {
            failureReason = "入力操作中・復帰中・サブリング待機中は入力デバイスを切り替えられません。";
            return false;
        }

        inputDeviceMode = mode;
        rotationLogic.StopImmediately();
        inputOperationGate.CancelOperation();
        rotationOperationGate.CancelOperation();
        ClearAllHoverTargets();

        if (IsKeyboardVisible())
        {
            inputHandGuard.RequireOpenHandAfterTrackingLoss();
            rotationHandGuard.RequireOpenHandAfterTrackingLoss();
        }

        SyncHandRoles();
        RefreshRowKeyVisuals();
        RefreshActionKeyVisuals();
        LogDiag($"InputDeviceMode switched to {inputDeviceMode} (effectiveInput={effectiveInputHand}, effectiveRot={effectiveRotationHand})");
        return true;
    }

    public bool TrySetInputDeviceMode(KanaInputDeviceMode mode)
    {
        return TrySetInputDeviceMode(mode, out _);
    }

    private bool CanChangeHandRolesNow()
    {
        if (state == KanaInputState.Hidden || state == KanaInputState.AwaitRelease)
            return true;

        if (state == KanaInputState.Ready && !activeOperationOwnerHand.HasValue)
            return !inputOperationGate.IsActive && !rotationOperationGate.IsActive;

        return false;
    }

    private void SyncHandRoles()
    {
        KISHand nextInput;
        KISHand nextRotation;
        KISHand nextEdit;

        if (inputDeviceMode == KanaInputDeviceMode.Mouse)
        {
            // マウスモード: KISHand.Mouseが文字入力・編集・Dial回転を単一担当（自由リング回転は無効）
            nextInput = KISHand.Mouse;
            nextRotation = KISHand.Mouse;
            nextEdit = KISHand.Mouse;
        }
        else
        {
            nextInput = swapHandRoles ? rotationHand : inputHand;
            nextRotation = swapHandRoles ? inputHand : rotationHand;
            nextEdit = editHandRole == KanaEditHandRole.RotationHand ? nextRotation : nextInput;
        }

        bool changed = nextInput != effectiveInputHand ||
                       nextRotation != effectiveRotationHand ||
                       nextEdit != effectiveEditHand ||
                       appliedEditHandRole != editHandRole;

        effectiveInputHand = nextInput;
        effectiveRotationHand = nextRotation;
        effectiveEditHand = nextEdit;
        appliedEditHandRole = editHandRole;

        if (changed)
        {
            ClearAllHoverTargets();
            RefreshRowKeyVisuals();
            RefreshActionKeyVisuals();
            LogDiag($"Hand roles synced: device={inputDeviceMode}, input={effectiveInputHand}, rot={effectiveRotationHand}, edit={effectiveEditHand} (mode={appliedEditHandRole})");
        }
    }

    private bool IsRotationAvailable()
    {
        // Dialモード時は入力手のみがダイヤル回転を担当し、補助手の自由回転を無効化して競合を防ぐ
        if (IsDialMode)
            return false;
        return enableRingRotation && effectiveRotationHand != effectiveInputHand;
    }

    private bool IsEditAssignedToRotationHand()
    {
        return effectiveEditHand == effectiveRotationHand && effectiveRotationHand != effectiveInputHand;
    }

    private bool IsSubRingOpenState()
    {
        return state == KanaInputState.FlickSelecting ||
               state == KanaInputState.SubRingWaiting ||
               state == KanaInputState.SubRingCandidateGrabbed ||
               state == KanaInputState.SubRingCancelGrabbed;
    }

    private void Awake()
    {
        EnsureDefaultRows();
        SyncHandRoles();
        ResolveReferences();
        EnsureLayoutAndMappings();
        ResetToHiddenState();
    }

    private void OnEnable()
    {
        EnsureDefaultRows();
        SyncHandRoles();
        ResolveReferences();
        EnsureLayoutAndMappings();
        RefreshLiveCursorCache();
        Subscribe();

        if (IsKeyboardVisible())
            EnterShownState();
        else
            ResetToHiddenState();
    }

    private void OnDisable()
    {
        Unsubscribe();
        ResetToHiddenState();
    }

    private void OnDestroy()
    {
        Unsubscribe();
    }

    private void Update()
    {
        if (!IsKeyboardVisible())
        {
            if (state != KanaInputState.Hidden)
                ResetToHiddenState();
            return;
        }

        if (CanChangeHandRolesNow())
            SyncHandRoles();

        bool wasInputUnlocked = inputHandGuard.IsUnlocked;
        bool wasRotUnlocked = rotationHandGuard.IsUnlocked;

        PollHandGuardAndGate(effectiveInputHand, ref inputHandGuard, ref inputOperationGate);
        if (effectiveRotationHand != effectiveInputHand)
            PollHandGuardAndGate(effectiveRotationHand, ref rotationHandGuard, ref rotationOperationGate);

        if ((!wasInputUnlocked && inputHandGuard.IsUnlocked) ||
            (!wasRotUnlocked && rotationHandGuard.IsUnlocked))
        {
            RefreshRowKeyVisuals();
            RefreshActionKeyVisuals();
        }

        if (state == KanaInputState.AwaitRelease &&
            (inputHandGuard.IsUnlocked || (effectiveRotationHand != effectiveInputHand && rotationHandGuard.IsUnlocked)))
        {
            LogDiag($"AwaitRelease -> Ready (inputUnlocked={inputHandGuard.IsUnlocked}, rotUnlocked={rotationHandGuard.IsUnlocked})");
            TransitionToReady();
        }

        if (state == KanaInputState.DialReturning)
        {
            UpdateDialReturnAnimation();
        }
        else if (state == KanaInputState.RowGrabbed)
        {
            if (Time.time - grabStartTime >= Mathf.Max(0f, subRingExpandDelay))
            {
                ExpandSubRingForSelectedRow();
            }
        }
        else if (state == KanaInputState.ActionGrabbed && activeAction == KanaEditAction.ClearAll)
        {
            UpdateClearAllHold();
        }
        else if (IsRotationAvailable() && state == KanaInputState.Ready && rotationLogic.HasInertia)
        {
            if (rotationLogic.UpdateInertia(Time.deltaTime, rotationDamping) && ringLayout != null)
            {
                ringLayout.ApplyRowRingRotation(rotationLogic.CurrentAngleDeg);
            }
        }
    }

    public void SetRowHover(KanaRow row, KISHand hand, bool isHovering) { }
    public void SetActionHover(KanaEditAction action, KISHand hand, bool isHovering) { }

    private void HandleKeyboardShown()
    {
        SyncHandRoles();
        EnsureLayoutAndMappings();
        RefreshLiveCursorCache();
        EnterShownState();
    }

    private void HandleKeyboardHidden()
    {
        ResetToHiddenState();
    }

    private void HandleGrab(HandData data)
    {
        if (!IsKeyboardVisible())
            return;

        if (IsBlockedByExternalUI(data.hand, data.position))
        {
            LogDiag($"Grab suppressed by external evaluation UI (hand={data.hand})");
            return;
        }

        // 1. 回転・補助担当手のGrab（補助キー優先、非該当なら既存リング回転）
        if (effectiveRotationHand != effectiveInputHand && data.hand == effectiveRotationHand)
        {
            HandleRotationOrAuxHandGrab(data);
            return;
        }

        // 2. 文字入力担当手のGrab
        if (data.hand == effectiveInputHand)
        {
            HandleInputHandGrab(data);
            return;
        }

        LogDiag($"Grab ignored: unrelated hand={data.hand} (input={effectiveInputHand}, rot={effectiveRotationHand})");
    }

    private void HandleRotationOrAuxHandGrab(HandData data)
    {
        if (!rotationHandGuard.CanAcceptNewGrab(Time.time, data.isTracked))
        {
            LogDiag($"Aux/Rot Grab ignored: guard locked (hand={data.hand}, tracked={data.isTracked})");
            return;
        }

        // 文字選択・サブリング待機・他操作の進行中は一切割り込まない（単一操作排他）
        if (state != KanaInputState.Ready || activeOperationOwnerHand.HasValue)
        {
            LogDiag($"Aux/Rot Grab ignored: busy in state={state}, owner={activeOperationOwnerHand}");
            return;
        }

        Vector3 cursorWorld = ResolvePointerWorldPosition(effectiveRotationHand, data.position);
        Vector2 handLocal = ConvertHandWorldToKeyboardLocal(cursorWorld);
        lastTrackedRotationHandLocal = handLocal;

        // 優先順位1：補助キー（RotationHand担当モード時）
        // ※enableRingRotationがOFFでも補助操作は有効
        if (IsEditAssignedToRotationHand())
        {
            KanaHitTarget editTarget = EvaluateEditOnlyHitTest(handLocal, editHoverTarget);
            if (!editTarget.IsValid && lastStableEditHover.IsValid &&
                Time.time - lastStableEditHoverTime <= Mathf.Max(0f, grabHoverGraceSeconds))
            {
                editTarget = lastStableEditHover;
                LogDiag($"Aux Grab used grace edit hover target={editTarget}");
            }

            if (editTarget.Kind == KanaHitTargetKind.Action && editTarget.Action != KanaEditAction.Close)
            {
                if (!rotationOperationGate.TryBeginOperation(data.isTracked, ref globalNextOperationId, out long opId))
                {
                    EmitSelectionRejected(KanaEvaluationHandRole.AuxHand, 0, editTarget.Action.ToString(), "aux_gate_rejected");
                    LogDiag($"Aux Grab rejected by rotationOperationGate (stableOpenHand={rotationOperationGate.HasStableOpenHand})");
                    return;
                }

                // 慣性中なら回転を停止し、補助キーをロック（二重開始しない）
                rotationLogic.StopImmediately();
                activeOperationId = opId;
                activeOperationOwnerHand = effectiveRotationHand;
                activeAction = editTarget.Action;
                grabStartTime = Time.time;
                state = KanaInputState.ActionGrabbed;

                ClearAllHoverTargets();
                RefreshRowKeyVisuals();
                RefreshActionKeyVisuals();
                LogDiag($"Op#{opId} Aux ActionGrabbed: action={editTarget.Action}, owner={effectiveRotationHand}, dist={editTarget.DistanceToCenter:F1}");
                return;
            }
        }

        // 優先順位2：補助キー外なら従来のメインリング回転（行キー上でも回転優先）
        if (!IsRotationAvailable())
            return;

        if (!rotationOperationGate.TryBeginOperation(data.isTracked, ref globalNextOperationId, out long rotOpId))
        {
            LogDiag($"Rotation Grab rejected by rotationOperationGate (stableOpenHand={rotationOperationGate.HasStableOpenHand})");
            return;
        }

        activeOperationId = rotOpId;
        activeOperationOwnerHand = effectiveRotationHand;
        rotationLogic.BeginDrag(handLocal);
        state = KanaInputState.RingRotating;
        ClearAllHoverTargets();
        SetActionKeysInteractable(false);
        PlaySE(scrollSEKey);
        LogDiag($"Op#{rotOpId} RingRotating started by owner={effectiveRotationHand} at local={handLocal} (angle={rotationLogic.CurrentAngleDeg:F1})");
    }

    private void HandleInputHandGrab(HandData data)
    {
        if (!inputHandGuard.CanAcceptNewGrab(Time.time, data.isTracked))
        {
            LogDiag($"Input Grab ignored: guard locked (tracked={data.isTracked}, state={state})");
            return;
        }

        // Phase 2.9: サブリング待機中の新規Grab（直接候補選択 or 外側取消）
        if (state == KanaInputState.SubRingWaiting)
        {
            HandleSubRingWaitingGrab(data);
            return;
        }

        if (state != KanaInputState.Ready || activeOperationOwnerHand.HasValue)
        {
            LogDiag($"Input Grab ignored: state={state}, owner={activeOperationOwnerHand}");
            return;
        }

        // 慣性回転中に文字担当手がGrabした場合は、まず回転を停止し、誤確定防止のため新規Grabを待つ
        if (rotationLogic.HasInertia)
        {
            rotationLogic.StopImmediately();
            inputHandGuard.RequireOpenHandAfterTrackingLoss();
            inputOperationGate.CancelOperation();
            ClearInputHoverTarget();
            RefreshRowKeyVisuals();
            RefreshActionKeyVisuals();
            EmitSelectionRejected(KanaEvaluationHandRole.InputHand, 0, string.Empty, "halted_ring_inertia");
            LogDiag("Input Grab halted ring inertia; requiring open hand before next input");
            return;
        }

        Vector3 cursorWorld = ResolvePointerWorldPosition(effectiveInputHand, data.position);
        Vector2 handLocal = ConvertHandWorldToKeyboardLocal(cursorWorld);
        lastTrackedInputHandLocal = handLocal;

        KanaHitTarget target = EvaluateInputHandHitTest(handLocal, inputHoverTarget);
        if (!target.IsValid && lastStableInputHover.IsValid &&
            Time.time - lastStableInputHoverTime <= Mathf.Max(0f, grabHoverGraceSeconds))
        {
            target = lastStableInputHover;
            LogDiag($"Input Grab used grace hover target={target}");
        }

        if (!target.IsValid)
        {
            LogDiag($"Input Grab ignored: outside input-hand key areas (local={handLocal})");
            return;
        }

        if (target.Kind == KanaHitTargetKind.Row &&
            KanaTable.TryFindRow(kanaRows, target.Row, out KanaRowEntry entry))
        {
            if (!inputOperationGate.TryBeginOperation(data.isTracked, ref globalNextOperationId, out long opId))
            {
                EmitSelectionRejected(KanaEvaluationHandRole.InputHand, 0, target.Row.ToString(), "row_gate_rejected");
                LogDiag($"Input Grab rejected by inputOperationGate (stableOpenHand={inputOperationGate.HasStableOpenHand})");
                return;
            }

            rotationLogic.StopImmediately();
            activeOperationId = opId;
            activeOperationOwnerHand = effectiveInputHand;
            selectedRow = target.Row;
            activeRowEntry = entry;
            selectedDirection = KanaFlickDirection.Center;
            selectedCharacter = entry.GetCharacter(KanaFlickDirection.Center);
            grabStartLocalPosition = ConvertHandWorldToSubRingParentLocal(cursorWorld);
            flickOriginLocalPosition = grabStartLocalPosition;
            grabStartTime = Time.time;

            ClearAllHoverTargets();
            SetActionKeysInteractable(false);

            if (IsDialMode)
            {
                BeginDialDrag(target.Row, handLocal, opId);
                return;
            }

            state = KanaInputState.RowGrabbed;
            RefreshRowKeyVisuals();
            RefreshActionKeyVisuals();
            EmitRowSelected(target.Row, opId);
            LogDiag($"Op#{opId} RowGrabbed: row={target.Row}, owner={effectiveInputHand}, dist={target.DistanceToCenter:F1}");
            return;
        }

        if (target.Kind == KanaHitTargetKind.Action)
        {
            if (!inputOperationGate.TryBeginOperation(data.isTracked, ref globalNextOperationId, out long opId))
            {
                EmitSelectionRejected(KanaEvaluationHandRole.InputHand, 0, target.Action.ToString(), "action_gate_rejected");
                LogDiag($"Action Grab rejected by inputOperationGate (stableOpenHand={inputOperationGate.HasStableOpenHand})");
                return;
            }

            rotationLogic.StopImmediately();
            activeOperationId = opId;
            activeOperationOwnerHand = effectiveInputHand;
            activeAction = target.Action;
            grabStartTime = Time.time;
            state = KanaInputState.ActionGrabbed;

            ClearAllHoverTargets();
            RefreshRowKeyVisuals();
            RefreshActionKeyVisuals();
            LogDiag($"Op#{opId} Input ActionGrabbed: action={target.Action}, owner={effectiveInputHand}, dist={target.DistanceToCenter:F1}");
        }
    }

    private void HandleSubRingWaitingGrab(HandData data)
    {
        if (!inputOperationGate.TryBeginOperation(data.isTracked, ref globalNextOperationId, out long opId))
        {
            LogDiag($"SubRingWaiting Grab rejected by inputOperationGate (stableOpenHand={inputOperationGate.HasStableOpenHand})");
            return;
        }

        Vector3 cursorWorld = ResolvePointerWorldPosition(effectiveInputHand, data.position);
        Vector2 subLocal = ConvertHandWorldToSubRingParentLocal(cursorWorld);

        KanaSubRingHitResult hit = EvaluateSubRingHitTest(
            subLocal,
            currentSubRingHit.IsCandidate,
            currentSubRingHit.Direction);

        if (hit.Kind == KanaSubRingHitKind.None && lastStableSubRingCandidate.IsCandidate &&
            Time.time - lastStableSubRingCandidateTime <= Mathf.Max(0f, grabHoverGraceSeconds))
        {
            hit = lastStableSubRingCandidate;
            LogDiag($"Op#{opId} SubRingWaiting Grab used grace candidate={hit.Direction}('{hit.Character}')");
        }

        if (hit.IsCandidate)
        {
            activeOperationId = opId;
            activeOperationOwnerHand = effectiveInputHand;
            currentSubRingHit = hit;
            selectedDirection = hit.Direction;
            selectedCharacter = hit.Character;
            state = KanaInputState.SubRingCandidateGrabbed;
            NotifyCandidateChangedIfNeeded(hit.Direction, hit.Character, opId, "subring_direct_grab");
            RefreshCandidateSelectionFeedback();
            LogDiag($"Op#{opId} SubRingCandidateGrabbed: dir={hit.Direction}, char='{hit.Character}', owner={effectiveInputHand}");
            return;
        }

        if (hit.IsCancelOutside && !IsPointInsideProtectedExternalArea(subLocal))
        {
            activeOperationId = opId;
            activeOperationOwnerHand = effectiveInputHand;
            currentSubRingHit = hit;
            selectedCharacter = null;
            state = KanaInputState.SubRingCancelGrabbed;
            RefreshCandidateSelectionFeedback();
            LogDiag($"Op#{opId} SubRingCancelGrabbed at subLocal={subLocal}, owner={effectiveInputHand}");
            return;
        }

        inputOperationGate.CancelOperation();
        EmitSelectionRejected(KanaEvaluationHandRole.InputHand, opId, selectedRow.HasValue ? selectedRow.Value.ToString() : string.Empty, "subring_grab_gap_or_unassigned");
        LogDiag($"Op#{opId} SubRingWaiting Grab ignored (gap/unassigned/protected area at subLocal={subLocal})");
    }

    private void HandleRelease(HandData data)
    {
        if (!IsKeyboardVisible())
        {
            ResetToHiddenState();
            return;
        }

        bool isRotHand = effectiveRotationHand != effectiveInputHand && data.hand == effectiveRotationHand;
        bool isInHand = data.hand == effectiveInputHand;
        if (!isRotHand && !isInHand)
            return;

        // 該当手のガード・ゲート状態を先に更新
        if (isRotHand)
        {
            if (!data.isTracked)
            {
                rotationHandGuard.RequireOpenHandAfterTrackingLoss();
                rotationOperationGate.CancelOperation();
                ClearEditHoverTarget();
                if (activeOperationOwnerHand.HasValue && activeOperationOwnerHand.Value == effectiveRotationHand)
                {
                    EmitSelectionCancelled(KanaEvaluationHandRole.AuxHand, activeOperationId, activeAction.HasValue ? activeAction.Value.ToString() : string.Empty, "aux_release_untracked");
                    LogDiag($"Op#{activeOperationId} Aux/Rot Release cancelled: untracked (state={state})");
                    rotationLogic.StopImmediately();
                    TransitionToReady();
                }
                return;
            }

            rotationHandGuard.UpdateHandState(Time.time, true, false);
            rotationOperationGate.UpdateHandState(Time.time, true, false, openHandDebounceSeconds);
        }
        else
        {
            if (!data.isTracked)
            {
                inputHandGuard.RequireOpenHandAfterTrackingLoss();
                inputOperationGate.CancelOperation();
                ClearInputHoverTarget();
                if (activeOperationOwnerHand.HasValue && activeOperationOwnerHand.Value == effectiveInputHand)
                {
                    EmitSelectionCancelled(KanaEvaluationHandRole.InputHand, activeOperationId, selectedRow.HasValue ? selectedRow.Value.ToString() : string.Empty, "input_release_untracked");
                    LogDiag($"Op#{activeOperationId} Input Release cancelled: untracked (state={state})");
                    if (state == KanaInputState.DialDragging || state == KanaInputState.DialStopReached)
                        BeginDialReturn(openSubRingAfterReturn: false);
                    else
                        CancelInputOperation();
                }
                return;
            }

            inputHandGuard.UpdateHandState(Time.time, true, false);
            inputOperationGate.UpdateHandState(Time.time, true, false, openHandDebounceSeconds);
        }

        // 所有手と異なる手のReleaseは進行中の操作を一切確定・取消しない
        if (!activeOperationOwnerHand.HasValue || activeOperationOwnerHand.Value != data.hand)
        {
            LogDiag($"Release ignored: hand={data.hand} is not owner={activeOperationOwnerHand} (state={state})");
            return;
        }

        long opId = activeOperationId;
        switch (state)
        {
            case KanaInputState.RingRotating:
                rotationOperationGate.TryConsumeForCommit(opId, data.isTracked);
                rotationLogic.EndDrag();
                LogDiag($"Op#{opId} RingRotating ended (owner={data.hand}, vel={rotationLogic.AngularVelocity:F1})");
                TransitionToReady();
                break;

            case KanaInputState.DialDragging:
                {
                    string rowId = selectedRow.HasValue ? selectedRow.Value.ToString() : string.Empty;
                    CancelOwnerGate(data.hand);
                    EmitSelectionCancelled(KanaEvaluationHandRole.InputHand, opId, rowId, "dial_released_before_stop");
                    LogDiag($"Op#{opId} Dial cancelled (released before stopper, rot={dialSession.CurrentRotationDeg:F1}/{dialSession.RequiredRotationDeg:F1})");
                    BeginDialReturn(openSubRingAfterReturn: false);
                }
                break;

            case KanaInputState.DialStopReached:
                {
                    KanaRow? confirmedRow = selectedRow;
                    string rowId = confirmedRow.HasValue ? confirmedRow.Value.ToString() : string.Empty;
                    if (TryConsumeOwnerGate(data.hand, opId, data.isTracked) && confirmedRow.HasValue)
                    {
                        double dragSec = Math.Max(0.0, Time.realtimeSinceStartupAsDouble - dialDragStartRealtime);
                        string detail = string.Format(
                            System.Globalization.CultureInfo.InvariantCulture,
                            "required_deg={0:F2};dial_actual_deg={1:F2};dial_peak_deg={2:F2};hand_actual_deg={3:F2};hand_peak_deg={4:F2};gain={5:F2};drag_sec={6:F4}",
                            dialSession.RequiredRotationDeg,
                            dialSession.CurrentRotationDeg,
                            dialSession.PeakRotationDeg,
                            dialSession.CurrentHandRotationDeg,
                            dialSession.PeakHandRotationDeg,
                            dialSession.RotationGain,
                            dragSec);
                        EmitRowSelected(confirmedRow.Value, opId, detail);
                        PlaySE(confirmSEKey);
                        LogDiag($"Op#{opId} Dial row confirmed: row={confirmedRow.Value}, {detail}");
                        // 同じReleaseで文字は確定せず、基準角復帰後にサブリングを展開する
                        BeginDialReturn(openSubRingAfterReturn: true);
                    }
                    else
                    {
                        EmitSelectionRejected(KanaEvaluationHandRole.InputHand, opId, rowId, "dial_row_commit_gate_failed");
                        BeginDialReturn(openSubRingAfterReturn: false);
                    }
                }
                break;

            case KanaInputState.RowGrabbed:
                {
                    string centerChar = activeRowEntry.GetCharacter(KanaFlickDirection.Center);
                    string rowTargetId = selectedRow.HasValue ? selectedRow.Value.ToString() : string.Empty;
                    if (TryConsumeOwnerGate(data.hand, opId, data.isTracked))
                    {
                        TransitionToReady();
                        CommitCharacter(centerChar, opId, "quick_tap", rowTargetId);
                    }
                    else
                    {
                        EmitSelectionRejected(KanaEvaluationHandRole.InputHand, opId, rowTargetId, "row_commit_gate_failed");
                        TransitionToReady();
                    }
                }
                break;

            case KanaInputState.FlickSelecting:
                HandleFlickSelectingRelease(data.hand, opId, data.isTracked);
                break;

            case KanaInputState.SubRingCandidateGrabbed:
                {
                    string lockedChar = selectedCharacter;
                    KanaFlickDirection lockedDir = selectedDirection;
                    string candTargetId = FormatCandidateTargetId(selectedRow, lockedDir);
                    if (TryConsumeOwnerGate(data.hand, opId, data.isTracked))
                    {
                        TransitionToReady();
                        CommitCharacter(lockedChar, opId, $"direct_{lockedDir}", candTargetId);
                    }
                    else
                    {
                        EmitSelectionRejected(KanaEvaluationHandRole.InputHand, opId, candTargetId, "direct_commit_gate_failed");
                        TransitionToReady();
                    }
                }
                break;

            case KanaInputState.SubRingCancelGrabbed:
                {
                    string cancelTargetId = selectedRow.HasValue ? selectedRow.Value.ToString() : string.Empty;
                    if (TryConsumeOwnerGate(data.hand, opId, data.isTracked))
                    {
                        EmitSelectionCancelled(KanaEvaluationHandRole.InputHand, opId, cancelTargetId, "outside_grab_release");
                        LogDiag($"Op#{opId} SubRing cancelled via outside Grab->Release (owner={data.hand})");
                    }
                    TransitionToReady();
                }
                break;

            case KanaInputState.ActionGrabbed:
                {
                    KanaEditAction? actionToRun = activeAction;
                    KanaEvaluationHandRole actionRole = ResolveHandRole(data.hand);
                    if (actionToRun.HasValue && actionToRun.Value != KanaEditAction.ClearAll)
                    {
                        if (TryConsumeOwnerGate(data.hand, opId, data.isTracked))
                        {
                            TransitionToReady();
                            LogDiag($"Op#{opId} Execute edit action: {actionToRun.Value} (owner={data.hand})");
                            ExecuteEditAction(actionToRun.Value, actionRole, opId);
                        }
                        else
                        {
                            EmitSelectionRejected(actionRole, opId, actionToRun.Value.ToString(), "action_commit_gate_failed");
                            TransitionToReady();
                        }
                    }
                    else
                    {
                        if (actionToRun.HasValue && actionToRun.Value == KanaEditAction.ClearAll)
                            EmitSelectionRejected(actionRole, opId, KanaEditAction.ClearAll.ToString(), "clear_all_hold_aborted");
                        CancelOwnerGate(data.hand);
                        if (state != KanaInputState.Hidden && state != KanaInputState.Closing)
                            TransitionToReady();
                    }
                }
                break;
        }
    }

    private void HandleFlickSelectingRelease(KISHand ownerHand, long opId, bool isTracked)
    {
        if (!hasIntentionalFlickMove)
        {
            CancelOwnerGate(ownerHand);
            LogDiag($"Op#{opId} SubRing kept open for direct selection (released without intentional move)");
            TransitionToSubRingWaiting();
            return;
        }

        if (currentSubRingHit.IsCandidate)
        {
            string commitChar = currentSubRingHit.Character;
            KanaFlickDirection commitDir = currentSubRingHit.Direction;
            string candTargetId = FormatCandidateTargetId(selectedRow, commitDir);
            if (TryConsumeOwnerGate(ownerHand, opId, isTracked))
            {
                TransitionToReady();
                CommitCharacter(commitChar, opId, $"continuous_{commitDir}", candTargetId);
            }
            else
            {
                EmitSelectionRejected(KanaEvaluationHandRole.InputHand, opId, candTargetId, "continuous_commit_gate_failed");
                TransitionToReady();
            }
            return;
        }

        if (currentSubRingHit.IsCancelOutside)
        {
            string cancelTargetId = selectedRow.HasValue ? selectedRow.Value.ToString() : string.Empty;
            CancelOwnerGate(ownerHand);
            EmitSelectionCancelled(KanaEvaluationHandRole.InputHand, opId, cancelTargetId, "continuous_outside");
            LogDiag($"Op#{opId} Continuous flick cancelled in outside area");
            TransitionToReady();
            return;
        }

        CancelOwnerGate(ownerHand);
        LogDiag($"Op#{opId} Continuous flick released on gap/unassigned; staying in SubRingWaiting");
        TransitionToSubRingWaiting();
    }

    private void HandleHandStateUpdated(KISHandState handState)
    {
        if (!IsKeyboardVisible())
            return;

        // 1. 回転・補助担当手の状態更新（独立管理）
        if (effectiveRotationHand != effectiveInputHand && handState.hand == effectiveRotationHand)
        {
            if (!handState.isTracked)
            {
                EmitHandSample(KanaEvaluationHandRole.AuxHand, false, Vector2.zero);
                rotationHandGuard.RequireOpenHandAfterTrackingLoss();
                rotationOperationGate.CancelOperation();
                ClearEditHoverTarget();
                if (activeOperationOwnerHand.HasValue && activeOperationOwnerHand.Value == effectiveRotationHand)
                {
                    EmitSelectionCancelled(KanaEvaluationHandRole.AuxHand, activeOperationId, activeAction.HasValue ? activeAction.Value.ToString() : string.Empty, "aux_tracking_lost");
                    rotationLogic.StopImmediately();
                    LogDiag($"Op#{activeOperationId} Aux/Rot hand tracking lost during state={state}; cancelling");
                    TransitionToReady();
                }
                else
                {
                    RefreshActionKeyVisuals();
                }
                return;
            }

            rotationHandGuard.UpdateHandState(Time.time, true, handState.isGrabbing);
            rotationOperationGate.UpdateHandState(Time.time, true, handState.isGrabbing, openHandDebounceSeconds);

            Vector3 rotCursorWorld = ResolvePointerWorldPosition(effectiveRotationHand, handState.position);
            Vector2 rotLocal = ConvertHandWorldToKeyboardLocal(rotCursorWorld);
            lastTrackedRotationHandLocal = rotLocal;
            EmitHandSample(KanaEvaluationHandRole.AuxHand, true, rotLocal);

            if (state == KanaInputState.RingRotating && handState.isGrabbing &&
                activeOperationOwnerHand.HasValue && activeOperationOwnerHand.Value == effectiveRotationHand)
            {
                if (rotationLogic.UpdateDrag(
                        rotLocal,
                        Vector2.zero,
                        Time.deltaTime,
                        rotationAngleThreshold,
                        rotationMultiplier,
                        rotationCenterDeadRadius) && ringLayout != null)
                {
                    ringLayout.ApplyRowRingRotation(rotationLogic.CurrentAngleDeg);
                }
            }
            else if ((state == KanaInputState.Ready || state == KanaInputState.AwaitRelease) && IsEditAssignedToRotationHand())
            {
                if (!handState.isGrabbing)
                {
                    KanaHitTarget nextEditHover = EvaluateEditOnlyHitTest(rotLocal, editHoverTarget);
                    UpdateEditHoverTarget(nextEditHover);
                }
                else
                {
                    ClearEditHoverTarget();
                }
            }
            return;
        }

        // 2. 文字入力担当手の状態更新（独立管理）
        if (handState.hand != effectiveInputHand)
            return;

        if (!handState.isTracked)
        {
            EmitHandSample(KanaEvaluationHandRole.InputHand, false, Vector2.zero);
            inputHandGuard.RequireOpenHandAfterTrackingLoss();
            inputOperationGate.CancelOperation();
            ClearInputHoverTarget();
            if ((activeOperationOwnerHand.HasValue && activeOperationOwnerHand.Value == effectiveInputHand) ||
                IsSubRingOpenState())
            {
                EmitSelectionCancelled(KanaEvaluationHandRole.InputHand, activeOperationId, selectedRow.HasValue ? selectedRow.Value.ToString() : string.Empty, "input_tracking_lost");
                LogDiag($"Op#{activeOperationId} Input hand tracking lost during state={state}; cancelling");
                if (state == KanaInputState.DialDragging || state == KanaInputState.DialStopReached)
                    BeginDialReturn(openSubRingAfterReturn: false);
                else
                    CancelInputOperation();
            }
            else
            {
                RefreshRowKeyVisuals();
                RefreshActionKeyVisuals();
            }
            return;
        }

        inputHandGuard.UpdateHandState(Time.time, true, handState.isGrabbing);
        inputOperationGate.UpdateHandState(Time.time, true, handState.isGrabbing, openHandDebounceSeconds);

        Vector3 inputCursorWorld = ResolvePointerWorldPosition(effectiveInputHand, handState.position);
        Vector2 inputLocal = ConvertHandWorldToKeyboardLocal(inputCursorWorld);
        lastTrackedInputHandLocal = inputLocal;
        EmitHandSample(KanaEvaluationHandRole.InputHand, true, inputLocal);

        if (state == KanaInputState.Ready || state == KanaInputState.AwaitRelease)
        {
            if (!handState.isGrabbing)
            {
                KanaHitTarget nextHover = EvaluateInputHandHitTest(inputLocal, inputHoverTarget);
                UpdateInputHoverTarget(nextHover);
            }
            else
            {
                ClearInputHoverTarget();
            }
        }
        else if ((state == KanaInputState.DialDragging || state == KanaInputState.DialStopReached) && handState.isGrabbing)
        {
            UpdateDialDrag(inputLocal);
        }
        else if (state == KanaInputState.FlickSelecting && handState.isGrabbing)
        {
            Vector2 subLocal = ConvertHandWorldToSubRingParentLocal(inputCursorWorld);
            UpdateContinuousFlickSelection(subLocal);
        }
        else if (state == KanaInputState.SubRingWaiting && !handState.isGrabbing)
        {
            Vector2 subLocal = ConvertHandWorldToSubRingParentLocal(inputCursorWorld);
            UpdateSubRingWaitingHover(subLocal);
        }
    }

    private bool TryConsumeOwnerGate(KISHand ownerHand, long opId, bool isTracked)
    {
        if (effectiveRotationHand != effectiveInputHand && ownerHand == effectiveRotationHand)
            return rotationOperationGate.TryConsumeForCommit(opId, isTracked);

        return inputOperationGate.TryConsumeForCommit(opId, isTracked);
    }

    private void CancelOwnerGate(KISHand ownerHand)
    {
        if (effectiveRotationHand != effectiveInputHand && ownerHand == effectiveRotationHand)
            rotationOperationGate.CancelOperation();
        else
            inputOperationGate.CancelOperation();
    }

    private void PollHandGuardAndGate(KISHand hand, ref KanaSummonGuard guard, ref KanaInputOperationGate gate)
    {
        if (kisManager == null)
            return;

        if (kisManager.TryGetHandState(hand, out KISHandState handState))
        {
            if (!guard.IsUnlocked)
                guard.UpdateHandState(Time.time, handState.isTracked, handState.isGrabbing);

            gate.UpdateHandState(Time.time, handState.isTracked, handState.isGrabbing, openHandDebounceSeconds);
        }
    }

    private void EnterShownState()
    {
        ClearRuntimeSelections();
        ClearAllHoverTargets();
        rotationLogic.StopImmediately();
        SetSubRingVisible(false);

        inputHandGuard.Begin(Time.time, summonInputCooldown);
        rotationHandGuard.Begin(Time.time, summonInputCooldown);
        inputOperationGate.Reset();
        rotationOperationGate.Reset();
        state = KanaInputState.AwaitRelease;
        SetActionKeysInteractable(false);

        RefreshRowKeyVisuals();
        RefreshActionKeyVisuals();
        LogDiag($"Keyboard shown: input={effectiveInputHand}, rot={effectiveRotationHand}, edit={effectiveEditHand}, cooldown={summonInputCooldown:F2}s");
    }

    private void TransitionToReady()
    {
        SetSubRingVisible(false);
        ClearRuntimeSelections();
        state = KanaInputState.Ready;
        SetActionKeysInteractable(true);
        // 現在の回転角を保持したまま全10行の正立と通常表示を同期する
        if (ringLayout != null)
            ringLayout.ApplyRowRingRotation(rotationLogic.CurrentAngleDeg);
        RefreshRowKeyVisuals();
        RefreshActionKeyVisuals();
    }

    private void TransitionToSubRingWaiting()
    {
        activeOperationId = 0;
        activeOperationOwnerHand = null;
        hasIntentionalFlickMove = false;
        currentSubRingHit = KanaSubRingHitResult.None;
        lastStableSubRingCandidate = KanaSubRingHitResult.None;
        lastStableSubRingCandidateTime = -10f;
        selectedCharacter = null;

        state = KanaInputState.SubRingWaiting;
        SetSubRingVisible(true);
        SetActionKeysInteractable(false);
        if (ringLayout != null)
            ringLayout.ApplyRowRingRotation(rotationLogic.CurrentAngleDeg);
        RefreshRowKeyVisuals();
        RefreshCandidateSelectionFeedback();
    }

    private void CancelInputOperation()
    {
        SetSubRingVisible(false);
        ClearRuntimeSelections();
        ClearAllHoverTargets();

        if (!IsKeyboardVisible())
        {
            state = KanaInputState.Hidden;
            return;
        }

        state = KanaInputState.Ready;
        SetActionKeysInteractable(true);
        RefreshRowKeyVisuals();
        RefreshActionKeyVisuals();
    }

    private void ResetToHiddenState()
    {
        SetSubRingVisible(false);
        ClearRuntimeSelections();
        ClearAllHoverTargets();
        dialSession.Reset();
        dialReturnOpenSubRing = false;
        rotationLogic.Reset(0f);
        if (ringLayout != null)
        {
            ringLayout.ApplyRowRingRotation(0f);
            ringLayout.SetDialStopperVisualState(false, false);
        }

        inputHandGuard.Reset();
        rotationHandGuard.Reset();
        inputOperationGate.Reset();
        rotationOperationGate.Reset();
        state = KanaInputState.Hidden;

        foreach (KanaRowTrigger trigger in rowTriggerMap.Values)
            trigger?.ClearHoverState();
        foreach (KanaActionKeyTrigger trigger in actionTriggerMap.Values)
            trigger?.ClearHoverState();
    }

    private void ClearRuntimeSelections()
    {
        activeOperationId = 0;
        activeOperationOwnerHand = null;
        selectedRow = null;
        activeAction = null;
        selectedDirection = KanaFlickDirection.Center;
        selectedCharacter = null;
        currentSubRingHit = KanaSubRingHitResult.None;
        lastStableSubRingCandidate = KanaSubRingHitResult.None;
        lastStableSubRingCandidateTime = -10f;
        grabStartLocalPosition = Vector2.zero;
        flickOriginLocalPosition = Vector2.zero;
        subRingExpandHandLocalPosition = Vector2.zero;
        hasIntentionalFlickMove = false;
        grabStartTime = 0f;
        lastObservedCandidateId = null;
        ClearCandidateSelectionFeedback();
    }

    private void UpdateInputHoverTarget(KanaHitTarget nextTarget)
    {
        bool changed = !inputHoverTarget.SameTarget(nextTarget);
        inputHoverTarget = nextTarget;

        if (nextTarget.IsValid)
        {
            lastStableInputHover = nextTarget;
            lastStableInputHoverTime = Time.time;
        }

        if (changed)
        {
            RefreshRowKeyVisuals();
            RefreshActionKeyVisuals();
        }
    }

    private void UpdateEditHoverTarget(KanaHitTarget nextTarget)
    {
        bool changed = !editHoverTarget.SameTarget(nextTarget);
        editHoverTarget = nextTarget;

        if (nextTarget.IsValid)
        {
            lastStableEditHover = nextTarget;
            lastStableEditHoverTime = Time.time;
        }

        if (changed)
        {
            RefreshActionKeyVisuals();
        }
    }

    private void ClearInputHoverTarget()
    {
        inputHoverTarget = KanaHitTarget.None;
        lastStableInputHover = KanaHitTarget.None;
        lastStableInputHoverTime = -10f;
    }

    private void ClearEditHoverTarget()
    {
        editHoverTarget = KanaHitTarget.None;
        lastStableEditHover = KanaHitTarget.None;
        lastStableEditHoverTime = -10f;
    }

    private void ClearAllHoverTargets()
    {
        ClearInputHoverTarget();
        ClearEditHoverTarget();
    }

    /// <summary>
    /// 文字入力担当手用のHitTest：行キー＋中央閉じるキー（旧InputHandモード時は補助キーも含む）。
    /// </summary>
    private KanaHitTarget EvaluateInputHandHitTest(Vector2 pointerKeyboardLocal, KanaHitTarget previousTarget)
    {
        if (ringLayout == null || keyboardPresenter == null || keyboardPresenter.KeyboardRect == null)
            return KanaHitTarget.None;

        RectTransform kbRect = keyboardPresenter.KeyboardRect;
        circleHitBuffer.Clear();
        rectHitBuffer.Clear();

        IReadOnlyList<KanaRowTrigger> rows = ringLayout.RowTriggers;
        for (int i = 0; i < rows.Count; i++)
        {
            KanaRowTrigger row = rows[i];
            if (row == null || !row.gameObject.activeInHierarchy)
                continue;

            RectTransform rt = row.GetComponent<RectTransform>();
            if (rt == null)
                continue;

            Vector3 centerWorld = rt.TransformPoint(rt.rect.center);
            Vector3 centerLocal3 = kbRect.InverseTransformPoint(centerWorld);
            float radius = Mathf.Min(rt.rect.width, rt.rect.height) * 0.5f;
            circleHitBuffer.Add(new KanaCircleHitArea(
                KanaHitTarget.ForRow(row.Row),
                new Vector2(centerLocal3.x, centerLocal3.y),
                radius));
        }

        bool includeEditKeys = !IsEditAssignedToRotationHand();
        IReadOnlyList<KanaActionKeyTrigger> actions = ringLayout.ActionTriggers;
        for (int i = 0; i < actions.Count; i++)
        {
            KanaActionKeyTrigger act = actions[i];
            if (act == null || !act.gameObject.activeInHierarchy || !act.IsInteractable)
                continue;

            if (!includeEditKeys && act.Action != KanaEditAction.Close)
                continue;

            RectTransform rt = act.GetComponent<RectTransform>();
            if (rt == null)
                continue;

            Vector3 centerWorld = rt.TransformPoint(rt.rect.center);
            Vector3 centerLocal3 = kbRect.InverseTransformPoint(centerWorld);
            Vector2 halfSize = rt.rect.size * 0.5f;
            rectHitBuffer.Add(new KanaRectHitArea(
                KanaHitTarget.ForAction(act.Action),
                new Vector2(centerLocal3.x, centerLocal3.y),
                halfSize));
        }

        if (ringLayout.UsesSectorShape)
        {
            sectorHitBuffer.Clear();
            ringLayout.GetMainSectorRadii(out float mainInR, out float mainOutR);
            int rowCount = rows.Count;
            float halfSpan = rowCount > 0 ? (180f / rowCount) : 18f;
            for (int i = 0; i < rowCount; i++)
            {
                KanaRowTrigger row = rows[i];
                if (row == null || !row.gameObject.activeInHierarchy)
                    continue;

                float centerCwDeg = ringLayout.StartAngleDeg + (360f * i / rowCount);
                sectorHitBuffer.Add(new KanaSectorHitArea(
                    KanaHitTarget.ForRow(row.Row),
                    mainInR,
                    mainOutR,
                    centerCwDeg,
                    halfSpan));
            }

            Vector2 ringCenterLocal = Vector2.zero;
            if (ringLayout.MainRingContainer != null)
            {
                Vector3 ringOriginLocal3 = kbRect.InverseTransformPoint(ringLayout.MainRingContainer.position);
                ringCenterLocal = new Vector2(ringOriginLocal3.x, ringOriginLocal3.y);
            }

            return KanaKeyboardHitTester.ResolveSectorAndRectTarget(
                pointerKeyboardLocal,
                ringCenterLocal,
                rotationLogic.CurrentAngleDeg,
                sectorHitBuffer,
                rectHitBuffer,
                previousTarget,
                sectorMainRadialHysteresis,
                sectorMainAngleHysteresisDeg,
                hitTestHysteresisMargin);
        }

        return KanaKeyboardHitTester.ResolveTarget(
            pointerKeyboardLocal,
            circleHitBuffer,
            rectHitBuffer,
            previousTarget,
            hitTestHysteresisMargin);
    }

    /// <summary>
    /// 回転・補助担当手用の補助キー専用HitTest（中央閉じるキーおよび行キーは除外）。
    /// </summary>
    private KanaHitTarget EvaluateEditOnlyHitTest(Vector2 pointerKeyboardLocal, KanaHitTarget previousTarget)
    {
        if (ringLayout == null || keyboardPresenter == null || keyboardPresenter.KeyboardRect == null)
            return KanaHitTarget.None;

        RectTransform kbRect = keyboardPresenter.KeyboardRect;
        circleHitBuffer.Clear();
        rectHitBuffer.Clear();

        IReadOnlyList<KanaActionKeyTrigger> actions = ringLayout.ActionTriggers;
        for (int i = 0; i < actions.Count; i++)
        {
            KanaActionKeyTrigger act = actions[i];
            if (act == null || !act.gameObject.activeInHierarchy || !act.IsInteractable)
                continue;

            if (act.Action == KanaEditAction.Close)
                continue;

            RectTransform rt = act.GetComponent<RectTransform>();
            if (rt == null)
                continue;

            Vector3 centerWorld = rt.TransformPoint(rt.rect.center);
            Vector3 centerLocal3 = kbRect.InverseTransformPoint(centerWorld);
            Vector2 halfSize = rt.rect.size * 0.5f;
            rectHitBuffer.Add(new KanaRectHitArea(
                KanaHitTarget.ForAction(act.Action),
                new Vector2(centerLocal3.x, centerLocal3.y),
                halfSize));
        }

        return KanaKeyboardHitTester.ResolveTarget(
            pointerKeyboardLocal,
            circleHitBuffer,
            rectHitBuffer,
            previousTarget,
            hitTestHysteresisMargin);
    }

    private KanaSubRingHitResult EvaluateSubRingHitTest(
        Vector2 pointerSubParentLocal,
        bool hasPreviousCandidate,
        KanaFlickDirection previousDirection)
    {
        if (ringLayout == null || ringLayout.SubRingContainer == null)
            return KanaSubRingHitResult.None;

        RectTransform subParent = ringLayout.SubRingContainer.parent as RectTransform;
        if (subParent == null)
            return KanaSubRingHitResult.None;

        if (ringLayout.UsesSectorShape)
        {
            ringLayout.GetSubSectorRadii(out float centerR, out float subInR, out float subOutR);
            string centerChar = string.Empty;
            subSectorCandidateBuffer.Clear();

            IReadOnlyList<KanaCharacterView> sectorViews = ringLayout.CandidateViews;
            for (int i = 0; i < sectorViews.Count; i++)
            {
                KanaCharacterView view = sectorViews[i];
                if (view == null || !view.gameObject.activeInHierarchy || !view.HasCharacter)
                    continue;

                if (view.Direction == KanaFlickDirection.Center)
                {
                    centerChar = view.Character;
                }
                else
                {
                    float dirCwDeg = KanaRingLayoutMath.GetSubRingDirectionClockwiseAngleDeg(view.Direction);
                    subSectorCandidateBuffer.Add(new KanaSubRingSectorCandidate(
                        view.Direction,
                        view.Character,
                        dirCwDeg,
                        45f));
                }
            }

            return KanaKeyboardHitTester.ResolveSubRingSectorTarget(
                pointerSubParentLocal,
                flickOriginLocalPosition,
                centerChar,
                centerR,
                subInR,
                subOutR,
                subSectorCandidateBuffer,
                subRingCancelOuterMargin,
                hasPreviousCandidate,
                previousDirection,
                sectorSubRadialHysteresis,
                sectorSubAngleHysteresisDeg);
        }

        candidateHitBuffer.Clear();
        IReadOnlyList<KanaCharacterView> views = ringLayout.CandidateViews;
        for (int i = 0; i < views.Count; i++)
        {
            KanaCharacterView view = views[i];
            if (view == null || !view.gameObject.activeInHierarchy || !view.HasCharacter)
                continue;

            RectTransform rt = view.GetComponent<RectTransform>();
            if (rt == null)
                continue;

            Vector3 centerWorld = rt.TransformPoint(rt.rect.center);
            Vector3 centerLocal3 = subParent.InverseTransformPoint(centerWorld);
            float radius = Mathf.Min(rt.rect.width, rt.rect.height) * 0.5f;
            candidateHitBuffer.Add(new KanaCandidateHitArea(
                view.Direction,
                view.Character,
                new Vector2(centerLocal3.x, centerLocal3.y),
                radius));
        }

        return KanaKeyboardHitTester.ResolveSubRingTarget(
            pointerSubParentLocal,
            flickOriginLocalPosition,
            candidateHitBuffer,
            ringLayout.GetSubRingHalfExtent(),
            subRingCancelOuterMargin,
            hasPreviousCandidate,
            previousDirection,
            subRingCandidateHysteresis);
    }

    private bool IsPointInsideProtectedExternalArea(Vector2 subParentLocal)
    {
        if (ringLayout == null || ringLayout.SubRingContainer == null)
            return false;

        RectTransform subParent = ringLayout.SubRingContainer.parent as RectTransform;
        if (subParent == null)
            return false;

        // 1. 入力欄領域は取消専用領域として占有しない
        if (keyboardPresenter != null &&
            keyboardPresenter.TryGetActiveInputFieldBoundsInRect(subParent, out Rect inputRect) &&
            inputRect.Contains(subParentLocal))
        {
            return true;
        }

        // 2. 補助・編集キー群の領域も取消領域に含めない（左右配置対応）
        ringLayout.GetEditPanelLocalBounds(out Vector2 editMin, out Vector2 editMax);
        Rect editRect = Rect.MinMaxRect(editMin.x, editMin.y, editMax.x, editMax.y);
        if (editRect.Contains(subParentLocal))
            return true;

        return false;
    }

    private void ExpandSubRingForSelectedRow()
    {
        if (!selectedRow.HasValue)
            return;

        rotationLogic.StopImmediately();
        state = KanaInputState.FlickSelecting;
        ConfigureSubRingForRow(activeRowEntry);

        Vector2 subRingCenter = ComputeClampedSubRingCenter(grabStartLocalPosition);
        flickOriginLocalPosition = subRingCenter;
        subRingExpandHandLocalPosition = grabStartLocalPosition;
        hasIntentionalFlickMove = false;

        if (ringLayout != null && ringLayout.SubRingContainer != null)
        {
            ringLayout.SubRingContainer.anchoredPosition = subRingCenter;
            ringLayout.SubRingContainer.localRotation = Quaternion.identity;
        }

        SetSubRingVisible(true);
        SetActionKeysInteractable(false);
        if (ringLayout != null)
            ringLayout.ApplyRowRingRotation(rotationLogic.CurrentAngleDeg);
        RefreshRowKeyVisuals();

        string centerCh = activeRowEntry.GetCharacter(KanaFlickDirection.Center);
        selectedDirection = KanaFlickDirection.Center;
        selectedCharacter = centerCh;
        currentSubRingHit = !string.IsNullOrEmpty(centerCh)
            ? KanaSubRingHitResult.ForCandidate(KanaFlickDirection.Center, centerCh, 0f)
            : KanaSubRingHitResult.None;
        if (currentSubRingHit.IsCandidate)
            NotifyCandidateChangedIfNeeded(KanaFlickDirection.Center, centerCh, activeOperationId, "subring_expanded");
        RefreshCandidateSelectionFeedback();

        LogDiag($"Op#{activeOperationId} SubRing expanded: row={selectedRow.Value}, origin={flickOriginLocalPosition}");
    }

    private Vector2 ComputeClampedSubRingCenter(Vector2 desiredCenter)
    {
        if (ringLayout == null || ringLayout.SubRingContainer == null || keyboardPresenter == null)
            return desiredCenter;

        RectTransform subParent = ringLayout.SubRingContainer.parent as RectTransform;
        if (subParent == null || !keyboardPresenter.TryGetVisibleBoundsInRect(subParent, out Rect visibleBounds))
            return desiredCenter;

        bool hasInput = keyboardPresenter.TryGetActiveInputFieldBoundsInRect(subParent, out Rect inputRect);
        return KanaRingLayoutMath.ClampSubRingCenter(
            desiredCenter,
            visibleBounds,
            hasInput,
            inputRect,
            ringLayout.GetSubRingHalfExtent(),
            6f);
    }

    private void ConfigureSubRingForRow(KanaRowEntry entry)
    {
        if (ringLayout == null)
            return;

        IReadOnlyList<KanaCharacterView> views = ringLayout.CandidateViews;
        for (int i = 0; i < views.Count; i++)
        {
            KanaCharacterView view = views[i];
            if (view == null)
                continue;

            string ch = entry.GetCharacter(view.Direction);
            view.Configure(view.Direction, ch);
        }
    }

    private void UpdateContinuousFlickSelection(Vector2 currentSubParentLocal)
    {
        if (state != KanaInputState.FlickSelecting || !selectedRow.HasValue)
            return;

        if (!hasIntentionalFlickMove)
        {
            float moveThreshold = Mathf.Max(1f, subRingContinuousMoveThreshold);
            if ((currentSubParentLocal - subRingExpandHandLocalPosition).magnitude < moveThreshold)
                return;

            hasIntentionalFlickMove = true;
        }

        KanaSubRingHitResult hit = EvaluateSubRingHitTest(
            currentSubParentLocal,
            currentSubRingHit.IsCandidate,
            currentSubRingHit.Direction);

        currentSubRingHit = hit;
        if (hit.IsCandidate)
        {
            selectedDirection = hit.Direction;
            selectedCharacter = hit.Character;
            NotifyCandidateChangedIfNeeded(hit.Direction, hit.Character, activeOperationId, "continuous_flick");
        }
        else
        {
            selectedCharacter = null;
        }

        RefreshCandidateSelectionFeedback();
    }

    private void UpdateSubRingWaitingHover(Vector2 currentSubParentLocal)
    {
        if (state != KanaInputState.SubRingWaiting || !selectedRow.HasValue)
            return;

        KanaSubRingHitResult hit = EvaluateSubRingHitTest(
            currentSubParentLocal,
            currentSubRingHit.IsCandidate,
            currentSubRingHit.Direction);

        currentSubRingHit = hit;
        if (hit.IsCandidate)
        {
            selectedDirection = hit.Direction;
            selectedCharacter = hit.Character;
            lastStableSubRingCandidate = hit;
            lastStableSubRingCandidateTime = Time.time;
            NotifyCandidateChangedIfNeeded(hit.Direction, hit.Character, activeOperationId, "subring_waiting_hover");
        }
        else
        {
            selectedCharacter = null;
        }

        RefreshCandidateSelectionFeedback();
    }

    private void UpdateClearAllHold()
    {
        if (!activeOperationOwnerHand.HasValue)
        {
            TransitionToReady();
            return;
        }

        KISHand owner = activeOperationOwnerHand.Value;
        bool isRotOwner = effectiveRotationHand != effectiveInputHand && owner == effectiveRotationHand;
        Vector2 ownerLocal = isRotOwner ? lastTrackedRotationHandLocal : lastTrackedInputHandLocal;

        KanaHitTarget current = isRotOwner
            ? EvaluateEditOnlyHitTest(ownerLocal, KanaHitTarget.ForAction(KanaEditAction.ClearAll))
            : EvaluateInputHandHitTest(ownerLocal, KanaHitTarget.ForAction(KanaEditAction.ClearAll));

        if (current.Kind != KanaHitTargetKind.Action || current.Action != KanaEditAction.ClearAll)
        {
            EmitSelectionRejected(ResolveHandRole(owner), activeOperationId, KanaEditAction.ClearAll.ToString(), "clear_all_hold_left_key");
            CancelOwnerGate(owner);
            TransitionToReady();
            return;
        }

        float duration = Mathf.Max(0.1f, clearAllHoldDuration);
        float progress = Mathf.Clamp01((Time.time - grabStartTime) / duration);
        if (actionTriggerMap.TryGetValue(KanaEditAction.ClearAll, out KanaActionKeyTrigger trigger) && trigger != null)
            trigger.SetVisualState(true, true, progress);

        if (progress >= 1f)
        {
            long opId = activeOperationId;
            if (TryConsumeOwnerGate(owner, opId, true))
            {
                if (isRotOwner)
                    rotationHandGuard.RequireOpenHandAfterTrackingLoss();
                else
                    inputHandGuard.RequireOpenHandAfterTrackingLoss();

                CancelInputOperation();
                LogDiag($"Op#{opId} ClearAll executed after hold (owner={owner})");
                ExecuteEditAction(KanaEditAction.ClearAll, ResolveHandRole(owner), opId);
            }
        }
    }

    private void ExecuteEditAction(KanaEditAction action, KanaEvaluationHandRole handRole = KanaEvaluationHandRole.Unknown, long opId = 0)
    {
        string beforeText = GetCurrentInputText();

        switch (action)
        {
            case KanaEditAction.Close:
                state = KanaInputState.Closing;
                PlaySE(confirmSEKey);
                keyboardPresenter?.Hide();
                break;

            case KanaEditAction.Backspace:
                textInputController?.Backspace();
                PlaySE(confirmSEKey);
                EmitTextEditedAfterAction(KanaTextEditKind.Backspace, action, beforeText, handRole, opId);
                break;

            case KanaEditAction.Dakuten:
                textInputController?.ToggleDakuten();
                PlaySE(confirmSEKey);
                EmitTextEditedAfterAction(KanaTextEditKind.Dakuten, action, beforeText, handRole, opId);
                break;

            case KanaEditAction.SmallKana:
                textInputController?.ToggleSmallKana();
                PlaySE(confirmSEKey);
                EmitTextEditedAfterAction(KanaTextEditKind.SmallKana, action, beforeText, handRole, opId);
                break;

            case KanaEditAction.Space:
                textInputController?.InsertSpace();
                PlaySE(confirmSEKey);
                EmitAuxiliaryCharacterCommitted(" ", action, beforeText, handRole, opId);
                break;

            case KanaEditAction.NewLine:
                textInputController?.InsertNewLine();
                PlaySE(confirmSEKey);
                EmitAuxiliaryCharacterCommitted("\n", action, beforeText, handRole, opId);
                break;

            case KanaEditAction.Touten:
                textInputController?.InsertText("、");
                PlaySE(confirmSEKey);
                EmitAuxiliaryCharacterCommitted("、", action, beforeText, handRole, opId);
                break;

            case KanaEditAction.Kuten:
                textInputController?.InsertText("。");
                PlaySE(confirmSEKey);
                EmitAuxiliaryCharacterCommitted("。", action, beforeText, handRole, opId);
                break;

            case KanaEditAction.ClearAll:
                textInputController?.ClearText();
                PlaySE(confirmSEKey);
                EmitTextEditedAfterAction(KanaTextEditKind.ClearAll, action, beforeText, handRole, opId);
                break;
        }
    }

    private void CommitCharacter(string character, long opId, string reason, string targetId = null)
    {
        if (string.IsNullOrEmpty(character))
        {
            LogDiag($"Op#{opId} Commit skipped (empty/invalid candidate, reason={reason})");
            return;
        }

        string beforeText = GetCurrentInputText();
        int beforeLen = beforeText != null ? beforeText.Length : -1;

        textInputController?.InsertText(character);

        string afterText = GetCurrentInputText();
        int afterLen = afterText != null ? afterText.Length : -1;

        if (OnObservationEvent != null)
        {
            bool changed = !string.Equals(beforeText, afterText, StringComparison.Ordinal);
            OnObservationEvent.Invoke(new KanaInputMethodObservation
            {
                EventType = KanaInputEventType.CharacterCommitted,
                MethodId = GetCurrentMethodId(),
                TargetId = targetId ?? string.Empty,
                Character = character,
                EditKind = KanaTextEditKind.Insert,
                BeforeText = beforeText,
                AfterText = afterText,
                RemovedCharCount = 0,
                TextChanged = changed,
                HandRole = KanaEvaluationHandRole.InputHand,
                OperationId = opId,
                Reason = reason ?? string.Empty,
                Detail = string.Empty
            });
        }

        LogDiag($"Op#{opId} Committed (reason={reason}, owner={effectiveInputHand}, len={beforeLen}->{afterLen})");
        PlaySE(confirmSEKey);
    }

    private string GetCurrentMethodId()
    {
        if (ringLayout != null)
        {
            if (ringLayout.IsDialMode)
                return "dial";
            if (ringLayout.UsesSectorShape)
                return "sector";
        }
        return "circle";
    }

    private string GetCurrentInputText()
    {
        if (textInputController != null && textInputController.InputField != null)
            return textInputController.InputField.text ?? string.Empty;
        return string.Empty;
    }

    private KanaEvaluationHandRole ResolveHandRole(KISHand hand)
    {
        if (hand == effectiveInputHand)
            return KanaEvaluationHandRole.InputHand;
        if (effectiveRotationHand != effectiveInputHand && hand == effectiveRotationHand)
            return KanaEvaluationHandRole.AuxHand;
        return KanaEvaluationHandRole.Other;
    }

    private static string FormatCandidateTargetId(KanaRow? row, KanaFlickDirection dir)
    {
        string rowPart = row.HasValue ? row.Value.ToString() : "Unknown";
        return $"{rowPart}:{dir}";
    }

    private void EmitHandSample(KanaEvaluationHandRole role, bool isTracked, Vector2 localPosition)
    {
        if (OnHandSampleObserved == null)
            return;

        OnHandSampleObserved.Invoke(new KanaHandTrackingSample
        {
            HandRole = role,
            IsTracked = isTracked,
            LocalPosition = localPosition,
            RealtimeSeconds = Time.realtimeSinceStartupAsDouble
        });
    }

    private void EmitRowSelected(KanaRow row, long opId, string detail = null)
    {
        if (OnObservationEvent == null)
            return;

        OnObservationEvent.Invoke(new KanaInputMethodObservation
        {
            EventType = KanaInputEventType.RowSelected,
            MethodId = GetCurrentMethodId(),
            TargetId = row.ToString(),
            Character = string.Empty,
            EditKind = KanaTextEditKind.None,
            BeforeText = string.Empty,
            AfterText = string.Empty,
            RemovedCharCount = 0,
            TextChanged = false,
            HandRole = KanaEvaluationHandRole.InputHand,
            OperationId = opId,
            Reason = IsDialMode ? "dial_stop_confirmed" : "row_grabbed",
            Detail = detail ?? string.Empty
        });
    }

    private void EmitMethodCustom(string targetId, long opId, string reason, string detail)
    {
        if (OnObservationEvent == null)
            return;

        OnObservationEvent.Invoke(new KanaInputMethodObservation
        {
            EventType = KanaInputEventType.MethodCustom,
            MethodId = GetCurrentMethodId(),
            TargetId = targetId ?? string.Empty,
            Character = string.Empty,
            EditKind = KanaTextEditKind.None,
            BeforeText = string.Empty,
            AfterText = string.Empty,
            RemovedCharCount = 0,
            TextChanged = false,
            HandRole = KanaEvaluationHandRole.InputHand,
            OperationId = opId,
            Reason = reason ?? string.Empty,
            Detail = detail ?? string.Empty
        });
    }

    private void BeginDialDrag(KanaRow row, Vector2 handKeyboardLocal, long opId)
    {
        float rowLocalCw = ringLayout != null ? ringLayout.GetRowLocalClockwiseAngleDeg(row) : ((int)row * 36f);
        float baseZ = rotationLogic.CurrentAngleDeg;
        float stopperAngle = ringLayout != null ? ringLayout.DialStopperAngleDeg : 18f;
        KanaDialDirection dir = ringLayout != null ? ringLayout.DialDirection : KanaDialDirection.Clockwise;
        float outerLimit = (ringLayout != null ? (ringLayout.MainRingRadius + ringLayout.RowKeyDiameter * 0.5f) : 112f) + Mathf.Max(10f, dialOuterCancelMargin);

        float appliedGain = DialRotationGain;
        dialSession.Begin(
            row,
            rowLocalCw,
            baseZ,
            handKeyboardLocal,
            GetMainRingCenterLocal(),
            stopperAngle,
            dir,
            dialArrivalToleranceDeg,
            dialArrivalHysteresisDeg,
            dialCenterDeadRadius,
            outerLimit,
            dialMaxAngleJumpPerFrameDeg,
            appliedGain);

        dialDragStartRealtime = Time.realtimeSinceStartupAsDouble;
        dialReturnOpenSubRing = false;
        state = KanaInputState.DialDragging;

        ringLayout?.SetDialStopperVisualState(true, false);
        RefreshRowKeyVisuals();
        RefreshActionKeyVisuals();

        string detail = string.Format(
            System.Globalization.CultureInfo.InvariantCulture,
            "required_deg={0:F2};stopper_deg={1:F2};dir={2};gain={3:F2}",
            dialSession.RequiredRotationDeg,
            stopperAngle,
            dir,
            appliedGain);
        EmitMethodCustom(row.ToString(), opId, "dial_drag_started", detail);
        LogDiag($"Op#{opId} DialDragging started: row={row}, {detail}");
    }

    private void UpdateDialDrag(Vector2 handKeyboardLocal)
    {
        KanaDialUpdateStatus status = dialSession.UpdatePointer(
            handKeyboardLocal,
            GetMainRingCenterLocal(),
            out bool reachedChanged);

        if (status == KanaDialUpdateStatus.CancelledOutOfBounds)
        {
            string rowId = selectedRow.HasValue ? selectedRow.Value.ToString() : string.Empty;
            if (activeOperationOwnerHand.HasValue)
                CancelOwnerGate(activeOperationOwnerHand.Value);
            EmitSelectionCancelled(KanaEvaluationHandRole.InputHand, activeOperationId, rowId, "dial_out_of_bounds");
            LogDiag($"Op#{activeOperationId} Dial cancelled (out of bounds)");
            BeginDialReturn(openSubRingAfterReturn: false);
            return;
        }

        if (status == KanaDialUpdateStatus.IgnoredNearCenter || status == KanaDialUpdateStatus.IgnoredAbnormalJump)
            return;

        if (ringLayout != null)
        {
            ringLayout.ApplyRowRingRotation(dialSession.CurrentRingAngleZ);
            ringLayout.SetDialStopperVisualState(true, dialSession.IsStopReached);
        }

        state = dialSession.IsStopReached ? KanaInputState.DialStopReached : KanaInputState.DialDragging;

        if (reachedChanged)
        {
            string rowId = selectedRow.HasValue ? selectedRow.Value.ToString() : string.Empty;
            string detail = string.Format(
                System.Globalization.CultureInfo.InvariantCulture,
                "required_deg={0:F2};actual_deg={1:F2}",
                dialSession.RequiredRotationDeg,
                dialSession.CurrentRotationDeg);
            EmitMethodCustom(rowId, activeOperationId, dialSession.IsStopReached ? "dial_stop_reached" : "dial_stop_left", detail);
            if (dialSession.IsStopReached)
                PlaySE(scrollSEKey);
            RefreshRowKeyVisuals();
        }
    }

    private void BeginDialReturn(bool openSubRingAfterReturn)
    {
        dialReturnStartAngleZ = dialSession.IsActive ? dialSession.CurrentRingAngleZ : rotationLogic.CurrentAngleDeg;
        dialReturnTargetAngleZ = dialSession.IsActive ? dialSession.BaseRingAngleZ : 0f;
        dialReturnElapsed = 0f;
        dialReturnOpenSubRing = openSubRingAfterReturn;
        dialSession.Reset();

        activeOperationId = 0;
        activeOperationOwnerHand = null;
        state = KanaInputState.DialReturning;
        SetActionKeysInteractable(false);
        ringLayout?.SetDialStopperVisualState(false, false);
        RefreshRowKeyVisuals();

        if (dialReturnDuration <= 0.001f)
            CompleteDialReturn();
    }

    private void UpdateDialReturnAnimation()
    {
        float dur = Mathf.Max(0.001f, dialReturnDuration);
        dialReturnElapsed += Time.deltaTime;
        float t = Mathf.Clamp01(dialReturnElapsed / dur);
        // EaseOutCubic で黒電話の自然なバネ復帰を表現
        float eased = 1f - Mathf.Pow(1f - t, 3f);
        float angleZ = dialReturnStartAngleZ + Mathf.DeltaAngle(dialReturnStartAngleZ, dialReturnTargetAngleZ) * eased;

        if (ringLayout != null)
            ringLayout.ApplyRowRingRotation(angleZ);

        if (t >= 1f)
            CompleteDialReturn();
    }

    private void CompleteDialReturn()
    {
        rotationLogic.Reset(dialReturnTargetAngleZ);
        if (ringLayout != null)
        {
            ringLayout.ApplyRowRingRotation(dialReturnTargetAngleZ);
            ringLayout.SetDialStopperVisualState(false, false);
        }

        bool shouldOpenSubRing = dialReturnOpenSubRing && selectedRow.HasValue;
        dialReturnOpenSubRing = false;

        if (shouldOpenSubRing)
        {
            ExpandSubRingForDialConfirmedRow();
        }
        else
        {
            TransitionToReady();
        }
    }

    private void ExpandSubRingForDialConfirmedRow()
    {
        if (!selectedRow.HasValue)
        {
            TransitionToReady();
            return;
        }

        ConfigureSubRingForRow(activeRowEntry);
        Vector2 stopperSubAnchor = GetDialStopperAnchorInSubRingParentLocal();
        Vector2 subRingCenter = ComputeClampedSubRingCenter(stopperSubAnchor);
        flickOriginLocalPosition = subRingCenter;
        subRingExpandHandLocalPosition = stopperSubAnchor;

        if (ringLayout != null && ringLayout.SubRingContainer != null)
        {
            ringLayout.SubRingContainer.anchoredPosition = subRingCenter;
            ringLayout.SubRingContainer.localRotation = Quaternion.identity;
        }

        // 復帰完了後、新規Grab/Releaseで段を選択する SubRingWaiting へ遷移（背後のメインリングは減光・操作不可）
        TransitionToSubRingWaiting();
        LogDiag($"Dial SubRing expanded at stopper anchor={subRingCenter} for row={selectedRow.Value}");
    }

    private Vector2 GetMainRingCenterLocal()
    {
        if (ringLayout != null && ringLayout.MainRingContainer != null &&
            keyboardPresenter != null && keyboardPresenter.KeyboardRect != null)
        {
            Vector3 c = keyboardPresenter.KeyboardRect.InverseTransformPoint(ringLayout.MainRingContainer.position);
            return new Vector2(c.x, c.y);
        }
        return Vector2.zero;
    }

    private Vector2 GetDialStopperAnchorInSubRingParentLocal()
    {
        if (ringLayout == null)
            return Vector2.zero;

        Vector2 stopperOnRing = ringLayout.GetDialStopperRingAnchorLocalPosition();
        if (ringLayout.CenterControlsContainer != null && ringLayout.SubRingContainer != null)
        {
            RectTransform subParent = ringLayout.SubRingContainer.parent as RectTransform;
            if (subParent != null)
            {
                Vector3 worldPos = ringLayout.CenterControlsContainer.TransformPoint(new Vector3(stopperOnRing.x, stopperOnRing.y, 0f));
                Vector3 subLocal = subParent.InverseTransformPoint(worldPos);
                return new Vector2(subLocal.x, subLocal.y);
            }
        }
        return stopperOnRing;
    }

    private void NotifyCandidateChangedIfNeeded(KanaFlickDirection dir, string character, long opId, string reason)
    {
        if (OnObservationEvent == null)
            return;

        string candidateId = $"{FormatCandidateTargetId(selectedRow, dir)}:{character ?? string.Empty}";
        if (string.Equals(lastObservedCandidateId, candidateId, StringComparison.Ordinal))
            return;

        lastObservedCandidateId = candidateId;
        OnObservationEvent.Invoke(new KanaInputMethodObservation
        {
            EventType = KanaInputEventType.CandidateChanged,
            MethodId = GetCurrentMethodId(),
            TargetId = FormatCandidateTargetId(selectedRow, dir),
            Character = character ?? string.Empty,
            EditKind = KanaTextEditKind.None,
            BeforeText = string.Empty,
            AfterText = string.Empty,
            RemovedCharCount = 0,
            TextChanged = false,
            HandRole = KanaEvaluationHandRole.InputHand,
            OperationId = opId,
            Reason = reason ?? string.Empty,
            Detail = string.Empty
        });
    }

    private void EmitTextEditedAfterAction(
        KanaTextEditKind editKind,
        KanaEditAction action,
        string beforeText,
        KanaEvaluationHandRole handRole,
        long opId)
    {
        if (OnObservationEvent == null)
            return;

        string afterText = GetCurrentInputText();
        bool changed = !string.Equals(beforeText, afterText, StringComparison.Ordinal);
        int removedCount = 0;
        if (changed && (editKind == KanaTextEditKind.Backspace || editKind == KanaTextEditKind.Delete || editKind == KanaTextEditKind.ClearAll))
        {
            int beforeCount = KanaTextInputMetrics.CountTextElements(beforeText);
            int afterCount = KanaTextInputMetrics.CountTextElements(afterText);
            removedCount = Math.Max(0, beforeCount - afterCount);
        }

        OnObservationEvent.Invoke(new KanaInputMethodObservation
        {
            EventType = KanaInputEventType.TextEdited,
            MethodId = GetCurrentMethodId(),
            TargetId = action.ToString(),
            Character = string.Empty,
            EditKind = editKind,
            BeforeText = beforeText,
            AfterText = afterText,
            RemovedCharCount = removedCount,
            TextChanged = changed,
            HandRole = handRole,
            OperationId = opId,
            Reason = action.ToString(),
            Detail = string.Empty
        });
    }

    private void EmitAuxiliaryCharacterCommitted(
        string character,
        KanaEditAction action,
        string beforeText,
        KanaEvaluationHandRole handRole,
        long opId)
    {
        if (OnObservationEvent == null)
            return;

        string afterText = GetCurrentInputText();
        bool changed = !string.Equals(beforeText, afterText, StringComparison.Ordinal);
        OnObservationEvent.Invoke(new KanaInputMethodObservation
        {
            EventType = KanaInputEventType.CharacterCommitted,
            MethodId = GetCurrentMethodId(),
            TargetId = action.ToString(),
            Character = character,
            EditKind = KanaTextEditKind.Insert,
            BeforeText = beforeText,
            AfterText = afterText,
            RemovedCharCount = 0,
            TextChanged = changed,
            HandRole = handRole,
            OperationId = opId,
            Reason = $"aux_{action}",
            Detail = string.Empty
        });
    }

    private void EmitSelectionCancelled(KanaEvaluationHandRole handRole, long opId, string targetId, string reason)
    {
        if (OnObservationEvent == null)
            return;

        OnObservationEvent.Invoke(new KanaInputMethodObservation
        {
            EventType = KanaInputEventType.SelectionCancelled,
            MethodId = GetCurrentMethodId(),
            TargetId = targetId ?? string.Empty,
            Character = string.Empty,
            EditKind = KanaTextEditKind.None,
            BeforeText = string.Empty,
            AfterText = string.Empty,
            RemovedCharCount = 0,
            TextChanged = false,
            HandRole = handRole,
            OperationId = opId,
            Reason = reason ?? string.Empty,
            Detail = string.Empty
        });
    }

    private void EmitSelectionRejected(KanaEvaluationHandRole handRole, long opId, string targetId, string reason)
    {
        if (OnObservationEvent == null)
            return;

        OnObservationEvent.Invoke(new KanaInputMethodObservation
        {
            EventType = KanaInputEventType.SelectionRejected,
            MethodId = GetCurrentMethodId(),
            TargetId = targetId ?? string.Empty,
            Character = string.Empty,
            EditKind = KanaTextEditKind.None,
            BeforeText = string.Empty,
            AfterText = string.Empty,
            RemovedCharCount = 0,
            TextChanged = false,
            HandRole = handRole,
            OperationId = opId,
            Reason = reason ?? string.Empty,
            Detail = string.Empty
        });
    }

    private void PlaySE(string key)
    {
        if (!string.IsNullOrEmpty(key) && SoundManager.Instance != null)
            SoundManager.Instance.PlaySE(key);
    }

    private void RefreshLiveCursorCache()
    {
        liveCursorCache.Clear();
        if (!useLiveCursorTransform)
            return;

        PalmVisualizer[] visualizers = FindObjectsOfType<PalmVisualizer>(false);
        for (int i = 0; i < visualizers.Length; i++)
        {
            PalmVisualizer vis = visualizers[i];
            if (vis == null || !vis.isActiveAndEnabled)
                continue;

            KISHand hand = vis.handType == PalmVisualizer.HandType.Right ? KISHand.Right : KISHand.Left;
            if (!liveCursorCache.ContainsKey(hand))
                liveCursorCache[hand] = vis.transform;
        }
    }

    private Vector3 ResolvePointerWorldPosition(KISHand hand, Vector3 fallbackWorldPosition)
    {
        if (!useLiveCursorTransform)
            return fallbackWorldPosition;

        if (liveCursorCache.TryGetValue(hand, out Transform cursorTr))
        {
            if (cursorTr != null && cursorTr.gameObject.activeInHierarchy)
                return cursorTr.position;

            liveCursorCache.Remove(hand);
        }

        return fallbackWorldPosition;
    }

    private Vector2 ConvertHandWorldToKeyboardLocal(Vector3 worldPosition)
    {
        if (keyboardPresenter != null &&
            keyboardPresenter.TryWorldToKeyboardLocal(worldPosition, out Vector2 localPos))
        {
            return localPos;
        }

        Vector3 inv = transform.InverseTransformPoint(worldPosition);
        return new Vector2(inv.x, inv.y);
    }

    private Vector2 ConvertHandWorldToSubRingParentLocal(Vector3 worldPosition)
    {
        RectTransform subParent = ringLayout != null && ringLayout.SubRingContainer != null
            ? ringLayout.SubRingContainer.parent as RectTransform
            : null;

        if (keyboardPresenter != null && subParent != null &&
            keyboardPresenter.TryWorldToRectLocal(worldPosition, subParent, out Vector2 localPos))
        {
            return localPos;
        }

        return ConvertHandWorldToKeyboardLocal(worldPosition);
    }

    private bool IsKeyboardVisible()
    {
        return keyboardPresenter != null && keyboardPresenter.IsShown;
    }

    private void SetSubRingVisible(bool visible)
    {
        if (ringLayout != null && ringLayout.SubRingContainer != null)
            ringLayout.SubRingContainer.gameObject.SetActive(visible);
    }

    private void SetActionKeysInteractable(bool interactable)
    {
        foreach (KanaActionKeyTrigger trigger in actionTriggerMap.Values)
        {
            if (trigger != null)
                trigger.SetInteractable(interactable);
        }
    }

    private void RefreshRowKeyVisuals()
    {
        bool isSubRingOpen = IsSubRingOpenState();
        bool isRowGrabbed = state == KanaInputState.RowGrabbed ||
                            state == KanaInputState.DialDragging ||
                            state == KanaInputState.DialStopReached;
        bool isDialReturning = state == KanaInputState.DialReturning;
        bool inputLocked = !inputHandGuard.IsUnlocked;

        foreach (KeyValuePair<KanaRow, KanaRowTrigger> pair in rowTriggerMap)
        {
            KanaRowTrigger trigger = pair.Value;
            if (trigger == null)
                continue;

            // サブリング展開中・復帰中は全10行を減光し、操作中のみ選択行を強調する
            bool isActiveRow = isRowGrabbed && selectedRow.HasValue && pair.Key == selectedRow.Value;
            bool isDimmed = isSubRingOpen || isDialReturning || (isRowGrabbed && !isActiveRow) || inputLocked;
            bool isHovered = (state == KanaInputState.Ready || state == KanaInputState.AwaitRelease) &&
                             inputHoverTarget.Kind == KanaHitTargetKind.Row &&
                             inputHoverTarget.Row == pair.Key;

            trigger.SetVisualState(isHovered, isActiveRow, isDimmed);
        }
    }

    private void RefreshActionKeyVisuals()
    {
        bool editByRot = IsEditAssignedToRotationHand();

        foreach (KeyValuePair<KanaEditAction, KanaActionKeyTrigger> pair in actionTriggerMap)
        {
            KanaActionKeyTrigger trigger = pair.Value;
            if (trigger == null)
                continue;

            bool isPressed = state == KanaInputState.ActionGrabbed && activeAction.HasValue && pair.Key == activeAction.Value;
            bool isHovered = isPressed;

            if (!isHovered && (state == KanaInputState.Ready || state == KanaInputState.AwaitRelease))
            {
                if (pair.Key == KanaEditAction.Close || !editByRot)
                {
                    isHovered = inputHoverTarget.Kind == KanaHitTargetKind.Action &&
                                inputHoverTarget.Action == pair.Key;
                }
                else
                {
                    isHovered = editHoverTarget.Kind == KanaHitTargetKind.Action &&
                                editHoverTarget.Action == pair.Key;
                }
            }

            trigger.SetVisualState(isHovered, isPressed);
        }
    }

    private void RefreshCandidateSelectionFeedback()
    {
        if (ringLayout == null)
            return;

        bool isCancelPreview = currentSubRingHit.IsCancelOutside || state == KanaInputState.SubRingCancelGrabbed;
        bool hasSelectedCandidate = currentSubRingHit.IsCandidate || state == KanaInputState.SubRingCandidateGrabbed;

        IReadOnlyList<KanaCharacterView> views = ringLayout.CandidateViews;
        for (int i = 0; i < views.Count; i++)
        {
            KanaCharacterView view = views[i];
            if (view != null)
            {
                bool isSelected = hasSelectedCandidate && view.HasCharacter && view.Direction == selectedDirection;
                view.SetVisualState(isSelected, isCancelPreview);
            }
        }
    }

    private void ClearCandidateSelectionFeedback()
    {
        if (ringLayout == null)
            return;

        IReadOnlyList<KanaCharacterView> views = ringLayout.CandidateViews;
        for (int i = 0; i < views.Count; i++)
        {
            if (views[i] != null)
                views[i].SetVisualState(false, false);
        }
    }

    private void EnsureDefaultRows()
    {
        if (kanaRows == null || kanaRows.Length == 0)
            kanaRows = KanaTable.CreateDefaultRows();
    }

    private void EnsureLayoutAndMappings()
    {
        if (ringLayout == null)
            return;

        ringLayout.EnsureBuilt(this, kanaRows);

        rowTriggerMap.Clear();
        IReadOnlyList<KanaRowTrigger> rows = ringLayout.RowTriggers;
        for (int i = 0; i < rows.Count; i++)
        {
            if (rows[i] != null)
                rowTriggerMap[rows[i].Row] = rows[i];
        }

        actionTriggerMap.Clear();
        IReadOnlyList<KanaActionKeyTrigger> actions = ringLayout.ActionTriggers;
        for (int i = 0; i < actions.Count; i++)
        {
            if (actions[i] != null)
                actionTriggerMap[actions[i].Action] = actions[i];
        }
    }

    private void ResolveReferences()
    {
        if (kisAdapter == null)
            kisAdapter = FindObjectOfType<UnityUIOutputAdapter>();
        if (kisManager == null && kisAdapter != null)
            kisManager = kisAdapter.kisManager;
        if (kisManager == null)
            kisManager = FindObjectOfType<KISManager>();
        if (keyboardPresenter == null)
            keyboardPresenter = GetComponentInParent<KanaKeyboardPresenter>();
        if (keyboardPresenter == null)
            keyboardPresenter = FindObjectOfType<KanaKeyboardPresenter>(true);
        if (ringLayout == null)
            ringLayout = GetComponent<KanaRingLayout>();
        if (ringLayout == null)
            ringLayout = GetComponentInParent<KanaRingLayout>();
        if (ringLayout == null)
            ringLayout = GetComponentInChildren<KanaRingLayout>(true);
    }

    private void Subscribe()
    {
        if (subscribed)
            return;

        if (kisAdapter != null)
        {
            kisAdapter.OnGrabDetectedWithHand += HandleGrab;
            kisAdapter.OnReleaseDetectedWithHand += HandleRelease;
        }

        if (kisManager != null)
            kisManager.OnHandStateUpdated += HandleHandStateUpdated;

        if (keyboardPresenter != null)
        {
            keyboardPresenter.OnKeyboardShown += HandleKeyboardShown;
            keyboardPresenter.OnKeyboardHidden += HandleKeyboardHidden;
        }

        subscribed = true;
    }

    private void Unsubscribe()
    {
        if (!subscribed)
            return;

        if (kisAdapter != null)
        {
            kisAdapter.OnGrabDetectedWithHand -= HandleGrab;
            kisAdapter.OnReleaseDetectedWithHand -= HandleRelease;
        }

        if (kisManager != null)
            kisManager.OnHandStateUpdated -= HandleHandStateUpdated;

        if (keyboardPresenter != null)
        {
            keyboardPresenter.OnKeyboardShown -= HandleKeyboardShown;
            keyboardPresenter.OnKeyboardHidden -= HandleKeyboardHidden;
        }

        subscribed = false;
    }

    private void LogDiag(string message)
    {
        if (enableDiagnosticLogs)
            Debug.Log($"[KanaRingController] {message}", this);
    }

    private void OnDrawGizmos()
    {
        if (!showDebugGizmos || ringLayout == null)
            return;

        if (IsSubRingOpenState() && ringLayout.SubRingContainer != null)
        {
            Transform parent = ringLayout.SubRingContainer.parent;
            if (parent != null)
            {
                Vector3 originWorld = parent.TransformPoint(new Vector3(flickOriginLocalPosition.x, flickOriginLocalPosition.y, 0f));
                Gizmos.color = Color.green;
                Gizmos.DrawWireSphere(originWorld, ringLayout.GetSubRingHalfExtent());
                Gizmos.color = Color.red;
                Gizmos.DrawWireSphere(originWorld, ringLayout.GetSubRingHalfExtent() + subRingCancelOuterMargin);
            }
        }

        if (keyboardPresenter != null && keyboardPresenter.KeyboardRect != null && IsKeyboardVisible())
        {
            Vector3 inWorld = keyboardPresenter.KeyboardRect.TransformPoint(
                new Vector3(lastTrackedInputHandLocal.x, lastTrackedInputHandLocal.y, 0f));
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(inWorld, 4f);

            Vector3 rotWorld = keyboardPresenter.KeyboardRect.TransformPoint(
                new Vector3(lastTrackedRotationHandLocal.x, lastTrackedRotationHandLocal.y, 0f));
            Gizmos.color = Color.magenta;
            Gizmos.DrawWireSphere(rotWorld, 4f);
        }
    }
}
