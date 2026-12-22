using FluidSlime;
using UnityEngine;

namespace Kalmia.Presentation
{
    /// <summary>
    /// P08（Fluid Slime 簡易実演）：
    /// 既存の Slime インスタンス（SlimeController + Core + Quad）を複製せず、
    /// 一時的に表示して手追従・変形だけを見せ、離脱時に元の親・座標・状態へ完全復旧する。
    /// FluidSlimeApp / スコア / タイマー / ランキングには一切触れない。
    /// </summary>
    public class PresentationSlimeDemo : MonoBehaviour
    {
        [Header("Existing Slime Instance (Do NOT duplicate)")]
        [Tooltip("SlimeFluid-Launcher 配下の既存 Slime オブジェクト（SlimeController付き）")]
        public GameObject existingSlimeObject;

        private Transform originalParent;
        private int originalSiblingIndex;
        private Vector3 originalLocalPosition;
        private Quaternion originalLocalRotation;
        private Vector3 originalLocalScale;
        private bool originalActiveSelf;
        private bool isBorrowed;

        public void EnterSlimeDemo()
        {
            if (existingSlimeObject == null || isBorrowed)
                return;

            Transform t = existingSlimeObject.transform;
            originalParent = t.parent;
            originalSiblingIndex = t.GetSiblingIndex();
            originalLocalPosition = t.localPosition;
            originalLocalRotation = t.localRotation;
            originalLocalScale = t.localScale;
            originalActiveSelf = existingSlimeObject.activeSelf;

            // World座標・スケールを保持したままシーンルートへ一時退避し、FluidSlimeAppを起動せずに表示する
            t.SetParent(null, worldPositionStays: true);
            existingSlimeObject.SetActive(true);

            SlimeController controller = existingSlimeObject.GetComponent<SlimeController>();
            if (controller != null)
            {
                controller.ResetSlime();
            }

            isBorrowed = true;
        }

        public void ExitSlimeDemo()
        {
            RestoreSlimeIfBorrowed();
        }

        private void OnDisable()
        {
            RestoreSlimeIfBorrowed();
        }

        private void OnDestroy()
        {
            RestoreSlimeIfBorrowed();
        }

        private void RestoreSlimeIfBorrowed()
        {
            if (!isBorrowed || existingSlimeObject == null)
                return;

            SlimeController controller = existingSlimeObject.GetComponent<SlimeController>();
            if (controller != null)
            {
                controller.ResetSlime();
            }

            Transform t = existingSlimeObject.transform;
            t.SetParent(originalParent, worldPositionStays: false);
            t.localPosition = originalLocalPosition;
            t.localRotation = originalLocalRotation;
            t.localScale = originalLocalScale;
            if (originalParent != null)
            {
                t.SetSiblingIndex(originalSiblingIndex);
            }

            existingSlimeObject.SetActive(originalActiveSelf);
            isBorrowed = false;
        }
    }
}
