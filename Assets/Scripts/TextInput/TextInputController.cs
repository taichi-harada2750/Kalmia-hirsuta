using UnityEngine;
using TMPro;

public class TextInputController : MonoBehaviour
{
    [SerializeField]
    private TMP_InputField inputField;

    public TMP_InputField InputField => inputField;

    public void SetInputField(TMP_InputField target)
    {
        inputField = target;
    }

    public void InsertText(string value)
    {
        if (inputField == null ||
            string.IsNullOrEmpty(value))
            return;

        string current = inputField.text ?? string.Empty;

        int anchor = inputField.selectionStringAnchorPosition;
        int focus = inputField.selectionStringFocusPosition;

        int start = Mathf.Clamp(
            Mathf.Min(anchor, focus), 0, current.Length);

        int end = Mathf.Clamp(
            Mathf.Max(anchor, focus), 0, current.Length);

        string result =
            current.Substring(0, start)
            + value
            + current.Substring(end);

        inputField.text = result;

        int newPosition = start + value.Length;
        inputField.selectionStringAnchorPosition = newPosition;
        inputField.selectionStringFocusPosition = newPosition;
    }

    public void Backspace()
    {
        if (inputField == null)
            return;

        string current = inputField.text ?? string.Empty;

        int anchor = inputField.selectionStringAnchorPosition;
        int focus = inputField.selectionStringFocusPosition;

        int start = Mathf.Clamp(
            Mathf.Min(anchor, focus), 0, current.Length);

        int end = Mathf.Clamp(
            Mathf.Max(anchor, focus), 0, current.Length);

        if (start == end)
        {
            if (start == 0)
                return;

            // サロゲートペアを途中で分割しない
            int length = 1;

            if (start >= 2 &&
                char.IsLowSurrogate(current[start - 1]) &&
                char.IsHighSurrogate(current[start - 2]))
            {
                length = 2;
            }

            start -= length;
        }

        string result = current.Remove(start, end - start);

        inputField.text = result;
        inputField.selectionStringAnchorPosition = start;
        inputField.selectionStringFocusPosition = start;
    }

    public void InsertNewLine()
    {
        InsertText("\n");
    }

    public void InsertSpace()
    {
        InsertText(" ");
    }

    public void ToggleDakuten()
    {
        if (inputField == null)
            return;

        string current = inputField.text ?? string.Empty;
        int anchor = Mathf.Clamp(inputField.selectionStringAnchorPosition, 0, current.Length);
        int focus = Mathf.Clamp(inputField.selectionStringFocusPosition, 0, current.Length);

        if (KanaTextTransformer.TryToggleDakutenAtCaret(
                current, anchor, focus, out string updated, out int newCaret))
        {
            inputField.text = updated;
            inputField.selectionStringAnchorPosition = newCaret;
            inputField.selectionStringFocusPosition = newCaret;
        }
    }

    public void ToggleSmallKana()
    {
        if (inputField == null)
            return;

        string current = inputField.text ?? string.Empty;
        int anchor = Mathf.Clamp(inputField.selectionStringAnchorPosition, 0, current.Length);
        int focus = Mathf.Clamp(inputField.selectionStringFocusPosition, 0, current.Length);

        if (KanaTextTransformer.TryToggleSmallKanaAtCaret(
                current, anchor, focus, out string updated, out int newCaret))
        {
            inputField.text = updated;
            inputField.selectionStringAnchorPosition = newCaret;
            inputField.selectionStringFocusPosition = newCaret;
        }
    }

    public void ClearText()
    {
        if (inputField == null)
            return;

        inputField.text = "";
        inputField.selectionStringAnchorPosition = 0;
        inputField.selectionStringFocusPosition = 0;
    }
}
