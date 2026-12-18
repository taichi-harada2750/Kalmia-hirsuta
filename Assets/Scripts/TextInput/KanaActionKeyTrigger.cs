using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using KIS.Core;

/// <summary>
/// かな文字盤上の編集キーおよび閉じるキーのアクション種別です。
/// </summary>
public enum KanaEditAction
{
    Close = 0,
    Backspace = 1,
    Dakuten = 2,
    SmallKana = 3,
    Space = 4,
    NewLine = 5,
    Touten = 6,
    Kuten = 7,
    ClearAll = 8
}

/// <summary>
/// かな文字盤専用の編集キー・閉じるキー用トリガーです。
/// KalmiaButtonTrigger（手を識別しないイベント購読）を流用せず、
/// カーソルのHover状態だけをKanaRingControllerへ通知します。
/// </summary>
public class KanaActionKeyTrigger : MonoBehaviour
{
    [SerializeField] private KanaRingController ringController;
    [SerializeField] private KanaEditAction action = KanaEditAction.Close;

    [Header("Visual Feedback")]
    [SerializeField] private TMP_Text label;
    [SerializeField] private Image background;
    [SerializeField] private Color normalBackgroundColor = new Color(0.96f, 0.96f, 0.98f, 0.96f);
    [SerializeField] private Color hoverBackgroundColor = new Color(0.84f, 0.93f, 1f, 1f);
    [SerializeField] private Color pressedBackgroundColor = new Color(0.55f, 0.82f, 1f, 1f);
    [SerializeField] private Color disabledBackgroundColor = new Color(0.88f, 0.88f, 0.9f, 0.45f);
    [SerializeField] private Color normalLabelColor = new Color(0.15f, 0.17f, 0.22f, 1f);
    [SerializeField] private Color disabledLabelColor = new Color(0.45f, 0.47f, 0.52f, 0.5f);
    [SerializeField] private Vector3 hoverScale = new Vector3(1.06f, 1.06f, 1f);
    [SerializeField] private Vector3 pressedScale = new Vector3(0.95f, 0.95f, 1f);

    private readonly Dictionary<int, KISHand> hoveringPointers = new Dictionary<int, KISHand>();
    private Vector3 normalScale = Vector3.one;
    private bool initialized;
    private bool interactable = true;
    private bool isHoveredVisual;
    private bool isPressedVisual;
    private string baseLabelText;

    public KanaEditAction Action => action;
    public bool IsInteractable => interactable;

    private void Awake()
    {
        InitializeIfNeeded();
    }

    private void InitializeIfNeeded()
    {
        if (initialized)
            return;

        initialized = true;
        normalScale = transform.localScale;
        if (normalScale == Vector3.zero)
            normalScale = Vector3.one;

        if (ringController == null)
            ringController = GetComponentInParent<KanaRingController>();
        if (label == null)
            label = GetComponentInChildren<TMP_Text>(true);
        if (background == null)
            background = GetComponent<Image>();
        if (label != null)
            baseLabelText = label.text;
    }

    public void Configure(KanaRingController controller, KanaEditAction editAction, string displayLabel)
    {
        InitializeIfNeeded();
        ringController = controller;
        action = editAction;
        baseLabelText = displayLabel;

        if (label != null)
            label.text = displayLabel;

        RefreshVisual();
    }

    public void SetInteractable(bool value)
    {
        InitializeIfNeeded();
        interactable = value;
        if (!interactable)
        {
            isHoveredVisual = false;
            isPressedVisual = false;
        }
        RefreshVisual();
    }

    public void SetVisualState(bool hovered, bool pressed, float holdProgress = 0f)
    {
        InitializeIfNeeded();
        isHoveredVisual = hovered && interactable;
        isPressedVisual = pressed && interactable;

        if (label != null && action == KanaEditAction.ClearAll && !string.IsNullOrEmpty(baseLabelText))
        {
            if (isPressedVisual && holdProgress > 0.01f)
            {
                int pct = Mathf.Clamp(Mathf.RoundToInt(holdProgress * 100f), 0, 100);
                label.text = $"{baseLabelText}\n{pct}%";
            }
            else
            {
                label.text = baseLabelText;
            }
        }

        RefreshVisual();
    }

    private void OnTriggerEnter(Collider other)
    {
        RegisterPointer(other);
    }

    private void OnTriggerStay(Collider other)
    {
        RegisterPointer(other);
    }

    private void OnTriggerExit(Collider other)
    {
        if (!KanaRowTrigger.TryGetHandFromCollider(other, out KISHand hand))
            return;

        hoveringPointers.Remove(other.GetInstanceID());
        ringController?.SetActionHover(action, hand, IsHovering(hand));
    }

    private void OnDisable()
    {
        foreach (KISHand hand in hoveringPointers.Values)
            ringController?.SetActionHover(action, hand, false);

        hoveringPointers.Clear();
        isHoveredVisual = false;
        isPressedVisual = false;
        if (label != null && !string.IsNullOrEmpty(baseLabelText))
            label.text = baseLabelText;
        RefreshVisual();
    }

    public bool IsHovering(KISHand hand)
    {
        foreach (KISHand hoveringHand in hoveringPointers.Values)
        {
            if (hoveringHand == hand)
                return true;
        }

        return false;
    }

    public void ClearHoverState()
    {
        hoveringPointers.Clear();
        isHoveredVisual = false;
        isPressedVisual = false;
        if (label != null && !string.IsNullOrEmpty(baseLabelText))
            label.text = baseLabelText;
        RefreshVisual();
    }

    private void RegisterPointer(Collider other)
    {
        if (!KanaRowTrigger.TryGetHandFromCollider(other, out KISHand hand))
            return;

        hoveringPointers[other.GetInstanceID()] = hand;
        ringController?.SetActionHover(action, hand, true);
    }

    private void RefreshVisual()
    {
        if (background != null)
        {
            if (!interactable)
                background.color = disabledBackgroundColor;
            else if (isPressedVisual)
                background.color = pressedBackgroundColor;
            else if (isHoveredVisual)
                background.color = hoverBackgroundColor;
            else
                background.color = normalBackgroundColor;
        }

        if (label != null)
            label.color = interactable ? normalLabelColor : disabledLabelColor;

        if (!interactable)
            transform.localScale = normalScale;
        else if (isPressedVisual)
            transform.localScale = Vector3.Scale(normalScale, pressedScale);
        else if (isHoveredVisual)
            transform.localScale = Vector3.Scale(normalScale, hoverScale);
        else
            transform.localScale = normalScale;
    }
}
