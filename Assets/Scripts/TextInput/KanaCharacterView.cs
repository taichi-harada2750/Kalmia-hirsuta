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
    [SerializeField] private Color normalLabelColor = new Color(0.14f, 0.16f, 0.22f, 1f);
    [SerializeField] private Color selectedLabelColor = new Color(0.05f, 0.2f, 0.45f, 1f);
    [SerializeField] private Color cancelPreviewLabelColor = new Color(0.45f, 0.35f, 0.35f, 0.55f);
    [SerializeField] private Color normalBackgroundColor = new Color(1f, 1f, 1f, 0.96f);
    [SerializeField] private Color selectedBackgroundColor = new Color(0.55f, 0.85f, 1f, 1f);
    [SerializeField] private Color cancelPreviewBackgroundColor = new Color(0.95f, 0.85f, 0.85f, 0.65f);
    [SerializeField] private Vector3 selectedScale = new Vector3(1.18f, 1.18f, 1f);

    private Vector3 normalScale = Vector3.one;
    private bool initialized;
    private bool hasCharacter;

    public KanaFlickDirection Direction => direction;
    public string Character => character;
    public bool HasCharacter => hasCharacter;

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

        if (label != null)
        {
            if (cancelPreview)
                label.color = cancelPreviewLabelColor;
            else
                label.color = effectiveSelected ? selectedLabelColor : normalLabelColor;
        }

        if (background != null)
        {
            if (cancelPreview)
                background.color = cancelPreviewBackgroundColor;
            else
                background.color = effectiveSelected ? selectedBackgroundColor : normalBackgroundColor;
        }

        transform.localScale = effectiveSelected
            ? Vector3.Scale(normalScale, selectedScale)
            : normalScale;
    }
}
