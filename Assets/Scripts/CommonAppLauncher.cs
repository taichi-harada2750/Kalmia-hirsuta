using UnityEngine;
using UnityEngine.UI;

public class CommonAppLauncher : MonoBehaviour
{
    [Header("共通UI・カーソル")]
    public GameObject ringUI;                        // リングUI（起動前に表示される）
    public PalmCursorManager cursorManager;          // UIカーソル制御用

    [Header("ゲーム専用")]
    public GameObject gameWindow;                    // アプリ本体（ウィンドウ）
    public GameObject gameCursorGroup;               // ゲームカーソル（左右手セット）
    public GameObject closeButtonObject;             // ×ボタン（IconTrigger付き）

    [Header("Hold Indicator")]
    [Tooltip("このアプリの起動中にHoldIndicatorを表示するか")]
    public bool showHoldIndicator = true;
    [Tooltip("ゲーム専用カーソルの左手Transform。未指定時はgameCursorGroupのPalmCursorManagerから取得")]
    public Transform gameLeftCursor;
    [Tooltip("ゲーム専用カーソルの右手Transform。未指定時はgameCursorGroupのPalmCursorManagerから取得")]
    public Transform gameRightCursor;
    public HandIndicatorManager handIndicatorManager;

    [Header("ゲーム処理スクリプト")]
    public MonoBehaviour gameLogicScript;            // ScratcherManagerなど

    private bool isRunning = false;

    private void Awake()
    {
        if (handIndicatorManager == null)
            handIndicatorManager = FindObjectOfType<HandIndicatorManager>();

        ResolveGameCursorTargets();
    }

    public void LaunchApp()
    {
        if (isRunning) return;

        // UIカーソル非表示、リング非表示
        if (cursorManager != null) cursorManager.SetUICursorActive(false);
        if (ringUI != null) ringUI.SetActive(false);

        // ゲーム系ON
        if (gameCursorGroup != null) gameCursorGroup.SetActive(true);
        if (gameWindow != null) gameWindow.SetActive(true);
        if (closeButtonObject != null) closeButtonObject.SetActive(true);

        ConfigureHandIndicatorForLaunch();

        // ゲーム初期化（StartAppメソッドを呼ぶ）
        if (gameLogicScript != null)
        {
            var method = gameLogicScript.GetType().GetMethod("StartApp");
            method?.Invoke(gameLogicScript, null);
        }

        isRunning = true;
        Debug.Log("[CommonAppLauncher] アプリを起動しました。");
    }

    public void CloseApp()
    {
        // ゲームUIやカーソルをOFF
        if (gameWindow != null) gameWindow.SetActive(false);
        if (gameCursorGroup != null) gameCursorGroup.SetActive(false);
        if (closeButtonObject != null) closeButtonObject.SetActive(false);

        // UIカーソルとリングUIを戻す
        if (cursorManager != null) cursorManager.SetUICursorActive(true);
        if (ringUI != null) ringUI.SetActive(true);

        CleanupHandIndicator();

        isRunning = false;
        Debug.Log("[CommonAppLauncher] アプリを終了してUIに戻りました。");
    }

    public void ResetRunningState()
    {
        isRunning = false;
        CleanupHandIndicator();
        Debug.Log("[CommonAppLauncher] 起動フラグ(isRunning)がリセットされました。");
    }

    private void ResolveGameCursorTargets()
    {
        if (gameCursorGroup == null ||
            (gameLeftCursor != null && gameRightCursor != null))
        {
            return;
        }

        PalmCursorManager gameCursorManager =
            gameCursorGroup.GetComponent<PalmCursorManager>();
        if (gameCursorManager == null)
            return;

        if (gameLeftCursor == null && gameCursorManager.uiCursorLeft != null)
            gameLeftCursor = gameCursorManager.uiCursorLeft.transform;
        if (gameRightCursor == null && gameCursorManager.uiCursorRight != null)
            gameRightCursor = gameCursorManager.uiCursorRight.transform;
    }

    private void ConfigureHandIndicatorForLaunch()
    {
        if (handIndicatorManager == null)
            return;

        ResolveGameCursorTargets();
        handIndicatorManager.SetCursorTargets(this, gameLeftCursor, gameRightCursor);

        if (showHoldIndicator)
            handIndicatorManager.Unblock(this);
        else
            handIndicatorManager.Block(this);
    }

    private void CleanupHandIndicator()
    {
        if (handIndicatorManager == null)
            return;

        handIndicatorManager.ReleaseOwner(this);
    }
}
