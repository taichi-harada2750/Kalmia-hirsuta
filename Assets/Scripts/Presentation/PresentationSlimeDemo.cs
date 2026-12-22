using FluidSlime;
using UnityEngine;

namespace Kalmia.Presentation
{
    /// <summary>
    /// P08（Fluid Slime 簡易実演）：
    /// 既存の Slime インスタンス（SlimeController + Core + Quad）を複製せず、
    /// 一時的に表示して手追従・変形だけを見せ、離脱時に元の親・座標・状態・サイズ設定へ完全復旧する。
    /// FluidSlimeApp / スコア / タイマー / ランキングには一切触れない。
    /// </summary>
    public class PresentationSlimeDemo : MonoBehaviour
    {
        [Header("Existing Slime Instance (Do NOT duplicate)")]
        [Tooltip("SlimeFluid-Launcher 配下の既存 Slime オブジェクト（SlimeController付き）")]
        public GameObject existingSlimeObject;

        [Header("Presentation Size Tuning")]
        [Tooltip("発表ページ表示中のみ SlimeCore.baseRadius に掛ける倍率（1.0で従来サイズ、1.3〜1.5目安）")]
        [Range(1.0f, 2.0f)]
        public float demoRadiusMultiplier = 1.4f;

        private Transform originalParent;
        private int originalSiblingIndex;
        private Vector3 originalLocalPosition;
        private Quaternion originalLocalRotation;
        private Vector3 originalLocalScale;
        private bool originalActiveSelf;
        private float originalCoreABaseRadius;
        private float originalCoreBBaseRadius;
        private bool capturedCoreRadii;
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
                CaptureAndScaleBaseRadii(controller);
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

        private void CaptureAndScaleBaseRadii(SlimeController controller)
        {
            capturedCoreRadii = false;
            if (controller == null)
                return;

            if (controller.coreA != null)
                originalCoreABaseRadius = controller.coreA.baseRadius;
            if (controller.coreB != null)
                originalCoreBBaseRadius = controller.coreB.baseRadius;
            capturedCoreRadii = true;

            float mult = Mathf.Clamp(demoRadiusMultiplier, 1.0f, 2.0f);
            if (controller.coreA != null)
                controller.coreA.baseRadius = originalCoreABaseRadius * mult;
            if (controller.coreB != null)
                controller.coreB.baseRadius = originalCoreBBaseRadius * mult;
        }

        private void RestoreBaseRadii(SlimeController controller)
        {
            if (!capturedCoreRadii || controller == null)
                return;

            if (controller.coreA != null)
                controller.coreA.baseRadius = originalCoreABaseRadius;
            if (controller.coreB != null)
                controller.coreB.baseRadius = originalCoreBBaseRadius;
            capturedCoreRadii = false;
        }

        private void RestoreSlimeIfBorrowed()
        {
            if (!isBorrowed || existingSlimeObject == null)
                return;

            SlimeController controller = existingSlimeObject.GetComponent<SlimeController>();
            if (controller != null)
            {
                RestoreBaseRadii(controller);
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
