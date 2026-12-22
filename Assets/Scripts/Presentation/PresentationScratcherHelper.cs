using UnityEngine;

namespace Kalmia.Presentation
{
    /// <summary>
    /// P03（開発経緯Scratcher）の入場初期化・全面表示・退場復旧を管理する。
    /// 既存Scratcherの複製に対して動作し、元アプリのRenderTexture・マテリアルには一切影響しない。
    /// </summary>
    public class PresentationScratcherHelper : MonoBehaviour
    {
        [Header("Duplicated Scratcher References")]
        public GameObject scratchRoot;
        public ScratchPainter scratchPainter;
        public Renderer floorRenderer;

        [Header("Cursor Overlap Avoidance")]
        [Tooltip("P03表示中に一時非表示にするPresentation通常カーソル（重複カーソル回避）")]
        public GameObject presentationCursorGroup;

        [Header("Reveal Shortcut")]
        [Tooltip("P03表示中にこのキーを押すと削り面をOFFにして年表を全面表示する")]
        public bool enableRevealHotkey = true;
        public KeyCode revealKey = KeyCode.R;

        private bool isActivePage;
        private bool cursorHiddenByScratch;
        private bool cursorWasActive;

        private void Update()
        {
            if (!isActivePage || !enableRevealHotkey)
                return;

            if (Input.GetKeyDown(revealKey))
            {
                RevealAll();
            }
        }

        public void EnterScratchPage()
        {
            isActivePage = true;

            if (scratchRoot != null)
                scratchRoot.SetActive(true);

            if (floorRenderer != null)
                floorRenderer.enabled = true;

            if (scratchPainter != null)
                scratchPainter.ClearMask();

            HidePresentationCursorTemporarily();
        }

        /// <summary>
        /// 削り途中の表面を非表示にして下層の年表を全面表示する。
        /// </summary>
        public void RevealAll()
        {
            if (floorRenderer != null)
            {
                floorRenderer.enabled = false;
            }
        }

        public void ExitScratchPage()
        {
            isActivePage = false;

            if (scratchRoot != null)
                scratchRoot.SetActive(false);

            RestorePresentationCursor();
        }

        private void OnDisable()
        {
            isActivePage = false;
            RestorePresentationCursor();
        }

        private void HidePresentationCursorTemporarily()
        {
            if (presentationCursorGroup == null || cursorHiddenByScratch)
                return;

            cursorWasActive = presentationCursorGroup.activeSelf;
            presentationCursorGroup.SetActive(false);
            cursorHiddenByScratch = true;
        }

        private void RestorePresentationCursor()
        {
            if (!cursorHiddenByScratch)
                return;

            if (presentationCursorGroup != null)
                presentationCursorGroup.SetActive(cursorWasActive);

            cursorHiddenByScratch = false;
        }
    }
}
