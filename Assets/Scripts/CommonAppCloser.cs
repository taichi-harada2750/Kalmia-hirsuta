using UnityEngine;
using UnityEngine.SceneManagement;

public class CommonAppCloser : MonoBehaviour
{
    [Header("共通復旧")]
    public HandIndicatorManager handIndicatorManager;

    public void CloseApp(GameObject appWindow)
    {
        Debug.Log($"[CommonAppCloser] アプリ {appWindow?.name ?? "null"} を終了し、シーンリセット開始");

        if (handIndicatorManager == null)
            handIndicatorManager = FindObjectOfType<HandIndicatorManager>();
        handIndicatorManager?.ReleaseActiveOwner();

        if (SceneTransitionManager.Instance != null)
            SceneTransitionManager.Instance.MarkAsSceneReset(); // ← フラグON
        else
            Debug.LogWarning("[CommonAppCloser] SceneTransitionManager.Instance が未設定です。");
        SceneManager.LoadScene("LoadingScene");
    }
}
