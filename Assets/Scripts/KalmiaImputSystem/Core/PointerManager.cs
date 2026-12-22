using UnityEngine;

namespace KIS.Core
{
    ///<summary>
    /// 手の座標・状態を統一的に管理(PalmDataManagerの後継)
    ///</summary>
    public class PointerManager
    {
        public Vector3 LeftPos => leftPos;
        public Vector3 RightPos => rightPos;
        public Vector3 MousePos => mousePos;
        public Vector3 MouseVelocity => MouseTracked ? mouseVelocity : Vector3.zero;
        public bool LeftGrab => leftGrab && LeftTracked;
        public bool RightGrab => rightGrab && RightTracked;
        public bool MouseGrab => mouseGrab && MouseTracked;
        public bool LeftTracked => IsTracked(leftLastUpdateTime, leftReportedTracked, Time.time);
        public bool RightTracked => IsTracked(rightLastUpdateTime, rightReportedTracked, Time.time);
        public bool MouseTracked => IsTracked(mouseLastUpdateTime, mouseReportedTracked, Time.time);

        private const float smooth = 0.3f;
        private const float trackingTimeout = 0.25f;

        private float leftLastUpdateTime = -1f;
        private float rightLastUpdateTime = -1f;
        private float mouseLastUpdateTime = -1f;
        private Vector3 leftPos;
        private Vector3 rightPos;
        private Vector3 mousePos;
        private Vector3 mouseVelocity;
        private bool leftGrab;
        private bool rightGrab;
        private bool mouseGrab;
        private bool leftReportedTracked;
        private bool rightReportedTracked;
        private bool mouseReportedTracked;

        public void UpdateLeft(Vector3 newpos, bool grab, bool tracked = true)
        {
            UpdateLeft(newpos, grab, tracked, Time.time);
        }

        public void UpdateLeft(Vector3 newpos, bool grab, bool tracked, float currentTime)
        {
            UpdatePosition(ref leftLastUpdateTime, newpos, tracked,
                ref leftPos, ref leftReportedTracked, currentTime);
            leftGrab = grab;
        }

        public void UpdateRight(Vector3 newpos, bool grab, bool tracked = true)
        {
            UpdateRight(newpos, grab, tracked, Time.time);
        }

        public void UpdateRight(Vector3 newpos, bool grab, bool tracked, float currentTime)
        {
            UpdatePosition(ref rightLastUpdateTime, newpos, tracked,
                ref rightPos, ref rightReportedTracked, currentTime);
            rightGrab = grab;
        }

        public void UpdateMouse(Vector3 newpos, bool grab, bool tracked = true)
        {
            UpdateMouse(newpos, Vector3.zero, grab, tracked, Time.time);
        }

        public void UpdateMouse(Vector3 newpos, Vector3 velocity, bool grab, bool tracked = true)
        {
            UpdateMouse(newpos, velocity, grab, tracked, Time.time);
        }

        /// <summary>
        /// マウスは原則平滑化せず、描画位置・Collider位置・KIS配信座標を一致させます（Phase 3.2）。
        /// 速度も保持し、非追跡時は速度・Grabを即時リセットします。
        /// </summary>
        public void UpdateMouse(Vector3 newpos, Vector3 velocity, bool grab, bool tracked, float currentTime)
        {
            if (tracked)
            {
                mousePos = newpos;
                mouseVelocity = velocity;
                mouseLastUpdateTime = currentTime;
                mouseGrab = grab;
            }
            else
            {
                mouseVelocity = Vector3.zero;
                mouseGrab = false;
            }

            mouseReportedTracked = tracked;
        }

        public bool IsMouseTrackedAt(float currentTime) => IsTracked(mouseLastUpdateTime, mouseReportedTracked, currentTime);
        public bool IsMouseGrabbingAt(float currentTime) => mouseGrab && IsMouseTrackedAt(currentTime);
        public Vector3 GetMouseVelocityAt(float currentTime) => IsMouseTrackedAt(currentTime) ? mouseVelocity : Vector3.zero;

        private static void UpdatePosition(ref float lastUpdateTime, Vector3 newPosition,
            bool tracked, ref Vector3 position, ref bool reportedTracked, float currentTime)
        {
            if (tracked)
            {
                position = Vector3.Lerp(position, newPosition, smooth);
                lastUpdateTime = currentTime;
            }

            reportedTracked = tracked;
        }

        private static bool IsTracked(float lastUpdateTime, bool reportedTracked, float currentTime)
        {
            return reportedTracked && lastUpdateTime >= 0f &&
                currentTime - lastUpdateTime <= trackingTimeout;
        }

    }
}
