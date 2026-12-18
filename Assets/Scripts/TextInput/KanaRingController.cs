using System.Collections.Generic;
using UnityEngine;
using KIS.Core;
using KIS.Output;

/// <summary>
/// かな文字盤の入力状態機械を表します。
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
    Closing = 7
}

/// <summary>
/// KISのイベントとローカル状態機械を用いて、10行かなリングのフリック入力・
/// メインリング回転・編集操作を一元管理します。
/// </summary>
public class KanaRingController : MonoBehaviour
{
    [Header("KIS")]
    [SerializeField] private UnityUIOutputAdapter kisAdapter;
    [SerializeField] private KISManager kisManager;
    [Tooltip("AnyHandSessionLock: 召喚した手をセッション操作手としてロック。FixedHand: 下のinputHandのみ使用。")]
    [SerializeField] private KanaHandSelectionMode handSelectionMode = KanaHandSelectionMode.AnyHandSessionLock;
    [SerializeField] private KISHand inputHand = KISHand.Right;

    [Header("Keyboard")]
    [SerializeField] private KanaKeyboardPresenter keyboardPresenter;
    [SerializeField] private TextInputController textInputController;
    [SerializeField] private KanaRingLayout ringLayout;

    [Header("Kana Table (Externalizable)")]
    [SerializeField] private KanaRowEntry[] kanaRows;

    [Header("Summon Safety")]
    [Tooltip("召喚完了フレームからの入力禁止時間（秒）。時間経過かつ追跡中の開いた手を確認後の新規Grabから操作を許可します。")]
    [SerializeField] private float summonInputCooldown = 0.5f;

    [Header("Sub Ring & Flick Tuning")]
    [Tooltip("行を掴んでからサブリングを展開するまでの短い猶予時間（秒）。展開前に正常Releaseした場合は中央文字を確定します。")]
    [SerializeField] private float subRingExpandDelay = 0.15f;
    [Tooltip("サブリング中心（サブリング親のローカル座標）からこの距離未満なら中央文字を選択します。")]
    [SerializeField] private float deadZone = 20f;
    [Tooltip("中央へ復帰する際の距離ヒステリシス（ローカル単位）。")]
    [SerializeField] private float deadZoneHysteresis = 5f;
    [Tooltip("象限境界でのチラつきを防ぐ角度ヒステリシス（度）。")]
    [SerializeField] private float angleHysteresisDeg = 10f;

    [Header("Main Ring Rotation (RingScrollController_Angular Style)")]
    [SerializeField] private bool enableRingRotation = true;
    [SerializeField] private float rotationAngleThreshold = 1.5f;
    [SerializeField] private float rotationMultiplier = 1.2f;
    [SerializeField] private float rotationDamping = 6f;
    [SerializeField] private float rotationOuterMargin = 40f;
    [SerializeField] private string scrollSEKey = "scroll";

    [Header("Edit Action Tuning")]
    [Tooltip("全消去キーの誤操作防止用長押し時間（秒）。")]
    [SerializeField] private float clearAllHoldDuration = 0.8f;

    [Header("Audio (Optional)")]
    [SerializeField] private string confirmSEKey = "click";

    [Header("Diagnostics (Default OFF)")]
    [SerializeField] private bool enableDiagnosticLogs = false;
    [SerializeField] private bool showDebugGizmos = false;

    private readonly Dictionary<KanaRow, HashSet<KISHand>> hoveredHandsByRow =
        new Dictionary<KanaRow, HashSet<KISHand>>();
    private readonly Dictionary<KanaEditAction, HashSet<KISHand>> hoveredHandsByAction =
        new Dictionary<KanaEditAction, HashSet<KISHand>>();

    private readonly Dictionary<KanaRow, KanaRowTrigger> rowTriggerMap =
        new Dictionary<KanaRow, KanaRowTrigger>();
    private readonly Dictionary<KanaEditAction, KanaActionKeyTrigger> actionTriggerMap =
        new Dictionary<KanaEditAction, KanaActionKeyTrigger>();

    private KanaInputState state = KanaInputState.Hidden;
    private KISHand? activeSessionHand;
    private KanaSummonGuard summonGuard;
    private KanaRingRotationLogic rotationLogic;

    private Vector2 grabStartLocalPosition;
    private Vector2 flickOriginLocalPosition;
    private Vector2 lastTrackedHandLocalPosition;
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
    public KISHand EffectiveHand => GetEffectiveHand();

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
        activeSessionHand = hand;
        LogDiag($"Session hand locked to {hand} (mode={handSelectionMode})");
    }

    private KISHand GetEffectiveHand()
    {
        if (handSelectionMode == KanaHandSelectionMode.AnyHandSessionLock && activeSessionHand.HasValue)
            return activeSessionHand.Value;
        return inputHand;
    }

    private void Awake()
    {
        EnsureDefaultRows();
        ResolveReferences();
        EnsureLayoutAndMappings();
        ResetToHiddenState();
    }

    private void OnEnable()
    {
        EnsureDefaultRows();
        ResolveReferences();
        EnsureLayoutAndMappings();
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

        // 召喚クールダウン中・復帰待機中にKISHandState更新をポーリング補助（時間経過のみで解禁判定）
        if (state == KanaInputState.AwaitRelease && kisManager != null &&
            kisManager.TryGetHandState(GetEffectiveHand(), out KISHandState handState))
        {
            if (summonGuard.UpdateHandState(Time.time, handState.isTracked, handState.isGrabbing))
            {
                LogDiag($"Summon guard unlocked for hand={GetEffectiveHand()}");
                TransitionToReady();
            }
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
        else if (enableRingRotation && state == KanaInputState.Ready && rotationLogic.HasInertia)
        {
            if (rotationLogic.UpdateInertia(Time.deltaTime, rotationDamping) && ringLayout != null)
            {
                ringLayout.ApplyRowRingRotation(rotationLogic.CurrentAngleDeg);
            }
        }
    }

    public void SetRowHover(KanaRow row, KISHand hand, bool isHovering)
    {
        if (!hoveredHandsByRow.TryGetValue(row, out HashSet<KISHand> hands))
        {
            hands = new HashSet<KISHand>();
            hoveredHandsByRow.Add(row, hands);
        }

        if (isHovering)
            hands.Add(hand);
        else
            hands.Remove(hand);

        if (hand == GetEffectiveHand() && (state == KanaInputState.Ready || state == KanaInputState.AwaitRelease))
            RefreshRowKeyVisuals();
    }

    public void SetActionHover(KanaEditAction action, KISHand hand, bool isHovering)
    {
        if (!hoveredHandsByAction.TryGetValue(action, out HashSet<KISHand> hands))
        {
            hands = new HashSet<KISHand>();
            hoveredHandsByAction.Add(action, hands);
        }

        if (isHovering)
            hands.Add(hand);
        else
            hands.Remove(hand);

        if (hand == GetEffectiveHand() && (state == KanaInputState.Ready || state == KanaInputState.AwaitRelease))
            RefreshActionKeyVisuals();
    }

    private void HandleKeyboardShown()
    {
        EnsureLayoutAndMappings();
        EnterShownState();
    }

    private void HandleKeyboardHidden()
    {
        ResetToHiddenState();
    }

    private void HandleGrab(HandData data)
    {
        KISHand effectiveHand = GetEffectiveHand();
        if (data.hand != effectiveHand)
        {
            LogDiag($"Grab ignored: wrong hand={data.hand}, expected={effectiveHand}");
            return;
        }

        if (!IsKeyboardVisible())
            return;

        if (!summonGuard.CanAcceptNewGrab(Time.time, data.isTracked))
        {
            LogDiag($"Grab ignored: summonGuard locked (state={state}, tracked={data.isTracked})");
            return;
        }

        if (state != KanaInputState.Ready)
        {
            LogDiag($"Grab ignored: state={state}");
            return;
        }

        // 慣性回転中にGrabされた場合はまず回転を止め、誤選択を防ぐため新規Grab待ちへ
        if (rotationLogic.HasInertia)
        {
            rotationLogic.StopImmediately();
            summonGuard.RequireOpenHandAfterTrackingLoss();
            state = KanaInputState.AwaitRelease;
            SetActionKeysInteractable(false);
            RefreshRowKeyVisuals();
            LogDiag("Grab stopped ring inertia; awaiting open hand before next input");
            return;
        }

        Vector2 handLocal = ConvertHandWorldToSubRingParentLocal(data.position);
        lastTrackedHandLocalPosition = handLocal;

        // 1. 行キーにHoverしている場合は行をロックしてRowGrabbedへ
        if (TryGetHoveredRow(effectiveHand, out KanaRow hoveredRow) &&
            KanaTable.TryFindRow(kanaRows, hoveredRow, out KanaRowEntry entry))
        {
            rotationLogic.StopImmediately();
            selectedRow = hoveredRow;
            activeRowEntry = entry;
            selectedDirection = KanaFlickDirection.Center;
            selectedCharacter = entry.GetCharacter(KanaFlickDirection.Center);
            grabStartLocalPosition = handLocal;
            flickOriginLocalPosition = handLocal;
            grabStartTime = Time.time;
            state = KanaInputState.RowGrabbed;

            SetActionKeysInteractable(false);
            RefreshRowKeyVisuals();
            LogDiag($"RowGrabbed: row={hoveredRow}, hand={effectiveHand}, localPos={handLocal}");
            return;
        }

        // 2. 編集キーまたは閉じるキーにHoverしている場合はActionGrabbedへ
        if (TryGetHoveredAction(effectiveHand, out KanaEditAction hoveredAction))
        {
            rotationLogic.StopImmediately();
            activeAction = hoveredAction;
            grabStartTime = Time.time;
            state = KanaInputState.ActionGrabbed;
            RefreshActionKeyVisuals();
            LogDiag($"ActionGrabbed: action={hoveredAction}, hand={effectiveHand}");
            return;
        }

        // 3. どのキーにも重なっていないリング領域ならメインリング回転を開始
        if (enableRingRotation && IsWithinRingRotationZone(handLocal))
        {
            rotationLogic.BeginDrag(handLocal);
            state = KanaInputState.RingRotating;
            SetActionKeysInteractable(false);
            PlaySE(scrollSEKey);
            LogDiag($"RingRotating started at localPos={handLocal}");
        }
    }

    private void HandleRelease(HandData data)
    {
        KISHand effectiveHand = GetEffectiveHand();
        if (data.hand != effectiveHand)
            return;

        // トラッキング消失に伴うReleaseイベントでは絶対に確定せずキャンセルする
        if (!data.isTracked)
        {
            LogDiag($"Release cancelled: untracked (state={state})");
            rotationLogic.StopImmediately();
            summonGuard.RequireOpenHandAfterTrackingLoss();
            CancelActiveOperation(requireOpenHand: true);
            return;
        }

        if (!IsKeyboardVisible())
        {
            ResetToHiddenState();
            return;
        }

        switch (state)
        {
            case KanaInputState.AwaitRelease:
                if (summonGuard.UpdateHandState(Time.time, true, false))
                {
                    LogDiag("AwaitRelease -> Ready on tracked Release");
                    TransitionToReady();
                }
                break;

            case KanaInputState.RowGrabbed:
                // 展開猶予前の正常Releaseは中央文字を確定
                string centerChar = activeRowEntry.GetCharacter(KanaFlickDirection.Center);
                LogDiag($"Commit (quick tap): '{centerChar}'");
                CommitCharacter(centerChar);
                TransitionToReady();
                break;

            case KanaInputState.FlickSelecting:
                // Releaseフレームの不安定な座標で再選択せず、追跡中に安定選択されていた最後の有効候補を一度だけ確定
                LogDiag($"Commit (flick): dir={selectedDirection}, char='{selectedCharacter}'");
                CommitCharacter(selectedCharacter);
                TransitionToReady();
                break;

            case KanaInputState.ActionGrabbed:
                KanaEditAction? actionToRun = activeAction;
                if (actionToRun.HasValue && actionToRun.Value != KanaEditAction.ClearAll)
                {
                    LogDiag($"Execute edit action: {actionToRun.Value}");
                    ExecuteEditAction(actionToRun.Value);
                }
                if (state != KanaInputState.Hidden && state != KanaInputState.Closing)
                    TransitionToReady();
                break;

            case KanaInputState.RingRotating:
                rotationLogic.EndDrag();
                LogDiag($"RingRotating ended (vel={rotationLogic.AngularVelocity:F1})");
                TransitionToReady();
                break;
        }
    }

    private void HandleHandStateUpdated(KISHandState handState)
    {
        KISHand effectiveHand = GetEffectiveHand();
        if (handState.hand != effectiveHand)
            return;

        if (!handState.isTracked)
        {
            rotationLogic.StopImmediately();
            summonGuard.RequireOpenHandAfterTrackingLoss();
            if (IsKeyboardVisible() && state != KanaInputState.AwaitRelease)
            {
                LogDiag($"Tracking lost during state={state}; cancelling and awaiting open hand");
                CancelActiveOperation(requireOpenHand: true);
            }
            return;
        }

        if (!IsKeyboardVisible())
            return;

        Vector2 handLocal = ConvertHandWorldToSubRingParentLocal(handState.position);
        lastTrackedHandLocalPosition = handLocal;

        if (state == KanaInputState.AwaitRelease)
        {
            if (summonGuard.UpdateHandState(Time.time, true, handState.isGrabbing))
            {
                LogDiag("AwaitRelease -> Ready (cooldown elapsed & tracked open hand)");
                TransitionToReady();
            }
            return;
        }

        if (state == KanaInputState.FlickSelecting && handState.isGrabbing)
        {
            UpdateFlickSelection(handLocal);
        }
        else if (state == KanaInputState.RingRotating && handState.isGrabbing)
        {
            if (rotationLogic.UpdateDrag(
                    handLocal,
                    Vector2.zero,
                    Time.deltaTime,
                    rotationAngleThreshold,
                    rotationMultiplier) && ringLayout != null)
            {
                ringLayout.ApplyRowRingRotation(rotationLogic.CurrentAngleDeg);
            }
        }
    }

    private void EnterShownState()
    {
        if (keyboardPresenter != null && keyboardPresenter.LastSummonHand.HasValue)
            activeSessionHand = keyboardPresenter.LastSummonHand.Value;

        ClearRuntimeSelections();
        rotationLogic.StopImmediately();
        SetSubRingVisible(false);

        // 召喚完了フレームから必ずクールダウン＋追跡中のOpenHand確認を要求
        summonGuard.Begin(Time.time, summonInputCooldown);
        state = KanaInputState.AwaitRelease;
        SetActionKeysInteractable(false);

        RefreshRowKeyVisuals();
        RefreshActionKeyVisuals();
        LogDiag($"Keyboard shown: hand={GetEffectiveHand()}, cooldown={summonInputCooldown:F2}s");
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

    private void CancelActiveOperation(bool requireOpenHand)
    {
        SetSubRingVisible(false);
        ClearRuntimeSelections();

        if (!IsKeyboardVisible())
        {
            state = KanaInputState.Hidden;
            return;
        }

        state = requireOpenHand ? KanaInputState.AwaitRelease : KanaInputState.Ready;
        SetActionKeysInteractable(!requireOpenHand);
        RefreshRowKeyVisuals();
        RefreshActionKeyVisuals();
    }

    private void ResetToHiddenState()
    {
        SetSubRingVisible(false);
        ClearRuntimeSelections();
        rotationLogic.Reset(0f);
        if (ringLayout != null)
            ringLayout.ApplyRowRingRotation(0f);

        hoveredHandsByRow.Clear();
        hoveredHandsByAction.Clear();
        summonGuard.Reset();
        activeSessionHand = null;
        state = KanaInputState.Hidden;

        foreach (KanaRowTrigger trigger in rowTriggerMap.Values)
            trigger?.ClearHoverState();
        foreach (KanaActionKeyTrigger trigger in actionTriggerMap.Values)
            trigger?.ClearHoverState();
    }

    private void ClearRuntimeSelections()
    {
        selectedRow = null;
        activeAction = null;
        selectedDirection = KanaFlickDirection.Center;
        selectedCharacter = null;
        grabStartLocalPosition = Vector2.zero;
        flickOriginLocalPosition = Vector2.zero;
        grabStartTime = 0f;
        ClearCandidateSelectionFeedback();
    }

    private void ExpandSubRingForSelectedRow()
    {
        if (!selectedRow.HasValue)
            return;

        rotationLogic.StopImmediately();
        state = KanaInputState.FlickSelecting;
        ConfigureSubRingForRow(activeRowEntry);

        // Grab成立時の手のローカル位置をサブリング中心とし、画面内クランプ後の位置を判定原点と完全統一する
        Vector2 subRingCenter = ComputeClampedSubRingCenter(grabStartLocalPosition);
        flickOriginLocalPosition = subRingCenter;

        if (ringLayout != null && ringLayout.SubRingContainer != null)
        {
            ringLayout.SubRingContainer.anchoredPosition = subRingCenter;
            ringLayout.SubRingContainer.localRotation = Quaternion.identity;
        }

        SetSubRingVisible(true);
        SetActionKeysInteractable(false);
        RefreshRowKeyVisuals();

        // 操作開始直後は中央からずれないよう、まず中央を基準にフィードバック表示する
        selectedDirection = KanaFlickDirection.Center;
        selectedCharacter = activeRowEntry.TryGetCharacter(KanaFlickDirection.Center, out string centerCh) ? centerCh : null;
        RefreshCandidateSelectionFeedback();

        LogDiag($"SubRing expanded: row={selectedRow.Value}, origin={flickOriginLocalPosition}");
    }

    private Vector2 ComputeClampedSubRingCenter(Vector2 desiredCenter)
    {
        if (ringLayout == null || ringLayout.SubRingContainer == null || keyboardPresenter == null)
            return desiredCenter;

        RectTransform subParent = ringLayout.SubRingContainer.parent as RectTransform;
        if (subParent == null || !keyboardPresenter.TryGetVisibleBoundsInRect(subParent, out Rect visibleBounds))
            return desiredCenter;

        float halfExtent = ringLayout.GetSubRingHalfExtent();
        float minX = visibleBounds.xMin + halfExtent;
        float maxX = visibleBounds.xMax - halfExtent;
        float minY = visibleBounds.yMin + halfExtent;
        float maxY = visibleBounds.yMax - halfExtent;

        float x = minX <= maxX ? Mathf.Clamp(desiredCenter.x, minX, maxX) : (minX + maxX) * 0.5f;
        float y = minY <= maxY ? Mathf.Clamp(desiredCenter.y, minY, maxY) : (minY + maxY) * 0.5f;
        return new Vector2(x, y);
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

    private void UpdateFlickSelection(Vector2 currentLocalPosition)
    {
        if (state != KanaInputState.FlickSelecting || !selectedRow.HasValue)
            return;

        Vector2 delta = currentLocalPosition - flickOriginLocalPosition;

        KanaFlickDirection nextDirection = KanaFlickDirectionResolver.Resolve(
            delta,
            selectedDirection,
            deadZone,
            deadZoneHysteresis,
            angleHysteresisDeg);

        selectedDirection = nextDirection;
        selectedCharacter = activeRowEntry.TryGetCharacter(nextDirection, out string ch) ? ch : null;
        RefreshCandidateSelectionFeedback();
    }

    private bool IsWithinRingRotationZone(Vector2 handLocal)
    {
        if (ringLayout == null)
            return false;

        float dist = handLocal.magnitude;
        float innerMin = ringLayout.CloseKeyDiameter * 0.5f + 4f;
        float outerMax = ringLayout.MainRingRadius + ringLayout.RowKeyDiameter * 0.5f + rotationOuterMargin;
        return dist >= innerMin && dist <= outerMax;
    }

    private void UpdateClearAllHold()
    {
        if (!IsActionHovered(KanaEditAction.ClearAll, GetEffectiveHand()))
        {
            TransitionToReady();
            return;
        }

        float duration = Mathf.Max(0.1f, clearAllHoldDuration);
        float progress = Mathf.Clamp01((Time.time - grabStartTime) / duration);
        if (actionTriggerMap.TryGetValue(KanaEditAction.ClearAll, out KanaActionKeyTrigger trigger) && trigger != null)
            trigger.SetVisualState(true, true, progress);

        if (progress >= 1f)
        {
            ExecuteEditAction(KanaEditAction.ClearAll);
            summonGuard.RequireOpenHandAfterTrackingLoss();
            CancelActiveOperation(requireOpenHand: true);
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

    private void CommitCharacter(string character)
    {
        if (string.IsNullOrEmpty(character))
            return;

        textInputController?.InsertText(character);
        PlaySE(confirmSEKey);
    }

    private void PlaySE(string key)
    {
        if (!string.IsNullOrEmpty(key) && SoundManager.Instance != null)
            SoundManager.Instance.PlaySE(key);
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

        if (keyboardPresenter != null &&
            keyboardPresenter.TryWorldToKeyboardLocal(worldPosition, out Vector2 kbLocal))
        {
            return kbLocal;
        }

        Vector3 inv = transform.InverseTransformPoint(worldPosition);
        return new Vector2(inv.x, inv.y);
    }

    private bool TryGetHoveredRow(KISHand hand, out KanaRow row)
    {
        foreach (KeyValuePair<KanaRow, KanaRowTrigger> pair in rowTriggerMap)
        {
            if (pair.Value != null && pair.Value.IsHovering(hand))
            {
                row = pair.Key;
                return true;
            }
        }

        foreach (KeyValuePair<KanaRow, HashSet<KISHand>> pair in hoveredHandsByRow)
        {
            if (pair.Value.Contains(hand))
            {
                row = pair.Key;
                return true;
            }
        }

        row = default;
        return false;
    }

    private bool TryGetHoveredAction(KISHand hand, out KanaEditAction action)
    {
        foreach (KeyValuePair<KanaEditAction, KanaActionKeyTrigger> pair in actionTriggerMap)
        {
            if (pair.Value != null && pair.Value.IsInteractable && pair.Value.IsHovering(hand))
            {
                action = pair.Key;
                return true;
            }
        }

        foreach (KeyValuePair<KanaEditAction, HashSet<KISHand>> pair in hoveredHandsByAction)
        {
            if (pair.Value.Contains(hand))
            {
                action = pair.Key;
                return true;
            }
        }

        action = default;
        return false;
    }

    private bool IsActionHovered(KanaEditAction action, KISHand hand)
    {
        if (actionTriggerMap.TryGetValue(action, out KanaActionKeyTrigger trigger) && trigger != null)
            return trigger.IsHovering(hand);

        return hoveredHandsByAction.TryGetValue(action, out HashSet<KISHand> hands) && hands.Contains(hand);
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
        bool selectingRow = state == KanaInputState.RowGrabbed || state == KanaInputState.FlickSelecting;
        KISHand effectiveHand = GetEffectiveHand();

        foreach (KeyValuePair<KanaRow, KanaRowTrigger> pair in rowTriggerMap)
        {
            KanaRowTrigger trigger = pair.Value;
            if (trigger == null)
                continue;

            bool isActiveRow = selectingRow && selectedRow.HasValue && pair.Key == selectedRow.Value;
            bool isDimmed = (selectingRow && !isActiveRow) || state == KanaInputState.AwaitRelease;
            bool isHovered = (state == KanaInputState.Ready || state == KanaInputState.AwaitRelease) &&
                             trigger.IsHovering(effectiveHand);

            trigger.SetVisualState(isHovered, isActiveRow, isDimmed);
        }
    }

    private void RefreshActionKeyVisuals()
    {
        KISHand effectiveHand = GetEffectiveHand();

        foreach (KeyValuePair<KanaEditAction, KanaActionKeyTrigger> pair in actionTriggerMap)
        {
            KanaActionKeyTrigger trigger = pair.Value;
            if (trigger == null)
                continue;

            bool isPressed = state == KanaInputState.ActionGrabbed && activeAction.HasValue && pair.Key == activeAction.Value;
            bool isHovered = (state == KanaInputState.Ready || isPressed) && trigger.IsHovering(effectiveHand);
            trigger.SetVisualState(isHovered, isPressed);
        }
    }

    private void RefreshCandidateSelectionFeedback()
    {
        if (ringLayout == null)
            return;

        IReadOnlyList<KanaCharacterView> views = ringLayout.CandidateViews;
        for (int i = 0; i < views.Count; i++)
        {
            KanaCharacterView view = views[i];
            if (view != null)
                view.SetSelected(view.HasCharacter && view.Direction == selectedDirection);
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
                views[i].SetSelected(false);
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
        if (!showDebugGizmos || state != KanaInputState.FlickSelecting || ringLayout == null || ringLayout.SubRingContainer == null)
            return;

        Transform parent = ringLayout.SubRingContainer.parent;
        if (parent == null)
            return;

        Vector3 originWorld = parent.TransformPoint(new Vector3(flickOriginLocalPosition.x, flickOriginLocalPosition.y, 0f));
        Vector3 handWorld = parent.TransformPoint(new Vector3(lastTrackedHandLocalPosition.x, lastTrackedHandLocalPosition.y, 0f));

        Gizmos.color = Color.green;
        Gizmos.DrawWireSphere(originWorld, 6f);
        Gizmos.color = Color.yellow;
        Gizmos.DrawLine(originWorld, handWorld);
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(handWorld, 4f);
    }
}
