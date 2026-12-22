using UnityEngine;

namespace Kalmia.Presentation
{
    /// <summary>
    /// P10（非接触文字入力実演）：
    /// 現行KIS DEVの実寸かな文字盤をそのまま利用し、
    /// 入場時の初期クリア・自動召喚禁止、退場時の Hide() 先行実行とロック解放を保証する。
    /// </summary>
    public class PresentationTextInputHelper : MonoBehaviour
    {
        [Header("Kana Keyboard References")]
        public KanaKeyboardPresenter kanaPresenter;
        public TextInputController textInputController;
        public KanaTextInputModeSwitcherView modeSwitcher;

        [Header("UI Roots")]
        public GameObject inputFieldRoot;
        public GameObject keyboardContainerRoot;
        public GameObject presentationCursorGroup;
        public GameObject[] extraUiObjects;

        public void EnterTextInputPage()
        {
            // 自動召喚は禁止：入場時は必ず閉じた状態にする
            if (kanaPresenter != null)
                kanaPresenter.Hide();

            if (textInputController != null)
                textInputController.ClearText();

            if (keyboardContainerRoot != null)
                keyboardContainerRoot.SetActive(true);

            if (inputFieldRoot != null)
                inputFieldRoot.SetActive(true);

            // ハンドカーソルが文字盤の裏に隠れたり非表示にならないよう保証する
            if (presentationCursorGroup != null && !presentationCursorGroup.activeSelf)
                presentationCursorGroup.SetActive(true);

            if (modeSwitcher != null)
            {
                modeSwitcher.gameObject.SetActive(true);
                modeSwitcher.SetCompletelyHidden(false);
                modeSwitcher.SetExpanded(false);
            }

            SetExtraActive(true);
        }

        public void ExitTextInputPage()
        {
            // 1. 最初に Hide() を実行し、Presenterが所有する UIInteractionLock のみ確実に解放する
            if (kanaPresenter != null)
                kanaPresenter.Hide();

            // 2. その後、入力欄・補助UI・文字盤コンテナを非表示にする
            if (modeSwitcher != null)
            {
                modeSwitcher.SetExpanded(false);
                modeSwitcher.SetCompletelyHidden(true);
                modeSwitcher.gameObject.SetActive(false);
            }

            SetExtraActive(false);

            if (inputFieldRoot != null)
                inputFieldRoot.SetActive(false);

            if (keyboardContainerRoot != null)
                keyboardContainerRoot.SetActive(false);
        }

        private void OnDisable()
        {
            if (kanaPresenter != null && kanaPresenter.IsShown)
                kanaPresenter.Hide();
        }

        private void SetExtraActive(bool active)
        {
            if (extraUiObjects == null)
                return;

            for (int i = 0; i < extraUiObjects.Length; i++)
            {
                if (extraUiObjects[i] != null)
                    extraUiObjects[i].SetActive(active);
            }
        }
    }
}
