using System;
using UnityEngine;

namespace KIS.Core
{
    /// <summary>
    /// 物理マウスのスクリーン座標をUI操作平面上のワールド座標へ変換する純粋幾何ヘルパーです（Phase 3.2）。
    /// 透視投影・平行投影・傾斜カメラ・解像度変更に対応します。
    /// </summary>
    public static class KISMousePlaneMath
    {
        public static Plane CreateInteractionPlane(Transform planeTransform, float fallbackUiZPosition)
        {
            if (planeTransform != null)
                return new Plane(planeTransform.forward, planeTransform.position);

            return new Plane(Vector3.forward, new Vector3(0f, 0f, fallbackUiZPosition));
        }

        public static bool IsScreenPointInsideRect(Vector2 screenPoint, Rect pixelRect)
        {
            if (float.IsNaN(screenPoint.x) || float.IsNaN(screenPoint.y) ||
                float.IsInfinity(screenPoint.x) || float.IsInfinity(screenPoint.y))
            {
                return false;
            }

            if (pixelRect.width <= 0f || pixelRect.height <= 0f)
                return false;

            return screenPoint.x >= pixelRect.xMin &&
                   screenPoint.x <= pixelRect.xMax &&
                   screenPoint.y >= pixelRect.yMin &&
                   screenPoint.y <= pixelRect.yMax;
        }

        public static bool TryRayToPlaneWorld(Ray ray, Plane plane, out Vector3 worldPoint)
        {
            if (!plane.Raycast(ray, out float enter) || enter < 0f ||
                float.IsNaN(enter) || float.IsInfinity(enter))
            {
                worldPoint = Vector3.zero;
                return false;
            }

            Vector3 point = ray.GetPoint(enter);
            if (!IsFinite(point))
            {
                worldPoint = Vector3.zero;
                return false;
            }

            worldPoint = point;
            return true;
        }

        public static bool TryScreenPointToPlaneWorld(
            Camera camera,
            Vector2 screenPoint,
            Plane plane,
            out Vector3 worldPoint)
        {
            worldPoint = Vector3.zero;
            if (camera == null || !camera.isActiveAndEnabled)
                return false;

            if (!IsScreenPointInsideRect(screenPoint, camera.pixelRect))
                return false;

            Ray ray = camera.ScreenPointToRay(new Vector3(screenPoint.x, screenPoint.y, 0f));
            return TryRayToPlaneWorld(ray, plane, out worldPoint);
        }

        public static bool IsFinite(Vector3 v)
        {
            return !float.IsNaN(v.x) && !float.IsInfinity(v.x) &&
                   !float.IsNaN(v.y) && !float.IsInfinity(v.y) &&
                   !float.IsNaN(v.z) && !float.IsInfinity(v.z);
        }
    }

    /// <summary>
    /// 物理マウスの追跡喪失・復帰時速度初期化・ボタン再アーム・標準UI押下所有権を管理する純粋状態機械です（Phase 3.2）。
    /// </summary>
    public struct KISMouseTrackingState
    {
        private bool wasTracked;
        private bool needsButtonRearm;
        private bool wasRawButtonDown;
        private bool standardUiCapturedPress;
        private Vector3 prevWorldPos;

        public bool IsTracked => wasTracked;
        public bool NeedsButtonRearm => needsButtonRearm;
        public bool IsStandardUiCaptured => standardUiCapturedPress;
        public Vector3 LastWorldPos => prevWorldPos;

        public HandData Evaluate(
            bool hasValidTarget,
            Vector3 worldPos,
            bool rawLeftButtonDown,
            bool pointerOverBlockingStandardUI,
            float deltaTime,
            float timestamp)
        {
            if (!hasValidTarget || !KISMousePlaneMath.IsFinite(worldPos))
            {
                wasTracked = false;
                needsButtonRearm = true;
                wasRawButtonDown = rawLeftButtonDown;
                standardUiCapturedPress = false;
                return new HandData(prevWorldPos, Vector3.zero, false, timestamp, KISHand.Mouse, false);
            }

            Vector3 velocity = Vector3.zero;
            if (wasTracked && deltaTime > 0f)
            {
                Vector3 rawVel = (worldPos - prevWorldPos) / deltaTime;
                if (KISMousePlaneMath.IsFinite(rawVel))
                    velocity = rawVel;
            }

            wasTracked = true;
            prevWorldPos = worldPos;

            bool pressedThisFrame = rawLeftButtonDown && !wasRawButtonDown;
            wasRawButtonDown = rawLeftButtonDown;

            if (needsButtonRearm)
            {
                if (!rawLeftButtonDown)
                {
                    needsButtonRearm = false;
                    standardUiCapturedPress = false;
                }
                return new HandData(worldPos, velocity, false, timestamp, KISHand.Mouse, true);
            }

            if (pressedThisFrame)
            {
                standardUiCapturedPress = pointerOverBlockingStandardUI;
            }
            else if (!rawLeftButtonDown)
            {
                standardUiCapturedPress = false;
            }

            bool isGrabbing = rawLeftButtonDown && !standardUiCapturedPress;
            return new HandData(worldPos, velocity, isGrabbing, timestamp, KISHand.Mouse, true);
        }

        public HandData ForceUntracked(float timestamp)
        {
            wasTracked = false;
            needsButtonRearm = true;
            wasRawButtonDown = false;
            standardUiCapturedPress = false;
            return new HandData(prevWorldPos, Vector3.zero, false, timestamp, KISHand.Mouse, false);
        }
    }

    /// <summary>
    /// 前面管理パネル（入力設定パネル・評価パネル等）の背景クリックが背後KIS操作へ貫通しないようにするマーカーです（Phase 3.2）。
    /// 非表示（activeInHierarchy == false）時は自動的に無効となります。
    /// </summary>
    public class KISStandardUIMouseBlockSurface : MonoBehaviour
    {
        [Tooltip("ONの間、このパネル上のマウス押下は標準UI側で捕捉し、背後KISへ伝播させません。")]
        public bool blockMouseBehind = true;
    }
}
