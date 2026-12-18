using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// サブリングの1文字分の選択表示だけを担います。
/// 入力判定やTextInputControllerへの書き込みは行いません。
/// </summary>
public class KanaCharacterView : MonoBehaviour
{
    [SerializeField] private string character;
    [SerializeField] private TMP_Text label;
    [SerializeField] private Image background;
    [SerializeField] private Color normalLabelColor = Color.white;
    [SerializeField] private Color selectedLabelColor = Color.yellow;
    [SerializeField] private Color normalBackgroundColor = Color.white;
    [SerializeField] private Color selectedBackgroundColor = Color.cyan;
    [SerializeField] private Vector3 selectedScale = new Vector3(1.15f, 1.15f, 1f);

    private Vector3 normalScale;
    private bool initialized;

    public string Character => character;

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
        if (label == null)
            label = GetComponentInChildren<TMP_Text>(true);
        if (background == null)
            background = GetComponent<Image>();
    }

    private void OnEnable()
    {
        SetSelected(false);
    }

    public void SetSelected(bool selected)
    {
        // SubRing_Aが起動時に非表示でも、Controllerから安全に初期化できるようにする。
        InitializeIfNeeded();

        if (label != null)
            label.color = selected ? selectedLabelColor : normalLabelColor;

        if (background != null)
            background.color = selected ? selectedBackgroundColor : normalBackgroundColor;

        transform.localScale = selected
            ? Vector3.Scale(normalScale, selectedScale)
            : normalScale;
    }
}
