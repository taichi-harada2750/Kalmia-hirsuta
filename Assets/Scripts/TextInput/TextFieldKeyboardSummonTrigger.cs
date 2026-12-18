using System.Collections.Generic;
using TMPro;
using UnityEngine;
using KIS.Core;
using KIS.Output;

/// <summary>
/// TMP_InputField上で、既存KISのHoldイベントを受けてかな文字盤を召喚します。
/// 長押し時間の計測や判定は行いません。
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
    [SerializeField] private KISHand summonHand = KISHand.Right;

    [Header("Kana Keyboard")]
    [SerializeField] private KanaKeyboardPresenter keyboardPresenter;

    private readonly HashSet<int> hoveringPointerIds = new HashSet<int>();
    private bool summonAttemptedDuringCurrentGrab;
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
        hoveringPointerIds.Clear();
        summonAttemptedDuringCurrentGrab = false;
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
        if (IsSummonPointer(other))
            hoveringPointerIds.Remove(other.GetInstanceID());
    }

    private void HandleGrab(HandData data)
    {
        if (data.hand == summonHand)
            summonAttemptedDuringCurrentGrab = false;
    }

    private void HandleHold(HandData data)
    {
        if (data.hand != summonHand || !data.isTracked || summonAttemptedDuringCurrentGrab)
            return;

        // HoldイベントはKISがGrabごとに一度だけ送るが、ここでも同一Grabの再召喚を防ぐ。
        summonAttemptedDuringCurrentGrab = true;

        if (UIInteractionLock.IsLocked || !IsInputReady() ||
            !IsPhysicallyHoveringSummonPointer())
        {
            return;
        }

        if (keyboardPresenter == null)
        {
            WarnConfiguration();
            return;
        }

        if (textInputController != null && inputField != null && textInputController.InputField != inputField)
            textInputController.SetInputField(inputField);

        keyboardPresenter.Show(data.position, textInputController);
    }

    private void HandleRelease(HandData data)
    {
        if (data.hand == summonHand)
            summonAttemptedDuringCurrentGrab = false;
    }

    private void HandleLockStateChanged(bool locked)
    {
        if (locked)
            hoveringPointerIds.Clear();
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
        if (!UIInteractionLock.IsLocked && IsSummonPointer(other))
            hoveringPointerIds.Add(other.GetInstanceID());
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

    private bool IsPhysicallyHoveringSummonPointer()
    {
        if (hoveringPointerIds.Count > 0)
            return true;

        Collider trigger = GetComponent<Collider>();
        if (trigger == null)
            return false;

        Collider[] overlaps = Physics.OverlapBox(
            trigger.bounds.center, trigger.bounds.extents, trigger.transform.rotation);
        foreach (Collider overlap in overlaps)
        {
            if (IsSummonPointer(overlap))
                return true;
        }

        return false;
    }

    private bool IsSummonPointer(Collider other)
    {
        if (other == null)
            return false;

        switch (summonHand)
        {
            case KISHand.Right:
                return other.name.Contains("Right");
            case KISHand.Left:
                return other.name.Contains("Left");
            case KISHand.Mouse:
                return other.name.Contains("Mouse");
            default:
                return false;
        }
    }

    private void WarnConfiguration()
    {
        if (configurationWarningShown)
            return;

        configurationWarningShown = true;
        Debug.LogWarning("[TextFieldKeyboardSummonTrigger] TMP_InputField または KanaKeyboardPresenter の参照が不足しています。", this);
    }
}
