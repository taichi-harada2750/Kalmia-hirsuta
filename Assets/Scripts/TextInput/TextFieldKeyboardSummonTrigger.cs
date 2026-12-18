using System.Collections.Generic;
using TMPro;
using UnityEngine;
using KIS.Core;
using KIS.Output;

/// <summary>
/// TMP_InputField上で、既存KISのHoldイベントを受けてかな文字盤を召喚します。
/// 既定では右手・左手いずれでも召喚でき、召喚を成立させた手をセッション操作手として渡します。
/// </summary>
[RequireComponent(typeof(Collider))]
public class TextFieldKeyboardSummonTrigger : MonoBehaviour
{
    [Header("Text Input")]
    [SerializeField] private TMP_InputField inputField;
    [Tooltip("この入力欄に紐付くTextInputController。未指定時は同一オブジェクトまたは親から解決します。")]
    [SerializeField] private TextInputController textInputController;

    [Header("KIS")]
    [SerializeField] private UnityUIOutputAdapter kisAdapter;
    [Tooltip("AnyHandSessionLock: 右手・左手いずれでも召喚可能。FixedHand: 下のsummonHandのみ許可。")]
    [SerializeField] private KanaHandSelectionMode handSelectionMode = KanaHandSelectionMode.AnyHandSessionLock;
    [SerializeField] private KISHand summonHand = KISHand.Right;

    [Header("Kana Keyboard")]
    [SerializeField] private KanaKeyboardPresenter keyboardPresenter;

    [Header("Diagnostics")]
    [Tooltip("ONにすると召喚判定やホバー認識のイベント診断ログを出力します（既定OFF）。")]
    [SerializeField] private bool enableDiagnosticLogs = false;

    private readonly Dictionary<int, KISHand> hoveringPointers = new Dictionary<int, KISHand>();
    private readonly HashSet<KISHand> summonAttemptedDuringCurrentGrab = new HashSet<KISHand>();
    private bool subscribed;
    private bool configurationWarningShown;

    private void Awake()
    {
        ResolveReferences();
    }

    private void OnEnable()
    {
        if (subscribed)
            return;

        ResolveReferences();

        if (kisAdapter != null)
        {
            kisAdapter.OnGrabDetectedWithHand += HandleGrab;
            kisAdapter.OnHoldDetectedWithHand += HandleHold;
            kisAdapter.OnReleaseDetectedWithHand += HandleRelease;
            subscribed = true;
        }

        UIInteractionLock.OnLockStateChanged += HandleLockStateChanged;
    }

    private void OnDisable()
    {
        if (subscribed && kisAdapter != null)
        {
            kisAdapter.OnGrabDetectedWithHand -= HandleGrab;
            kisAdapter.OnHoldDetectedWithHand -= HandleHold;
            kisAdapter.OnReleaseDetectedWithHand -= HandleRelease;
        }

        subscribed = false;
        hoveringPointers.Clear();
        summonAttemptedDuringCurrentGrab.Clear();
        UIInteractionLock.OnLockStateChanged -= HandleLockStateChanged;
    }

    private void OnTriggerEnter(Collider other)
    {
        TrackPointerEnter(other);
    }

    private void OnTriggerStay(Collider other)
    {
        TrackPointerEnter(other);
    }

    private void OnTriggerExit(Collider other)
    {
        if (other != null && hoveringPointers.Remove(other.GetInstanceID()) && enableDiagnosticLogs)
        {
            Debug.Log($"[TextFieldSummon] HoverExit: {other.name}", this);
        }
    }

    private void HandleGrab(HandData data)
    {
        if (IsAllowedHand(data.hand))
            summonAttemptedDuringCurrentGrab.Remove(data.hand);
    }

    private void HandleHold(HandData data)
    {
        if (!IsAllowedHand(data.hand))
        {
            LogDiag($"Hold ignored (hand={data.hand}, mode={handSelectionMode}, fixed={summonHand})");
            return;
        }

        if (!data.isTracked)
        {
            LogDiag($"Hold ignored (untracked, hand={data.hand})");
            return;
        }

        if (summonAttemptedDuringCurrentGrab.Contains(data.hand))
            return;

        summonAttemptedDuringCurrentGrab.Add(data.hand);

        if (UIInteractionLock.IsLocked)
        {
            LogDiag($"Hold ignored (UIInteractionLock is locked, hand={data.hand})");
            return;
        }

        if (!IsInputReady())
        {
            LogDiag($"Hold ignored (inputField not ready, hand={data.hand})");
            return;
        }

        if (!IsPhysicallyHoveringHand(data.hand))
        {
            LogDiag($"Hold ignored (hand={data.hand} not hovering inputField collider)");
            return;
        }

        if (keyboardPresenter == null)
        {
            WarnConfiguration();
            return;
        }

        if (textInputController != null && inputField != null && textInputController.InputField != inputField)
            textInputController.SetInputField(inputField);

        LogDiag($"Summon triggered by hand={data.hand} at worldPos={data.position}");
        keyboardPresenter.Show(data.position, textInputController, data.hand, inputField);
    }

    private void HandleRelease(HandData data)
    {
        summonAttemptedDuringCurrentGrab.Remove(data.hand);
    }

    private void HandleLockStateChanged(bool locked)
    {
        if (locked)
            hoveringPointers.Clear();
    }

    private void ResolveReferences()
    {
        if (inputField == null)
            inputField = GetComponent<TMP_InputField>();
        if (textInputController == null)
            textInputController = GetComponent<TextInputController>();
        if (textInputController == null)
            textInputController = GetComponentInParent<TextInputController>();
        if (kisAdapter == null)
            kisAdapter = FindObjectOfType<UnityUIOutputAdapter>();
    }

    private void TrackPointerEnter(Collider other)
    {
        if (UIInteractionLock.IsLocked || !KanaHandIdentifier.TryGetHand(other, out KISHand hand))
            return;

        if (!IsAllowedHand(hand))
            return;

        int id = other.GetInstanceID();
        bool added = !hoveringPointers.ContainsKey(id);
        hoveringPointers[id] = hand;
        if (added)
            LogDiag($"HoverEnter: collider={other.name}, resolvedHand={hand}");
    }

    private bool IsAllowedHand(KISHand hand)
    {
        return handSelectionMode == KanaHandSelectionMode.AnyHandSessionLock || hand == summonHand;
    }

    private bool IsInputReady()
    {
        if (inputField == null)
        {
            WarnConfiguration();
            return false;
        }

        return inputField.isActiveAndEnabled && inputField.interactable;
    }

    private bool IsPhysicallyHoveringHand(KISHand targetHand)
    {
        foreach (KISHand hoveringHand in hoveringPointers.Values)
        {
            if (hoveringHand == targetHand)
                return true;
        }

        Collider trigger = GetComponent<Collider>();
        if (trigger == null)
            return false;

        Collider[] overlaps = Physics.OverlapBox(
            trigger.bounds.center, trigger.bounds.extents, trigger.transform.rotation);
        foreach (Collider overlap in overlaps)
        {
            if (KanaHandIdentifier.TryGetHand(overlap, out KISHand hand) && hand == targetHand)
                return true;
        }

        return false;
    }

    private void LogDiag(string message)
    {
        if (enableDiagnosticLogs)
            Debug.Log($"[TextFieldSummon] {message}", this);
    }

    private void WarnConfiguration()
    {
        if (configurationWarningShown)
            return;

        configurationWarningShown = true;
        Debug.LogWarning("[TextFieldKeyboardSummonTrigger] TMP_InputField または KanaKeyboardPresenter の参照が不足しています。", this);
    }
}
