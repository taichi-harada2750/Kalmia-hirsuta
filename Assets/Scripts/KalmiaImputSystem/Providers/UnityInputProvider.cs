using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using KIS.Core;

namespace KIS.Providers
{
    /// <summary>
    /// 物理マウスを第3の手（KISHand.Mouse）としてKISへ供給するプロバイダーです（Phase 3.2）。
    /// ・明示的な参照カメラとUI操作平面（Transformまたは互換uiZPosition）のレイ交差でワールド座標を算出します。
    /// ・透視/平行投影、傾斜カメラ、解像度変更に対応し、無関係カメラへの自動フォールバックを行いません。
    /// ・フォーカス喪失・画面外・無効交差・停止時は非追跡化し、復帰時の速度初期化とボタン再アームを行います。
    /// ・前面の操作可能なUnity標準UIがマウス押下を捕捉した場合、解放/取消まで背後KISへのGrab伝播を抑止します。
    /// </summary>
    public class UnityInputProvider : MonoBehaviour, IInputProvider
    {
        public event Action<HandData> OnLeftHandUpdated;
        public event Action<HandData> OnRightHandUpdated;
        public event Action<HandData> OnMouseUpdated;

        [Header("Cursor & Plane")]
        [Tooltip("物理判定用マウスカーソルオブジェクト（SphereCollider等）。Inspectorの明示参照を優先し名前検索を行いません。")]
        public Transform mouseCursorTransform;

        [Tooltip("マウス座標変換に使う参照カメラ。未指定時のみアクティブなCamera.mainを使用します（他カメラへ自動フォールバックしません）。")]
        [SerializeField] private Camera referenceCamera;

        [Tooltip("UI操作平面として使用するTransform（任意）。未指定時はZ=uiZPositionのXY平面を使用します。")]
        [SerializeField] private Transform interactionPlaneTransform;

        [Tooltip("interactionPlaneTransform未指定時の互換UI平面Z座標（既定0）。")]
        public float uiZPosition = 0f;

        [Header("Diagnostics")]
        [SerializeField] private bool enableDiagnosticLogs = false;

        private static readonly HashSet<GameObject> PhysicalCursorRegistry = new HashSet<GameObject>();
        private static readonly List<RaycastResult> UiRaycastBuffer = new List<RaycastResult>(16);
        private static PointerEventData cachedPointerEventData;
        private static EventSystem cachedEventSystem;
        private static UnityInputProvider activeInstance;

        private KISMouseTrackingState trackingState;
        private bool missingCameraWarningLogged;

        public Camera ReferenceCamera => ResolveReferenceCamera();
        public Transform InteractionPlaneTransform => interactionPlaneTransform;
        public bool IsMouseTracked => trackingState.IsTracked;
        public bool IsMouseCapturedByStandardUI => trackingState.IsStandardUiCaptured;

        public static bool AnyMouseCapturedByStandardUI =>
            activeInstance != null && activeInstance.isActiveAndEnabled && activeInstance.IsMouseCapturedByStandardUI;

        public static bool IsPhysicalMouseCursorObject(GameObject obj)
        {
            return obj != null && PhysicalCursorRegistry.Contains(obj);
        }

        private void OnEnable()
        {
            activeInstance = this;
            RegisterPhysicalCursor();
        }

        private void OnDisable()
        {
            if (activeInstance == this)
                activeInstance = null;

            HandData untracked = trackingState.ForceUntracked(Time.time);
            OnMouseUpdated?.Invoke(untracked);
            UnregisterPhysicalCursor();
        }

        private void OnDestroy()
        {
            if (activeInstance == this)
                activeInstance = null;

            UnregisterPhysicalCursor();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus && isActiveAndEnabled)
            {
                HandData untracked = trackingState.ForceUntracked(Time.time);
                OnMouseUpdated?.Invoke(untracked);
            }
        }

        public void Initialize()
        {
            RegisterPhysicalCursor();

            if (mouseCursorTransform != null)
            {
                // 既存のCollider寸法・Rigidbodyは保護し、不足時のみ補完する
                if (mouseCursorTransform.GetComponent<Collider>() == null)
                {
                    var col = mouseCursorTransform.gameObject.AddComponent<SphereCollider>();
                    col.radius = 0.5f;
                    col.isTrigger = true;
                    Debug.LogWarning("[KIS] mouseCursorTransformにColliderがなかったため自動追加しました。");
                }
                if (mouseCursorTransform.GetComponent<Rigidbody>() == null)
                {
                    var rb = mouseCursorTransform.gameObject.AddComponent<Rigidbody>();
                    rb.isKinematic = true;
                    rb.useGravity = false;
                }
            }

            if (enableDiagnosticLogs)
                Debug.Log("[KIS] UnityInputProvider (Mouse) Initialized.");
        }

        public void UpdateProvider()
        {
            if (!isActiveAndEnabled)
                return;

            bool hasFocus = Application.isFocused;
            Camera cam = ResolveReferenceCamera();
            Vector2 mouseScreen = Input.mousePosition;
            bool rawLeftDown = Input.GetMouseButton(0);

            bool hasValidTarget = false;
            Vector3 worldPos = trackingState.LastWorldPos;

            if (hasFocus && cam != null)
            {
                Plane plane = KISMousePlaneMath.CreateInteractionPlane(interactionPlaneTransform, uiZPosition);
                hasValidTarget = KISMousePlaneMath.TryScreenPointToPlaneWorld(cam, mouseScreen, plane, out worldPos);
            }
            else if (cam == null && !missingCameraWarningLogged)
            {
                missingCameraWarningLogged = true;
                Debug.LogWarning("[KIS] UnityInputProvider: 参照カメラが未設定または非アクティブのためMouse入力を非追跡化しています。");
            }

            bool overBlockingUi = hasValidTarget && IsPointerOverInteractableStandardUI(mouseScreen);
            HandData data = trackingState.Evaluate(
                hasValidTarget,
                worldPos,
                rawLeftDown,
                overBlockingUi,
                Time.deltaTime,
                Time.time);

            if (data.isTracked && mouseCursorTransform != null)
            {
                mouseCursorTransform.position = data.position;
            }

            OnMouseUpdated?.Invoke(data);
        }

        private Camera ResolveReferenceCamera()
        {
            if (referenceCamera != null)
                return referenceCamera.isActiveAndEnabled ? referenceCamera : null;

            Camera mainCam = Camera.main;
            return mainCam != null && mainCam.isActiveAndEnabled ? mainCam : null;
        }

        private void RegisterPhysicalCursor()
        {
            if (mouseCursorTransform != null)
                PhysicalCursorRegistry.Add(mouseCursorTransform.gameObject);
        }

        private void UnregisterPhysicalCursor()
        {
            if (mouseCursorTransform != null)
                PhysicalCursorRegistry.Remove(mouseCursorTransform.gameObject);
        }

        /// <summary>
        /// 最前面のRaycast対象が操作可能なUnity標準UI（Button/InputField/Slider/DragHandle/管理パネル等）かを判定します。
        /// 背景Canvasや装飾用Imageのみの場合はfalseを返し、背後KIS操作を遮断しません。
        /// ただしキーボード召喚トリガー付き入力欄の召喚前HoldはKIS側へ通します。
        /// </summary>
        public static bool IsPointerOverInteractableStandardUI(Vector2 screenPosition)
        {
            EventSystem es = EventSystem.current;
            if (es == null || !es.isActiveAndEnabled)
                return false;

            if (cachedPointerEventData == null || cachedEventSystem != es)
            {
                cachedEventSystem = es;
                cachedPointerEventData = new PointerEventData(es);
            }

            cachedPointerEventData.Reset();
            cachedPointerEventData.position = screenPosition;

            UiRaycastBuffer.Clear();
            es.RaycastAll(cachedPointerEventData, UiRaycastBuffer);

            for (int i = 0; i < UiRaycastBuffer.Count; i++)
            {
                GameObject hitObj = UiRaycastBuffer[i].gameObject;
                if (hitObj == null || !hitObj.activeInHierarchy)
                    continue;

                // かな文字盤の召喚トリガーが付いている入力欄は、KIS Holdによる召喚契約を妨げない
                if (hitObj.GetComponentInParent<TextFieldKeyboardSummonTrigger>() != null)
                    return false;

                // 前面管理パネルの明示的ブロック領域（非表示時はactiveInHierarchy==falseで自動除外）
                KISStandardUIMouseBlockSurface blockSurface = hitObj.GetComponentInParent<KISStandardUIMouseBlockSurface>();
                if (blockSurface != null && blockSurface.isActiveAndEnabled && blockSurface.blockMouseBehind)
                    return true;

                // 操作可能な標準Selectable（Button, Toggle, Slider, TMP_InputField等）
                Selectable selectable = hitObj.GetComponentInParent<Selectable>();
                if (selectable != null && selectable.isActiveAndEnabled && selectable.IsInteractable())
                    return true;

                // ドラッグハンドル（KanaPanelDragHandle等）
                IBeginDragHandler dragHandler = hitObj.GetComponentInParent<IBeginDragHandler>();
                if (dragHandler is Behaviour dragBehaviour && dragBehaviour.isActiveAndEnabled)
                    return true;
            }

            return false;
        }
    }
}
