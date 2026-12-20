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
    [SerializeField] private KanaSectorGraphic sectorGraphic;
    [SerializeField] private Color normalBackgroundColor = new Color(1f, 1f, 1f, 0.96f);
    [SerializeField] private Color hoverBackgroundColor = new Color(0.84f, 0.93f, 1f, 1f);
    [SerializeField] private Color activeBackgroundColor = new Color(0.60f, 0.85f, 1f, 1f);
    [SerializeField] private Color dimmedBackgroundColor = new Color(0.95f, 0.95f, 0.97f, 0.25f);
    [SerializeField] private Color normalOutlineColor = new Color(0.76f, 0.80f, 0.86f, 0.9f);
    [SerializeField] private Color hoverOutlineColor = new Color(0.32f, 0.62f, 0.92f, 1f);
    [SerializeField] private Color dimmedOutlineColor = new Color(0.80f, 0.82f, 0.86f, 0.25f);
    [SerializeField] private Color normalLabelColor = new Color(0.14f, 0.16f, 0.22f, 1f);
    [SerializeField] private Color dimmedLabelColor = new Color(0.35f, 0.37f, 0.42f, 0.28f);
    [SerializeField] private Vector3 hoverScale = new Vector3(1.08f, 1.08f, 1f);

    private readonly Dictionary<int, KISHand> hoveringPointers =
        new Dictionary<int, KISHand>();

    private Vector3 normalScale = Vector3.one;
    private bool initialized;
    private bool isSectorMode;

    public KanaRow Row => row;
    public bool IsSectorMode => isSectorMode;
    public TMP_Text Label => label;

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
        if (sectorGraphic == null)
            sectorGraphic = GetComponentInChildren<KanaSectorGraphic>(true);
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

    /// <summary>
    /// Circle / Sector の描画形状を切り替えます（Phase 2.11）。
    /// </summary>
    public void ConfigureVisualShape(
        bool useSector,
        float innerRadius,
        float outerRadius,
        float startCwDeg,
        float endCwDeg,
        Vector2 labelLocalPosition,
        Vector2 labelBoxSize,
        int arcSegments = 16,
        float outlineThickness = 1.5f)
    {
        InitializeIfNeeded();
        isSectorMode = useSector;

        if (background != null)
            background.enabled = !useSector;

        if (useSector)
        {
            if (sectorGraphic == null)
            {
                GameObject visObj = new GameObject("SectorVisual", typeof(RectTransform), typeof(CanvasRenderer), typeof(KanaSectorGraphic));
                visObj.layer = gameObject.layer;
                visObj.transform.SetParent(transform, false);
                visObj.transform.SetAsFirstSibling();

                RectTransform visRt = visObj.GetComponent<RectTransform>();
                visRt.anchorMin = new Vector2(0.5f, 0.5f);
                visRt.anchorMax = new Vector2(0.5f, 0.5f);
                visRt.pivot = new Vector2(0.5f, 0.5f);
                visRt.anchoredPosition = Vector2.zero;
                visRt.sizeDelta = Vector2.zero;
                visRt.localScale = Vector3.one;
                visRt.localRotation = Quaternion.identity;

                sectorGraphic = visObj.GetComponent<KanaSectorGraphic>();
            }

            sectorGraphic.gameObject.SetActive(true);
            sectorGraphic.SetSectorGeometry(innerRadius, outerRadius, startCwDeg, endCwDeg, arcSegments, outlineThickness);

            if (label != null)
            {
                RectTransform labelRt = label.rectTransform;
                labelRt.anchorMin = new Vector2(0.5f, 0.5f);
                labelRt.anchorMax = new Vector2(0.5f, 0.5f);
                labelRt.pivot = new Vector2(0.5f, 0.5f);
                labelRt.anchoredPosition = labelLocalPosition;
                labelRt.sizeDelta = labelBoxSize;
                labelRt.localScale = Vector3.one;
            }
        }
        else
        {
            if (sectorGraphic != null)
                sectorGraphic.gameObject.SetActive(false);

            if (label != null)
            {
                RectTransform labelRt = label.rectTransform;
                labelRt.anchorMin = Vector2.zero;
                labelRt.anchorMax = Vector2.one;
                labelRt.pivot = new Vector2(0.5f, 0.5f);
                labelRt.offsetMin = new Vector2(3f, 2f);
                labelRt.offsetMax = new Vector2(-3f, -2f);
                labelRt.localRotation = Quaternion.identity;
                labelRt.localScale = Vector3.one;
            }
        }

        SetVisualState(false, false, false);
    }

    public void SetUprightRotation(float ringAngleDeg)
    {
        InitializeIfNeeded();
        Quaternion upright = Quaternion.Euler(0f, 0f, -ringAngleDeg);
        if (isSectorMode)
        {
            transform.localRotation = Quaternion.identity;
            if (label != null)
                label.rectTransform.localRotation = upright;
        }
        else
        {
            transform.localRotation = upright;
            if (label != null)
                label.rectTransform.localRotation = Quaternion.identity;
        }
    }

    public void SetVisualState(bool isHovered, bool isActiveRow, bool isDimmed)
    {
        InitializeIfNeeded();

        Color fillCol = isDimmed
            ? dimmedBackgroundColor
            : isActiveRow ? activeBackgroundColor
            : isHovered ? hoverBackgroundColor
            : normalBackgroundColor;

        if (isSectorMode && sectorGraphic != null)
        {
            Color borderCol = isDimmed
                ? dimmedOutlineColor
                : (isHovered || isActiveRow) ? hoverOutlineColor : normalOutlineColor;
            sectorGraphic.SetColors(fillCol, borderCol);
            transform.localScale = normalScale;
        }
        else
        {
            if (background != null)
                background.color = fillCol;

            transform.localScale = (!isDimmed && (isHovered || isActiveRow))
                ? Vector3.Scale(normalScale, hoverScale)
                : normalScale;
        }

        if (label != null)
            label.color = isDimmed ? dimmedLabelColor : normalLabelColor;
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
        return KanaHandIdentifier.TryGetHand(other, out hand);
    }
}
