using UnityEngine;
using KIS.Providers;

public class PalmCursorManager : MonoBehaviour
{
    public GameObject uiCursorLeft;
    public GameObject uiCursorRight;

    [Tooltip("表示専用のマウスカーソル（任意）。OSカーソルを基本とし、物理入力オブジェクト(Mouse)は割り当てないでください。")]
    public GameObject uiCursorMouse;

    public void SetUICursorActive(bool active)
    {
        if (uiCursorLeft != null) uiCursorLeft.SetActive(active);
        if (uiCursorRight != null) uiCursorRight.SetActive(active);

        // 物理入力判定用オブジェクト（UnityInputProvider.mouseCursorTransform）はアプリ切替で停止しない
        if (uiCursorMouse != null && !UnityInputProvider.IsPhysicalMouseCursorObject(uiCursorMouse))
            uiCursorMouse.SetActive(active);
    }
}
