using System.Collections.Generic;
using UnityEngine;
using KIS.Core;
using KIS.Output;

public enum KanaInputState
{
    Idle,
    Pressing,
    FlickSelecting
}

/// <summary>
/// KISのGrab/Hold/Releaseイベントを利用して、かな文字盤の行選択とフリック選択を管理します。
/// 現段階ではあ行だけを実装しています。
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
    [SerializeField] private KanaRowTrigger aRowTrigger;

    [Header("A Row Sub Ring")]
    [SerializeField] private GameObject subRingA;
    [SerializeField] private KanaCharacterView[] aCharacterViews;

    [Header("Flick")]
    [Tooltip("Grab開始位置からこの距離未満なら中央の「あ」を選択します。")]
    [SerializeField] private float deadZone = 0.05f;

    private readonly Dictionary<KanaRow, HashSet<KISHand>> hoveredHandsByRow =
        new Dictionary<KanaRow, HashSet<KISHand>>();

    private KanaInputState state = KanaInputState.Idle;
    private Vector3 grabStartPosition;
    private KanaRow? selectedRow;
    private string selectedCharacter;
    private bool subscribed;

    public KanaInputState State => state;
    public string SelectedCharacter => selectedCharacter;

    private void Awake()
    {
        ResolveReferences();
        SetSubRingVisible(false);
        ClearSelectionFeedback();
    }

    private void OnEnable()
    {
        ResolveReferences();
        Subscribe();
        CancelInput();
    }

    private void OnDisable()
    {
        Unsubscribe();
        CancelInput();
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
    }

    private void HandleGrab(HandData data)
    {
        if (data.hand != inputHand || state != KanaInputState.Idle ||
            !IsKeyboardVisible() || !IsRowHovered(KanaRow.A, data.hand))
        {
            return;
        }

        grabStartPosition = data.position;
        selectedRow = KanaRow.A;
        selectedCharacter = null;
        state = KanaInputState.Pressing;
    }

    private void HandleHold(HandData data)
    {
        if (data.hand != inputHand || state != KanaInputState.Pressing ||
            selectedRow != KanaRow.A || !IsKeyboardVisible())
        {
            return;
        }

        SetSubRingVisible(true);
        state = KanaInputState.FlickSelecting;
        UpdateSelectedCharacter(data.position);

        if (kisManager != null && kisManager.TryGetHandState(inputHand, out KISHandState handState))
            UpdateSelectedCharacter(handState.position);
    }

    private void HandleRelease(HandData data)
    {
        if (data.hand != inputHand)
            return;

        if (state == KanaInputState.FlickSelecting && IsKeyboardVisible())
        {
            // Releaseイベントに含まれる最新座標で確定直前に選択を更新する。
            UpdateSelectedCharacter(data.position);
            if (!string.IsNullOrEmpty(selectedCharacter))
                textInputController?.InsertText(selectedCharacter);
        }

        CancelInput();
    }

    private void HandleHandStateUpdated(KISHandState handState)
    {
        if (handState.hand != inputHand)
            return;

        if (!handState.isTracked)
        {
            CancelInput();
            return;
        }

        if (state == KanaInputState.FlickSelecting && handState.isGrabbing)
            UpdateSelectedCharacter(handState.position);
    }

    private void HandleKeyboardHidden()
    {
        CancelInput();
    }

    private void UpdateSelectedCharacter(Vector3 currentPosition)
    {
        if (state != KanaInputState.FlickSelecting || selectedRow != KanaRow.A)
            return;

        Vector3 delta = currentPosition - grabStartPosition;
        Vector2 delta2D = new Vector2(delta.x, delta.y);

        string nextCharacter;
        if (delta2D.magnitude < Mathf.Max(0f, deadZone))
        {
            nextCharacter = "あ";
        }
        else
        {
            // 各90度の象限を、サブリング上の右上・右下・左下・左上に対応させる。
            float angle = Mathf.Atan2(delta2D.y, delta2D.x) * Mathf.Rad2Deg;
            if (angle >= 0f && angle < 90f)
                nextCharacter = "い"; // 右上
            else if (angle >= -90f && angle < 0f)
                nextCharacter = "う"; // 右下
            else if (angle >= -180f && angle < -90f)
                nextCharacter = "え"; // 左下
            else
                nextCharacter = "お"; // 左上
        }

        if (selectedCharacter == nextCharacter)
            return;

        selectedCharacter = nextCharacter;
        RefreshSelectionFeedback();
    }

    private void CancelInput()
    {
        SetSubRingVisible(false);
        state = KanaInputState.Idle;
        selectedRow = null;
        selectedCharacter = null;
        grabStartPosition = Vector3.zero;
        ClearSelectionFeedback();
    }

    private bool IsRowHovered(KanaRow row, KISHand hand)
    {
        if (row == KanaRow.A && aRowTrigger != null)
            return aRowTrigger.IsHovering(hand);

        return hoveredHandsByRow.TryGetValue(row, out HashSet<KISHand> hands) &&
            hands.Contains(hand);
    }

    private bool IsKeyboardVisible()
    {
        return keyboardPresenter != null && keyboardPresenter.IsShown;
    }

    private void SetSubRingVisible(bool visible)
    {
        if (subRingA != null)
            subRingA.SetActive(visible);
    }

    private void RefreshSelectionFeedback()
    {
        if (aCharacterViews == null)
            return;

        foreach (KanaCharacterView view in aCharacterViews)
        {
            if (view != null)
                view.SetSelected(view.Character == selectedCharacter);
        }
    }

    private void ClearSelectionFeedback()
    {
        if (aCharacterViews == null)
            return;

        foreach (KanaCharacterView view in aCharacterViews)
        {
            if (view != null)
                view.SetSelected(false);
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
        if (textInputController == null)
            textInputController = FindObjectOfType<TextInputController>();
        if (aRowTrigger == null)
            aRowTrigger = GetComponentInChildren<KanaRowTrigger>(true);
        if ((aCharacterViews == null || aCharacterViews.Length == 0) && subRingA != null)
            aCharacterViews = subRingA.GetComponentsInChildren<KanaCharacterView>(true);
    }

    private void Subscribe()
    {
        if (subscribed)
            return;

        if (kisAdapter != null)
        {
            kisAdapter.OnGrabDetectedWithHand += HandleGrab;
            kisAdapter.OnHoldDetectedWithHand += HandleHold;
            kisAdapter.OnReleaseDetectedWithHand += HandleRelease;
        }

        if (kisManager != null)
            kisManager.OnHandStateUpdated += HandleHandStateUpdated;
        if (keyboardPresenter != null)
            keyboardPresenter.OnKeyboardHidden += HandleKeyboardHidden;

        subscribed = true;
    }

    private void Unsubscribe()
    {
        if (!subscribed)
            return;

        if (kisAdapter != null)
        {
            kisAdapter.OnGrabDetectedWithHand -= HandleGrab;
            kisAdapter.OnHoldDetectedWithHand -= HandleHold;
            kisAdapter.OnReleaseDetectedWithHand -= HandleRelease;
        }

        if (kisManager != null)
            kisManager.OnHandStateUpdated -= HandleHandStateUpdated;
        if (keyboardPresenter != null)
            keyboardPresenter.OnKeyboardHidden -= HandleKeyboardHidden;

        subscribed = false;
    }
}
