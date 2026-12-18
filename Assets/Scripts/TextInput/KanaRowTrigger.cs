using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using KIS.Core;

/// <summary>
/// 行キーに重なっているカーソルの手だけを記録し、KanaRingControllerへHover状態を通知します。
/// Grab、Hold、Releaseの判定はここで行いません。
/// </summary>
public class KanaRowTrigger : MonoBehaviour
{
    [SerializeField] private KanaRingController ringController;
    [SerializeField] private KanaRow row = KanaRow.A;

    [Header("Visual Feedback")]
    [SerializeField] private TMP_Text label;
    [SerializeField] private Image background;
    [SerializeField] private Color normalBackgroundColor = new Color(1f, 1f, 1f, 0.96f);
    [SerializeField] private Color hoverBackgroundColor = new Color(0.84f, 0.93f, 1f, 1f);
    [SerializeField] private Color activeBackgroundColor = new Color(0.60f, 0.85f, 1f, 1f);
    [SerializeField] private Color dimmedBackgroundColor = new Color(0.95f, 0.95f, 0.97f, 0.25f);
    [SerializeField] private Color normalLabelColor = new Color(0.14f, 0.16f, 0.22f, 1f);
    [SerializeField] private Color dimmedLabelColor = new Color(0.35f, 0.37f, 0.42f, 0.28f);
    [SerializeField] private Vector3 hoverScale = new Vector3(1.08f, 1.08f, 1f);

    private readonly Dictionary<int, KISHand> hoveringPointers =
        new Dictionary<int, KISHand>();

    private Vector3 normalScale = Vector3.one;
    private bool initialized;

    public KanaRow Row => row;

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
    }

    public void Configure(KanaRingController controller, KanaRow targetRow, string displayLabel)
    {
        InitializeIfNeeded();
        ringController = controller;
        row = targetRow;

        if (label != null)
            label.text = displayLabel ?? string.Empty;

        SetVisualState(false, false, false);
    }

    public void SetVisualState(bool isHovered, bool isActiveRow, bool isDimmed)
    {
        InitializeIfNeeded();

        if (background != null)
        {
            if (isDimmed)
                background.color = dimmedBackgroundColor;
            else if (isActiveRow)
                background.color = activeBackgroundColor;
            else if (isHovered)
                background.color = hoverBackgroundColor;
            else
                background.color = normalBackgroundColor;
        }

        if (label != null)
            label.color = isDimmed ? dimmedLabelColor : normalLabelColor;

        transform.localScale = (!isDimmed && (isHovered || isActiveRow))
            ? Vector3.Scale(normalScale, hoverScale)
            : normalScale;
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
        if (!TryGetHandFromCollider(other, out KISHand hand))
            return;

        hoveringPointers.Remove(other.GetInstanceID());
        NotifyHoverChanged(hand);
    }

    private void OnDisable()
    {
        foreach (KISHand hand in hoveringPointers.Values)
            ringController?.SetRowHover(row, hand, false);

        hoveringPointers.Clear();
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
        SetVisualState(false, false, false);
    }

    private void RegisterPointer(Collider other)
    {
        if (!TryGetHandFromCollider(other, out KISHand hand))
            return;

        hoveringPointers[other.GetInstanceID()] = hand;
        ringController?.SetRowHover(row, hand, true);
    }

    private void NotifyHoverChanged(KISHand hand)
    {
        ringController?.SetRowHover(row, hand, IsHovering(hand));
    }

    public static bool TryGetHandFromCollider(Collider other, out KISHand hand)
    {
        if (other != null && other.name.Contains("Right"))
        {
            hand = KISHand.Right;
            return true;
        }

        if (other != null && other.name.Contains("Left"))
        {
            hand = KISHand.Left;
            return true;
        }

        if (other != null && other.name.Contains("Mouse"))
        {
            hand = KISHand.Mouse;
            return true;
        }

        hand = default;
        return false;
    }
}
