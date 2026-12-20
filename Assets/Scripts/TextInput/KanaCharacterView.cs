using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// サブリングの1文字分の候補表示と選択・取消プレビューフィードバックを担います。
/// 入力判定やTextInputControllerへの書き込みは行いません。
/// </summary>
public class KanaCharacterView : MonoBehaviour
{
    [SerializeField] private KanaFlickDirection direction = KanaFlickDirection.Center;
    [SerializeField] private string character;
    [SerializeField] private TMP_Text label;
    [SerializeField] private Image background;
    [SerializeField] private KanaSectorGraphic sectorGraphic;
    [SerializeField] private Color normalLabelColor = new Color(0.14f, 0.16f, 0.22f, 1f);
    [SerializeField] private Color selectedLabelColor = new Color(0.05f, 0.2f, 0.45f, 1f);
    [SerializeField] private Color cancelPreviewLabelColor = new Color(0.45f, 0.35f, 0.35f, 0.55f);
    [SerializeField] private Color normalBackgroundColor = new Color(1f, 1f, 1f, 0.96f);
    [SerializeField] private Color selectedBackgroundColor = new Color(0.55f, 0.85f, 1f, 1f);
    [SerializeField] private Color cancelPreviewBackgroundColor = new Color(0.95f, 0.85f, 0.85f, 0.65f);
    [SerializeField] private Color normalOutlineColor = new Color(0.76f, 0.80f, 0.86f, 0.9f);
    [SerializeField] private Color selectedOutlineColor = new Color(0.20f, 0.55f, 0.92f, 1f);
    [SerializeField] private Color cancelPreviewOutlineColor = new Color(0.85f, 0.55f, 0.55f, 0.6f);
    [SerializeField] private Vector3 selectedScale = new Vector3(1.18f, 1.18f, 1f);

    private Vector3 normalScale = Vector3.one;
    private bool initialized;
    private bool hasCharacter;
    private bool isSectorMode;

    public KanaFlickDirection Direction => direction;
    public string Character => character;
    public bool HasCharacter => hasCharacter;
    public bool IsSectorMode => isSectorMode;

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

        if (label == null)
            label = GetComponentInChildren<TMP_Text>(true);
        if (background == null)
            background = GetComponent<Image>();
        if (sectorGraphic == null)
            sectorGraphic = GetComponentInChildren<KanaSectorGraphic>(true);

        hasCharacter = !string.IsNullOrEmpty(character);
    }

    private void OnEnable()
    {
        SetSelected(false);
    }

    public void Configure(KanaFlickDirection flickDirection, string displayCharacter)
    {
        InitializeIfNeeded();
        direction = flickDirection;
        character = displayCharacter ?? string.Empty;
        hasCharacter = !string.IsNullOrEmpty(character);

        if (label != null)
            label.text = character;

        gameObject.SetActive(hasCharacter);
        SetSelected(false);
    }

    /// <summary>
    /// サブリング候補キーの描画形状（Circle / 外周Sector）を切り替えます（Phase 2.11）。
    /// 中央候補は常に独立した円形キー（useSector = false）として扱います。
    /// </summary>
    public void ConfigureVisualShape(
        bool useSector,
        float innerRadius,
        float outerRadius,
        float startCwDeg,
        float endCwDeg,
        Vector2 labelLocalPosition,
        Vector2 labelBoxSize,
        int arcSegments = 20,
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
                labelRt.localRotation = Quaternion.identity;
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

        SetVisualState(false, false);
    }

    public void SetFontSize(float fontSize)
    {
        InitializeIfNeeded();
        if (label == null)
            return;

        label.fontSize = fontSize;
        if (label.enableAutoSizing)
        {
            label.fontSizeMin = Mathf.Max(8f, fontSize * 0.55f);
            label.fontSizeMax = fontSize;
        }
    }

    public void SetSelected(bool selected)
    {
        SetVisualState(selected, cancelPreview: false);
    }

    public void SetVisualState(bool selected, bool cancelPreview)
    {
        InitializeIfNeeded();
        bool effectiveSelected = selected && hasCharacter && !cancelPreview;

        Color fillCol = cancelPreview
            ? cancelPreviewBackgroundColor
            : effectiveSelected ? selectedBackgroundColor : normalBackgroundColor;

        if (label != null)
        {
            if (cancelPreview)
                label.color = cancelPreviewLabelColor;
            else
                label.color = effectiveSelected ? selectedLabelColor : normalLabelColor;
        }

        if (isSectorMode && sectorGraphic != null)
        {
            Color borderCol = cancelPreview
                ? cancelPreviewOutlineColor
                : effectiveSelected ? selectedOutlineColor : normalOutlineColor;
            sectorGraphic.SetColors(fillCol, borderCol);
            transform.localScale = normalScale;
        }
        else
        {
            if (background != null)
                background.color = fillCol;

            transform.localScale = effectiveSelected
                ? Vector3.Scale(normalScale, selectedScale)
                : normalScale;
        }
    }
}
