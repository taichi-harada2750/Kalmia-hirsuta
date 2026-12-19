using System.Collections.Generic;
using UnityEngine;
using KIS.Core;
using KIS.Output;

/// <summary>
/// かな文字盤の入力状態機械を表します。
/// 既存enumのシリアライズ互換を保つため、0..7 の番号は変更しません。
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
    SubRingCancelGrabbed = 10
}

/// <summary>
/// 座標ベースHitTest、手の役割分離（文字・編集担当手と回転担当手）、
/// 既存リングUI（RingScrollController_Angular）と同一作用機序の回転操作、
/// および連続フリック＋展開後直接選択＋外側取消を備えた5方向入力を一元管理します。
/// </summary>
public class KanaRingController : MonoBehaviour
{
    [Header("KIS")]
    [SerializeField] private UnityUIOutputAdapter kisAdapter;
    [SerializeField] private KISManager kisManager;

    [Header("Hand Roles (Phase 2.7)")]
    [Tooltip("文字・編集キー操作を担当する手（既定: Right）。")]
    [SerializeField] private KISHand inputHand = KISHand.Right;
    [Tooltip("メインリング回転を担当する手（既定: Left。既存RingScrollController_Angularと同一）。")]
    [SerializeField] private KISHand rotationHand = KISHand.Left;
    [Tooltip("ONにすると文字・編集担当手と回転担当手を左右入れ替えます（非操作時のみ反映）。")]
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
    [Tooltip("Release後に次の新規Grabを受け付けるまでに必要な、追跡中の安定したOpenHand継続時間（秒）。MediaPipeの1フレームチャタリングによる連続誤入力を防ぎます。")]
    [SerializeField] private float openHandDebounceSeconds = 0.06f;

    [Header("Coordinate HitTest Tuning (Phase 2.7)")]
    [Tooltip("前候補の領域境界でチラつきを防ぐヒステリシス余白（Canvasローカル単位）。")]
    [SerializeField] private float hitTestHysteresisMargin = 3f;
    [Tooltip("Grab開始瞬間の座標揺れで境界外へ外れた場合に直近の安定Hover候補を許容する最大秒数。")]
    [SerializeField] private float grabHoverGraceSeconds = 0.12f;

    [Header("Sub Ring & Direct/Continuous Selection (Phase 2.9)")]
    [Tooltip("行を掴んでからサブリングを展開するまでの短い猶予時間（秒）。展開前に正常Releaseした場合は中央文字を確定します。")]
    [SerializeField] private float subRingExpandDelay = 0.15f;
    [Tooltip("展開後に連続フリック操作とみなすための意図的な移動閾値（Canvasローカル単位）。この距離未満で最初のReleaseをした場合は確定せず直接選択待ちへ移行します。")]
    [SerializeField] private float subRingContinuousMoveThreshold = 10f;
    [Tooltip("サブリング候補キーの円形HitTest境界ヒステリシス余白（Canvasローカル単位）。")]
    [SerializeField] private float subRingCandidateHysteresis = 4f;
    [Tooltip("展開中の候補外接範囲から外側取消領域が始まるまでの余白（Canvasローカル単位）。候補間の隙間は取消領域になりません。")]
    [SerializeField] private float subRingCancelOuterMargin = 18f;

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
    private readonly List<KanaRectHitArea> rectHitBuffer = new List<KanaRectHitArea>(12);
    private readonly List<KanaCandidateHitArea> candidateHitBuffer = new List<KanaCandidateHitArea>(5);
    private readonly Dictionary<KISHand, Transform> liveCursorCache = new Dictionary<KISHand, Transform>();

    private KanaInputState state = KanaInputState.Hidden;
    private KISHand effectiveInputHand = KISHand.Right;
    private KISHand effectiveRotationHand = KISHand.Left;
    private KanaSummonGuard inputHandGuard;
    private KanaSummonGuard rotationHandGuard;
    private KanaInputOperationGate inputOperationGate;
    private KanaRingRotationLogic rotationLogic;

    private KanaHitTarget currentHoverTarget = KanaHitTarget.None;
    private KanaHitTarget lastStableHoverTarget = KanaHitTarget.None;
    private float lastStableHoverTime = -10f;

    private KanaSubRingHitResult currentSubRingHit = KanaSubRingHitResult.None;
    private KanaSubRingHitResult lastStableSubRingCandidate = KanaSubRingHitResult.None;
    private float lastStableSubRingCandidateTime = -10f;

    private long activeOperationId;
    private Vector2 grabStartLocalPosition;
    private Vector2 flickOriginLocalPosition;
    private Vector2 subRingExpandHandLocalPosition;
    private bool hasIntentionalFlickMove;
    private Vector2 lastTrackedInputHandLocal;
    private float grabStartTime;
    private KanaRow? selectedRow;
    private KanaRowEntry activeRowEntry;
    private KanaFlickDirection selectedDirection = KanaFlickDirection.Center;
    private string selectedCharacter;
    private KanaEditAction? activeAction;
    private bool subscribed;

    public KanaInputState State => state;
    public KanaFlickDirection SelectedDirection => selectedDirection;
    public string SelectedCharacter => selectedCharacter;
    public KISHand EffectiveInputHand => effectiveInputHand;
    public KISHand EffectiveRotationHand => effectiveRotationHand;
    public KanaHitTarget CurrentHoverTarget => currentHoverTarget;
    public KanaSubRingHitResult CurrentSubRingHit => currentSubRingHit;
    public float SubRingCandidateHysteresis => subRingCandidateHysteresis;
    public float SubRingCancelOuterMargin => subRingCancelOuterMargin;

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
        LogDiag($"Summon hand noted: {hand} (input={effectiveInputHand}, rotation={effectiveRotationHand})");
    }

    public bool SetSwapHandRoles(bool swap)
    {
        if (state != KanaInputState.Hidden && state != KanaInputState.Ready && state != KanaInputState.AwaitRelease)
            return false;

        swapHandRoles = swap;
        SyncHandRoles();
        return true;
    }

    private void SyncHandRoles()
    {
        if (swapHandRoles)
        {
            effectiveInputHand = rotationHand;
            effectiveRotationHand = inputHand;
        }
        else
        {
            effectiveInputHand = inputHand;
            effectiveRotationHand = rotationHand;
        }
    }

    private bool IsRotationAvailable()
    {
        return enableRingRotation && effectiveRotationHand != effectiveInputHand;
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

        if (state == KanaInputState.Ready || state == KanaInputState.AwaitRelease)
            SyncHandRoles();

        bool wasInputUnlocked = inputHandGuard.IsUnlocked;
        PollGuardUnlock(effectiveInputHand, ref inputHandGuard);
        if (kisManager != null && kisManager.TryGetHandState(effectiveInputHand, out KISHandState inputState))
            inputOperationGate.UpdateHandState(Time.time, inputState.isTracked, inputState.isGrabbing, openHandDebounceSeconds);

        if (IsRotationAvailable())
            PollGuardUnlock(effectiveRotationHand, ref rotationHandGuard);

        if (!wasInputUnlocked && inputHandGuard.IsUnlocked)
        {
            RefreshRowKeyVisuals();
            RefreshActionKeyVisuals();
        }

        if (state == KanaInputState.AwaitRelease &&
            (inputHandGuard.IsUnlocked || (IsRotationAvailable() && rotationHandGuard.IsUnlocked)))
        {
            LogDiag($"AwaitRelease -> Ready (inputUnlocked={inputHandGuard.IsUnlocked}, rotUnlocked={rotationHandGuard.IsUnlocked})");
            TransitionToReady();
        }

        if (state == KanaInputState.RowGrabbed)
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

        // 1. 回転担当手のGrab：サブリング展開中・文字操作中を除き、Ready時のみ既存リング同一方式で回転開始
        if (IsRotationAvailable() && data.hand == effectiveRotationHand)
        {
            HandleRotationHandGrab(data);
            return;
        }

        // 2. 文字・編集担当手のGrab
        if (data.hand == effectiveInputHand)
        {
            HandleInputHandGrab(data);
            return;
        }

        LogDiag($"Grab ignored: unrelated hand={data.hand} (input={effectiveInputHand}, rot={effectiveRotationHand})");
    }

    private void HandleRotationHandGrab(HandData data)
    {
        if (!rotationHandGuard.CanAcceptNewGrab(Time.time, data.isTracked))
        {
            LogDiag($"Rotation Grab ignored: guard locked (tracked={data.isTracked})");
            return;
        }

        if (state != KanaInputState.Ready)
        {
            LogDiag($"Rotation Grab ignored: busy in state={state}");
            return;
        }

        Vector3 cursorWorld = ResolvePointerWorldPosition(effectiveRotationHand, data.position);
        Vector2 handLocal = ConvertHandWorldToKeyboardLocal(cursorWorld);

        rotationLogic.BeginDrag(handLocal);
        state = KanaInputState.RingRotating;
        ClearHoverTarget();
        SetActionKeysInteractable(false);
        PlaySE(scrollSEKey);
        LogDiag($"RingRotating started by hand={effectiveRotationHand} at local={handLocal} (angle={rotationLogic.CurrentAngleDeg:F1})");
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

        if (state != KanaInputState.Ready)
        {
            LogDiag($"Input Grab ignored: state={state}");
            return;
        }

        // 慣性回転中に文字担当手がGrabした場合は、まず回転を停止し、誤確定防止のため新規Grabを待つ
        if (rotationLogic.HasInertia)
        {
            rotationLogic.StopImmediately();
            inputHandGuard.RequireOpenHandAfterTrackingLoss();
            ClearHoverTarget();
            RefreshRowKeyVisuals();
            RefreshActionKeyVisuals();
            LogDiag("Input Grab halted ring inertia; requiring open hand before next input");
            return;
        }

        Vector3 cursorWorld = ResolvePointerWorldPosition(effectiveInputHand, data.position);
        Vector2 handLocal = ConvertHandWorldToKeyboardLocal(cursorWorld);
        lastTrackedInputHandLocal = handLocal;

        KanaHitTarget target = EvaluateHitTest(handLocal, currentHoverTarget);
        if (!target.IsValid && lastStableHoverTarget.IsValid &&
            Time.time - lastStableHoverTime <= Mathf.Max(0f, grabHoverGraceSeconds))
        {
            target = lastStableHoverTarget;
            LogDiag($"Input Grab used grace hover target={target}");
        }

        if (!target.IsValid)
        {
            LogDiag($"Input Grab ignored: outside all key areas (local={handLocal})");
            return;
        }

        if (target.Kind == KanaHitTargetKind.Row &&
            KanaTable.TryFindRow(kanaRows, target.Row, out KanaRowEntry entry))
        {
            if (!inputOperationGate.TryBeginOperation(data.isTracked, out long opId))
            {
                LogDiag($"Input Grab rejected by operationGate (stableOpenHand={inputOperationGate.HasStableOpenHand}, active={inputOperationGate.IsActive})");
                return;
            }

            rotationLogic.StopImmediately();
            activeOperationId = opId;
            selectedRow = target.Row;
            activeRowEntry = entry;
            selectedDirection = KanaFlickDirection.Center;
            selectedCharacter = entry.GetCharacter(KanaFlickDirection.Center);
            grabStartLocalPosition = ConvertHandWorldToSubRingParentLocal(cursorWorld);
            flickOriginLocalPosition = grabStartLocalPosition;
            grabStartTime = Time.time;
            state = KanaInputState.RowGrabbed;

            ClearHoverTarget();
            SetActionKeysInteractable(false);
            RefreshRowKeyVisuals();
            RefreshActionKeyVisuals();
            LogDiag($"Op#{opId} RowGrabbed: row={target.Row}, hand={effectiveInputHand}, dist={target.DistanceToCenter:F1}, local={grabStartLocalPosition}");
            return;
        }

        if (target.Kind == KanaHitTargetKind.Action)
        {
            if (!inputOperationGate.TryBeginOperation(data.isTracked, out long opId))
            {
                LogDiag($"Action Grab rejected by operationGate (stableOpenHand={inputOperationGate.HasStableOpenHand}, active={inputOperationGate.IsActive})");
                return;
            }

            rotationLogic.StopImmediately();
            activeOperationId = opId;
            activeAction = target.Action;
            grabStartTime = Time.time;
            state = KanaInputState.ActionGrabbed;

            ClearHoverTarget();
            RefreshRowKeyVisuals();
            RefreshActionKeyVisuals();
            LogDiag($"Op#{opId} ActionGrabbed: action={target.Action}, hand={effectiveInputHand}, dist={target.DistanceToCenter:F1}");
        }
    }

    private void HandleSubRingWaitingGrab(HandData data)
    {
        if (!inputOperationGate.TryBeginOperation(data.isTracked, out long opId))
        {
            LogDiag($"SubRingWaiting Grab rejected by operationGate (stableOpenHand={inputOperationGate.HasStableOpenHand})");
            return;
        }

        Vector3 cursorWorld = ResolvePointerWorldPosition(effectiveInputHand, data.position);
        Vector2 subLocal = ConvertHandWorldToSubRingParentLocal(cursorWorld);

        KanaSubRingHitResult hit = EvaluateSubRingHitTest(
            subLocal,
            currentSubRingHit.IsCandidate,
            currentSubRingHit.Direction);

        // Grab開始瞬間の軽微な座標揺れに限り直近の安定候補を許容（取消には流用しない）
        if (hit.Kind == KanaSubRingHitKind.None && lastStableSubRingCandidate.IsCandidate &&
            Time.time - lastStableSubRingCandidateTime <= Mathf.Max(0f, grabHoverGraceSeconds))
        {
            hit = lastStableSubRingCandidate;
            LogDiag($"Op#{opId} SubRingWaiting Grab used grace candidate={hit.Direction}('{hit.Character}')");
        }

        if (hit.IsCandidate)
        {
            activeOperationId = opId;
            currentSubRingHit = hit;
            selectedDirection = hit.Direction;
            selectedCharacter = hit.Character;
            state = KanaInputState.SubRingCandidateGrabbed;
            RefreshCandidateSelectionFeedback();
            LogDiag($"Op#{opId} SubRingCandidateGrabbed: dir={hit.Direction}, char='{hit.Character}'");
            return;
        }

        if (hit.IsCancelOutside && !IsPointInsideProtectedExternalArea(subLocal))
        {
            activeOperationId = opId;
            currentSubRingHit = hit;
            selectedCharacter = null;
            state = KanaInputState.SubRingCancelGrabbed;
            RefreshCandidateSelectionFeedback();
            LogDiag($"Op#{opId} SubRingCancelGrabbed at subLocal={subLocal}");
            return;
        }

        // 候補間の狭い隙間・未割当候補位置・保護領域では確定も取消もせず待機を維持
        inputOperationGate.CancelOperation();
        LogDiag($"Op#{opId} SubRingWaiting Grab ignored (gap/unassigned/protected area at subLocal={subLocal})");
    }

    private void HandleRelease(HandData data)
    {
        if (!IsKeyboardVisible())
        {
            ResetToHiddenState();
            return;
        }

        // 1. 回転担当手のRelease：回転終了のみ。文字・編集・サブリング確定には一切干渉しない。
        if (IsRotationAvailable() && data.hand == effectiveRotationHand)
        {
            if (!data.isTracked)
            {
                rotationLogic.StopImmediately();
                rotationHandGuard.RequireOpenHandAfterTrackingLoss();
                if (state == KanaInputState.RingRotating)
                    TransitionToReady();
                LogDiag("Rotation Release cancelled (untracked)");
                return;
            }

            rotationHandGuard.UpdateHandState(Time.time, true, false);
            if (state == KanaInputState.RingRotating)
            {
                rotationLogic.EndDrag();
                LogDiag($"RingRotating ended (vel={rotationLogic.AngularVelocity:F1})");
                TransitionToReady();
            }
            return;
        }

        // 2. 文字・編集担当手のRelease
        if (data.hand != effectiveInputHand)
            return;

        if (!data.isTracked)
        {
            LogDiag($"Op#{activeOperationId} Input Release cancelled: untracked (state={state})");
            inputHandGuard.RequireOpenHandAfterTrackingLoss();
            inputOperationGate.CancelOperation();
            ClearHoverTarget();
            if (state == KanaInputState.RowGrabbed ||
                state == KanaInputState.ActionGrabbed ||
                IsSubRingOpenState())
            {
                CancelInputOperation();
            }
            return;
        }

        inputHandGuard.UpdateHandState(Time.time, true, false);
        inputOperationGate.UpdateHandState(Time.time, true, false, openHandDebounceSeconds);

        long opId = activeOperationId;
        switch (state)
        {
            case KanaInputState.RowGrabbed:
                {
                    string centerChar = activeRowEntry.GetCharacter(KanaFlickDirection.Center);
                    if (inputOperationGate.TryConsumeForCommit(opId, data.isTracked))
                    {
                        TransitionToReady();
                        CommitCharacter(centerChar, opId, "quick_tap");
                    }
                    else
                    {
                        LogDiag($"Op#{opId} Release ignored (already consumed or invalid)");
                        TransitionToReady();
                    }
                }
                break;

            case KanaInputState.FlickSelecting:
                HandleFlickSelectingRelease(opId, data.isTracked);
                break;

            case KanaInputState.SubRingCandidateGrabbed:
                {
                    string lockedChar = selectedCharacter;
                    KanaFlickDirection lockedDir = selectedDirection;
                    if (inputOperationGate.TryConsumeForCommit(opId, data.isTracked))
                    {
                        TransitionToReady();
                        CommitCharacter(lockedChar, opId, $"direct_{lockedDir}");
                    }
                    else
                    {
                        TransitionToReady();
                    }
                }
                break;

            case KanaInputState.SubRingCancelGrabbed:
                {
                    if (inputOperationGate.TryConsumeForCommit(opId, data.isTracked))
                    {
                        LogDiag($"Op#{opId} SubRing cancelled via outside Grab->Release");
                    }
                    TransitionToReady();
                }
                break;

            case KanaInputState.ActionGrabbed:
                {
                    KanaEditAction? actionToRun = activeAction;
                    if (actionToRun.HasValue && actionToRun.Value != KanaEditAction.ClearAll)
                    {
                        if (inputOperationGate.TryConsumeForCommit(opId, data.isTracked))
                        {
                            TransitionToReady();
                            LogDiag($"Op#{opId} Execute edit action: {actionToRun.Value}");
                            ExecuteEditAction(actionToRun.Value);
                        }
                        else
                        {
                            TransitionToReady();
                        }
                    }
                    else
                    {
                        inputOperationGate.CancelOperation();
                        if (state != KanaInputState.Hidden && state != KanaInputState.Closing)
                            TransitionToReady();
                    }
                }
                break;
        }
    }

    private void HandleFlickSelectingRelease(long opId, bool isTracked)
    {
        // 1. 展開後、意図的な移動をせずに最初のRelease → 文字は確定せず、サブリングを表示したまま直接選択待ちへ
        if (!hasIntentionalFlickMove)
        {
            inputOperationGate.CancelOperation();
            LogDiag($"Op#{opId} SubRing kept open for direct selection (released without intentional move)");
            TransitionToSubRingWaiting();
            return;
        }

        // 2. 意図的な移動後：最後の安定状態（Releaseフレームの座標で再判定しない）に応じて確定・取消・待機
        if (currentSubRingHit.IsCandidate)
        {
            string commitChar = currentSubRingHit.Character;
            KanaFlickDirection commitDir = currentSubRingHit.Direction;
            if (inputOperationGate.TryConsumeForCommit(opId, isTracked))
            {
                TransitionToReady();
                CommitCharacter(commitChar, opId, $"continuous_{commitDir}");
            }
            else
            {
                TransitionToReady();
            }
            return;
        }

        if (currentSubRingHit.IsCancelOutside)
        {
            inputOperationGate.CancelOperation();
            LogDiag($"Op#{opId} Continuous flick cancelled in outside area");
            TransitionToReady();
            return;
        }

        // 候補間の隙間・未割当候補上で離した場合：誤確定も意図しない取消もせず待機へ
        inputOperationGate.CancelOperation();
        LogDiag($"Op#{opId} Continuous flick released on gap/unassigned; staying in SubRingWaiting");
        TransitionToSubRingWaiting();
    }

    private void HandleHandStateUpdated(KISHandState handState)
    {
        if (!IsKeyboardVisible())
            return;

        // 1. 回転担当手の状態更新（独立管理）
        if (IsRotationAvailable() && handState.hand == effectiveRotationHand)
        {
            if (!handState.isTracked)
            {
                rotationHandGuard.RequireOpenHandAfterTrackingLoss();
                if (state == KanaInputState.RingRotating)
                {
                    rotationLogic.StopImmediately();
                    LogDiag("Rotation tracking lost; stopping rotation");
                    TransitionToReady();
                }
                return;
            }

            rotationHandGuard.UpdateHandState(Time.time, true, handState.isGrabbing);

            if (state == KanaInputState.RingRotating && handState.isGrabbing)
            {
                Vector3 cursorWorld = ResolvePointerWorldPosition(effectiveRotationHand, handState.position);
                Vector2 handLocal = ConvertHandWorldToKeyboardLocal(cursorWorld);
                if (rotationLogic.UpdateDrag(
                        handLocal,
                        Vector2.zero,
                        Time.deltaTime,
                        rotationAngleThreshold,
                        rotationMultiplier,
                        rotationCenterDeadRadius) && ringLayout != null)
                {
                    ringLayout.ApplyRowRingRotation(rotationLogic.CurrentAngleDeg);
                }
            }
            return;
        }

        // 2. 文字・編集担当手の状態更新（独立管理）
        if (handState.hand != effectiveInputHand)
            return;

        if (!handState.isTracked)
        {
            inputHandGuard.RequireOpenHandAfterTrackingLoss();
            inputOperationGate.CancelOperation();
            ClearHoverTarget();
            if (state == KanaInputState.RowGrabbed ||
                state == KanaInputState.ActionGrabbed ||
                IsSubRingOpenState())
            {
                LogDiag($"Op#{activeOperationId} Input hand tracking lost during state={state}; cancelling");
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

        if (state == KanaInputState.Ready || state == KanaInputState.AwaitRelease)
        {
            if (!handState.isGrabbing)
            {
                KanaHitTarget nextHover = EvaluateHitTest(inputLocal, currentHoverTarget);
                UpdateHoverTarget(nextHover);
            }
            else
            {
                ClearHoverTarget();
            }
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

    private void PollGuardUnlock(KISHand hand, ref KanaSummonGuard guard)
    {
        if (guard.IsUnlocked || kisManager == null)
            return;

        if (kisManager.TryGetHandState(hand, out KISHandState handState))
            guard.UpdateHandState(Time.time, handState.isTracked, handState.isGrabbing);
    }

    private void EnterShownState()
    {
        ClearRuntimeSelections();
        ClearHoverTarget();
        rotationLogic.StopImmediately();
        SetSubRingVisible(false);

        inputHandGuard.Begin(Time.time, summonInputCooldown);
        rotationHandGuard.Begin(Time.time, summonInputCooldown);
        inputOperationGate.Reset();
        state = KanaInputState.AwaitRelease;
        SetActionKeysInteractable(false);

        RefreshRowKeyVisuals();
        RefreshActionKeyVisuals();
        LogDiag($"Keyboard shown: inputHand={effectiveInputHand}, rotationHand={effectiveRotationHand}, cooldown={summonInputCooldown:F2}s");
    }

    private void TransitionToReady()
    {
        SetSubRingVisible(false);
        ClearRuntimeSelections();
        state = KanaInputState.Ready;
        SetActionKeysInteractable(true);
        RefreshRowKeyVisuals();
        RefreshActionKeyVisuals();
    }

    private void TransitionToSubRingWaiting()
    {
        activeOperationId = 0;
        hasIntentionalFlickMove = false;
        currentSubRingHit = KanaSubRingHitResult.None;
        lastStableSubRingCandidate = KanaSubRingHitResult.None;
        lastStableSubRingCandidateTime = -10f;
        selectedCharacter = null;

        state = KanaInputState.SubRingWaiting;
        SetSubRingVisible(true);
        SetActionKeysInteractable(false);
        RefreshRowKeyVisuals();
        RefreshCandidateSelectionFeedback();
    }

    private void CancelInputOperation()
    {
        SetSubRingVisible(false);
        ClearRuntimeSelections();
        ClearHoverTarget();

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
        ClearHoverTarget();
        rotationLogic.Reset(0f);
        if (ringLayout != null)
            ringLayout.ApplyRowRingRotation(0f);

        inputHandGuard.Reset();
        rotationHandGuard.Reset();
        inputOperationGate.Reset();
        state = KanaInputState.Hidden;

        foreach (KanaRowTrigger trigger in rowTriggerMap.Values)
            trigger?.ClearHoverState();
        foreach (KanaActionKeyTrigger trigger in actionTriggerMap.Values)
            trigger?.ClearHoverState();
    }

    private void ClearRuntimeSelections()
    {
        activeOperationId = 0;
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
        ClearCandidateSelectionFeedback();
    }

    private void UpdateHoverTarget(KanaHitTarget nextTarget)
    {
        bool changed = !currentHoverTarget.SameTarget(nextTarget);
        currentHoverTarget = nextTarget;

        if (nextTarget.IsValid)
        {
            lastStableHoverTarget = nextTarget;
            lastStableHoverTime = Time.time;
        }

        if (changed)
        {
            RefreshRowKeyVisuals();
            RefreshActionKeyVisuals();
        }
    }

    private void ClearHoverTarget()
    {
        currentHoverTarget = KanaHitTarget.None;
        lastStableHoverTarget = KanaHitTarget.None;
        lastStableHoverTime = -10f;
    }

    private KanaHitTarget EvaluateHitTest(Vector2 pointerKeyboardLocal, KanaHitTarget previousTarget)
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

        IReadOnlyList<KanaActionKeyTrigger> actions = ringLayout.ActionTriggers;
        for (int i = 0; i < actions.Count; i++)
        {
            KanaActionKeyTrigger act = actions[i];
            if (act == null || !act.gameObject.activeInHierarchy || !act.IsInteractable)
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

    /// <summary>
    /// 現在表示中の各KanaCharacterViewの実際のRectTransformから、
    /// サブリング親の共通ローカル座標系で候補キー（中央含む）と外側取消領域を判定します。
    /// </summary>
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

        // 入力欄領域は取消専用領域として占有しない
        if (keyboardPresenter != null &&
            keyboardPresenter.TryGetActiveInputFieldBoundsInRect(subParent, out Rect inputRect) &&
            inputRect.Contains(subParentLocal))
        {
            return true;
        }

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
        RefreshRowKeyVisuals();

        string centerCh = activeRowEntry.GetCharacter(KanaFlickDirection.Center);
        selectedDirection = KanaFlickDirection.Center;
        selectedCharacter = centerCh;
        currentSubRingHit = !string.IsNullOrEmpty(centerCh)
            ? KanaSubRingHitResult.ForCandidate(KanaFlickDirection.Center, centerCh, 0f)
            : KanaSubRingHitResult.None;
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
        }
        else
        {
            selectedCharacter = null;
        }

        RefreshCandidateSelectionFeedback();
    }

    private void UpdateClearAllHold()
    {
        KanaHitTarget current = EvaluateHitTest(lastTrackedInputHandLocal, KanaHitTarget.ForAction(KanaEditAction.ClearAll));
        if (current.Kind != KanaHitTargetKind.Action || current.Action != KanaEditAction.ClearAll)
        {
            inputOperationGate.CancelOperation();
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
            if (inputOperationGate.TryConsumeForCommit(opId, true))
            {
                inputHandGuard.RequireOpenHandAfterTrackingLoss();
                CancelInputOperation();
                LogDiag($"Op#{opId} ClearAll executed after hold");
                ExecuteEditAction(KanaEditAction.ClearAll);
            }
        }
    }

    private void ExecuteEditAction(KanaEditAction action)
    {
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
                break;

            case KanaEditAction.Dakuten:
                textInputController?.ToggleDakuten();
                PlaySE(confirmSEKey);
                break;

            case KanaEditAction.SmallKana:
                textInputController?.ToggleSmallKana();
                PlaySE(confirmSEKey);
                break;

            case KanaEditAction.Space:
                textInputController?.InsertSpace();
                PlaySE(confirmSEKey);
                break;

            case KanaEditAction.NewLine:
                textInputController?.InsertNewLine();
                PlaySE(confirmSEKey);
                break;

            case KanaEditAction.Touten:
                textInputController?.InsertText("、");
                PlaySE(confirmSEKey);
                break;

            case KanaEditAction.Kuten:
                textInputController?.InsertText("。");
                PlaySE(confirmSEKey);
                break;

            case KanaEditAction.ClearAll:
                textInputController?.ClearText();
                PlaySE(confirmSEKey);
                break;
        }
    }

    private void CommitCharacter(string character, long opId, string reason)
    {
        if (string.IsNullOrEmpty(character))
        {
            LogDiag($"Op#{opId} Commit skipped (empty/invalid candidate, reason={reason})");
            return;
        }

        int beforeLen = textInputController != null && textInputController.InputField != null && textInputController.InputField.text != null
            ? textInputController.InputField.text.Length
            : -1;

        textInputController?.InsertText(character);

        int afterLen = textInputController != null && textInputController.InputField != null && textInputController.InputField.text != null
            ? textInputController.InputField.text.Length
            : -1;

        LogDiag($"Op#{opId} Committed (reason={reason}, hand={effectiveInputHand}, len={beforeLen}->{afterLen})");
        PlaySE(confirmSEKey);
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
        bool selectingRow = state == KanaInputState.RowGrabbed || IsSubRingOpenState();
        bool inputLocked = !inputHandGuard.IsUnlocked;

        foreach (KeyValuePair<KanaRow, KanaRowTrigger> pair in rowTriggerMap)
        {
            KanaRowTrigger trigger = pair.Value;
            if (trigger == null)
                continue;

            bool isActiveRow = selectingRow && selectedRow.HasValue && pair.Key == selectedRow.Value;
            bool isDimmed = (selectingRow && !isActiveRow) || inputLocked;
            bool isHovered = (state == KanaInputState.Ready || state == KanaInputState.AwaitRelease) &&
                             currentHoverTarget.Kind == KanaHitTargetKind.Row &&
                             currentHoverTarget.Row == pair.Key;

            trigger.SetVisualState(isHovered, isActiveRow, isDimmed);
        }
    }

    private void RefreshActionKeyVisuals()
    {
        foreach (KeyValuePair<KanaEditAction, KanaActionKeyTrigger> pair in actionTriggerMap)
        {
            KanaActionKeyTrigger trigger = pair.Value;
            if (trigger == null)
                continue;

            bool isPressed = state == KanaInputState.ActionGrabbed && activeAction.HasValue && pair.Key == activeAction.Value;
            bool isHovered = isPressed ||
                             ((state == KanaInputState.Ready || state == KanaInputState.AwaitRelease) &&
                              currentHoverTarget.Kind == KanaHitTargetKind.Action &&
                              currentHoverTarget.Action == pair.Key);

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
            Vector3 handWorld = keyboardPresenter.KeyboardRect.TransformPoint(
                new Vector3(lastTrackedInputHandLocal.x, lastTrackedInputHandLocal.y, 0f));
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(handWorld, 4f);
        }
    }
}
