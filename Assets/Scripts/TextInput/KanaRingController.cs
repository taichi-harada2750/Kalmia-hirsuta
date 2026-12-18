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
    Closing = 6
}

/// <summary>
/// KISのイベントとローカル状態機械を用いて、10行かなリングのフリック入力と
/// 編集操作（削除・濁点・小文字・空白・改行・句読点・全消去・閉じる）を一元管理します。
/// </summary>
public class KanaRingController : MonoBehaviour
{
    [Header("KIS")]
    [SerializeField] private UnityUIOutputAdapter kisAdapter;
    [SerializeField] private KISManager kisManager;
    [SerializeField] private KISHand inputHand = KISHand.Right;

    [Header("Keyboard")]
    [SerializeField] private KanaKeyboardPresenter keyboardPresenter;
    [SerializeField] private TextInputController textInputController;
    [SerializeField] private KanaRingLayout ringLayout;

    [Header("Kana Table (Externalizable)")]
    [SerializeField] private KanaRowEntry[] kanaRows;

    [Header("Sub Ring & Flick Tuning")]
    [Tooltip("行を掴んでからサブリングを展開するまでの短い猶予時間（秒）。展開前に正常Releaseした場合は中央文字を確定します。")]
    [SerializeField] private float subRingExpandDelay = 0.15f;
    [Tooltip("Grab開始位置（Canvasローカル座標）からこの距離未満なら中央文字を選択します。")]
    [SerializeField] private float deadZone = 22f;
    [Tooltip("中央へ復帰する際の距離ヒステリシス（Canvasローカル単位）。")]
    [SerializeField] private float deadZoneHysteresis = 5f;
    [Tooltip("象限境界でのチラつきを防ぐ角度ヒステリシス（度）。")]
    [SerializeField] private float angleHysteresisDeg = 10f;
    [Tooltip("trueの場合、サブリングをメインリング中央に展開し他行を弱調します。falseの場合は掴んだ行キー位置に展開します。")]
    [SerializeField] private bool subRingAtCenter = true;

    [Header("Edit Action Tuning")]
    [Tooltip("全消去キーの誤操作防止用長押し時間（秒）。")]
    [SerializeField] private float clearAllHoldDuration = 0.8f;

    [Header("Audio (Optional)")]
    [SerializeField] private string confirmSEKey = "click";

    private readonly Dictionary<KanaRow, HashSet<KISHand>> hoveredHandsByRow =
        new Dictionary<KanaRow, HashSet<KISHand>>();
    private readonly Dictionary<KanaEditAction, HashSet<KISHand>> hoveredHandsByAction =
        new Dictionary<KanaEditAction, HashSet<KISHand>>();

    private readonly Dictionary<KanaRow, KanaRowTrigger> rowTriggerMap =
        new Dictionary<KanaRow, KanaRowTrigger>();
    private readonly Dictionary<KanaEditAction, KanaActionKeyTrigger> actionTriggerMap =
        new Dictionary<KanaEditAction, KanaActionKeyTrigger>();

    private KanaInputState state = KanaInputState.Hidden;
    private Vector2 grabStartLocalPosition;
    private float grabStartTime;
    private KanaRow? selectedRow;
    private KanaRowEntry activeRowEntry;
    private KanaFlickDirection selectedDirection = KanaFlickDirection.Center;
    private string selectedCharacter;
    private KanaEditAction? activeAction;
    private bool awaitingOpenHandAfterTrackingLoss;
    private bool subscribed;

    public KanaInputState State => state;
    public KanaFlickDirection SelectedDirection => selectedDirection;
    public string SelectedCharacter => selectedCharacter;
    public bool SubRingAtCenter => subRingAtCenter;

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
    }

    /// <summary>
    /// KanaRowTriggerからのHover通知。入力状態の判定はここでは行いません。
    /// </summary>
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

        if (hand == inputHand && state == KanaInputState.Ready)
            RefreshRowKeyVisuals();
    }

    /// <summary>
    /// KanaActionKeyTriggerからのHover通知。
    /// </summary>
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

        if (hand == inputHand && state == KanaInputState.Ready)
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
        if (data.hand != inputHand || !data.isTracked || !IsKeyboardVisible())
            return;

        if (awaitingOpenHandAfterTrackingLoss || state != KanaInputState.Ready)
            return;

        // 1. 行キーにHoverしている場合は行をロックしてRowGrabbedへ
        if (TryGetHoveredRow(inputHand, out KanaRow hoveredRow) &&
            KanaTable.TryFindRow(kanaRows, hoveredRow, out KanaRowEntry entry))
        {
            selectedRow = hoveredRow;
            activeRowEntry = entry;
            selectedDirection = KanaFlickDirection.Center;
            selectedCharacter = entry.GetCharacter(KanaFlickDirection.Center);
            grabStartLocalPosition = ConvertHandWorldToLocal(data.position);
            grabStartTime = Time.time;
            state = KanaInputState.RowGrabbed;

            SetActionKeysInteractable(false);
            RefreshRowKeyVisuals();
            return;
        }

        // 2. 編集キーまたは閉じるキーにHoverしている場合はActionGrabbedへ
        if (TryGetHoveredAction(inputHand, out KanaEditAction hoveredAction))
        {
            activeAction = hoveredAction;
            grabStartTime = Time.time;
            state = KanaInputState.ActionGrabbed;
            RefreshActionKeyVisuals();
        }
    }

    private void HandleRelease(HandData data)
    {
        if (data.hand != inputHand)
            return;

        // トラッキング消失に伴うReleaseイベントでは絶対に確定せずキャンセルする
        if (!data.isTracked)
        {
            awaitingOpenHandAfterTrackingLoss = true;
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
                awaitingOpenHandAfterTrackingLoss = false;
                TransitionToReady();
                break;

            case KanaInputState.RowGrabbed:
                // 展開猶予前の正常Releaseは中央文字を確定
                CommitCharacter(activeRowEntry.GetCharacter(KanaFlickDirection.Center));
                TransitionToReady();
                break;

            case KanaInputState.FlickSelecting:
                // Release直前の最新座標で選択を更新し、有効候補のみ1回確定
                UpdateFlickSelection(data.position);
                CommitCharacter(selectedCharacter);
                TransitionToReady();
                break;

            case KanaInputState.ActionGrabbed:
                KanaEditAction? actionToRun = activeAction;
                if (actionToRun.HasValue && actionToRun.Value != KanaEditAction.ClearAll)
                {
                    ExecuteEditAction(actionToRun.Value);
                }
                if (state != KanaInputState.Hidden && state != KanaInputState.Closing)
                    TransitionToReady();
                break;
        }
    }

    private void HandleHandStateUpdated(KISHandState handState)
    {
        if (handState.hand != inputHand)
            return;

        if (!handState.isTracked)
        {
            awaitingOpenHandAfterTrackingLoss = true;
            if (IsKeyboardVisible())
                CancelActiveOperation(requireOpenHand: true);
            return;
        }

        if (!IsKeyboardVisible())
            return;

        // トラッキング復帰後または召喚直後は、開いた手を確認するまで新規入力を許可しない
        if (awaitingOpenHandAfterTrackingLoss || state == KanaInputState.AwaitRelease)
        {
            if (!handState.isGrabbing)
            {
                awaitingOpenHandAfterTrackingLoss = false;
                TransitionToReady();
            }
            return;
        }

        if (state == KanaInputState.FlickSelecting && handState.isGrabbing)
        {
            UpdateFlickSelection(handState.position);
        }
    }

    private void EnterShownState()
    {
        ClearRuntimeSelections();
        SetSubRingVisible(false);

        bool handCurrentlyGrabbing = false;
        if (kisManager != null && kisManager.TryGetHandState(inputHand, out KISHandState handState))
        {
            handCurrentlyGrabbing = handState.isGrabbing || !handState.isTracked;
        }

        if (handCurrentlyGrabbing)
        {
            state = KanaInputState.AwaitRelease;
            SetActionKeysInteractable(false);
        }
        else
        {
            TransitionToReady();
        }

        RefreshRowKeyVisuals();
        RefreshActionKeyVisuals();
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
        hoveredHandsByRow.Clear();
        hoveredHandsByAction.Clear();
        awaitingOpenHandAfterTrackingLoss = false;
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
        grabStartTime = 0f;
        ClearCandidateSelectionFeedback();
    }

    private void ExpandSubRingForSelectedRow()
    {
        if (!selectedRow.HasValue)
            return;

        state = KanaInputState.FlickSelecting;
        ConfigureSubRingForRow(activeRowEntry);
        PositionSubRing(selectedRow.Value);
        SetSubRingVisible(true);
        SetActionKeysInteractable(false);
        RefreshRowKeyVisuals();

        if (kisManager != null && kisManager.TryGetHandState(inputHand, out KISHandState handState) && handState.isTracked)
            UpdateFlickSelection(handState.position);
        else
            RefreshCandidateSelectionFeedback();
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

    private void PositionSubRing(KanaRow row)
    {
        if (ringLayout == null || ringLayout.SubRingContainer == null)
            return;

        if (subRingAtCenter)
        {
            ringLayout.SubRingContainer.anchoredPosition = Vector2.zero;
            return;
        }

        if (rowTriggerMap.TryGetValue(row, out KanaRowTrigger trigger) && trigger != null)
        {
            RectTransform rowRt = trigger.GetComponent<RectTransform>();
            ringLayout.SubRingContainer.anchoredPosition = rowRt != null ? rowRt.anchoredPosition : Vector2.zero;
        }
    }

    private void UpdateFlickSelection(Vector3 currentWorldPosition)
    {
        if (state != KanaInputState.FlickSelecting || !selectedRow.HasValue)
            return;

        Vector2 currentLocal = ConvertHandWorldToLocal(currentWorldPosition);
        Vector2 delta = currentLocal - grabStartLocalPosition;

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

    private void UpdateClearAllHold()
    {
        if (!IsActionHovered(KanaEditAction.ClearAll, inputHand))
        {
            // カーソルが外れたらキャンセル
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
            // 連続発火を防ぐためRelease待ちへ
            CancelActiveOperation(requireOpenHand: true);
        }
    }

    private void ExecuteEditAction(KanaEditAction action)
    {
        switch (action)
        {
            case KanaEditAction.Close:
                state = KanaInputState.Closing;
                PlayConfirmSE();
                keyboardPresenter?.Hide();
                break;

            case KanaEditAction.Backspace:
                textInputController?.Backspace();
                PlayConfirmSE();
                break;

            case KanaEditAction.Dakuten:
                textInputController?.ToggleDakuten();
                PlayConfirmSE();
                break;

            case KanaEditAction.SmallKana:
                textInputController?.ToggleSmallKana();
                PlayConfirmSE();
                break;

            case KanaEditAction.Space:
                textInputController?.InsertSpace();
                PlayConfirmSE();
                break;

            case KanaEditAction.NewLine:
                textInputController?.InsertNewLine();
                PlayConfirmSE();
                break;

            case KanaEditAction.Touten:
                textInputController?.InsertText("、");
                PlayConfirmSE();
                break;

            case KanaEditAction.Kuten:
                textInputController?.InsertText("。");
                PlayConfirmSE();
                break;

            case KanaEditAction.ClearAll:
                textInputController?.ClearText();
                PlayConfirmSE();
                break;
        }
    }

    private void CommitCharacter(string character)
    {
        if (string.IsNullOrEmpty(character))
            return;

        textInputController?.InsertText(character);
        PlayConfirmSE();
    }

    private void PlayConfirmSE()
    {
        if (!string.IsNullOrEmpty(confirmSEKey) && SoundManager.Instance != null)
            SoundManager.Instance.PlaySE(confirmSEKey);
    }

    private Vector2 ConvertHandWorldToLocal(Vector3 worldPosition)
    {
        if (keyboardPresenter != null &&
            keyboardPresenter.TryWorldToKeyboardLocal(worldPosition, out Vector2 localPos))
        {
            return localPos;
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
        bool hideOthers = state == KanaInputState.FlickSelecting && subRingAtCenter;

        foreach (KeyValuePair<KanaRow, KanaRowTrigger> pair in rowTriggerMap)
        {
            KanaRowTrigger trigger = pair.Value;
            if (trigger == null)
                continue;

            bool isActiveRow = selectingRow && selectedRow.HasValue && pair.Key == selectedRow.Value;
            bool isDimmed = (selectingRow && !isActiveRow) || state == KanaInputState.AwaitRelease || hideOthers;
            bool isHovered = state == KanaInputState.Ready && trigger.IsHovering(inputHand);

            trigger.SetVisualState(isHovered, isActiveRow && !hideOthers, isDimmed);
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
            bool isHovered = (state == KanaInputState.Ready || isPressed) && trigger.IsHovering(inputHand);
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
}
