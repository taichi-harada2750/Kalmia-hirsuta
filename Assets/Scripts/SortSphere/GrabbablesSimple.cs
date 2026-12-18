using UnityEngine;

/// <summary>Block Sorting 用の掴めるオブジェクト。接触している手と、実際に保持している手を分けて扱う。</summary>
public class GrabbableSimple : MonoBehaviour
{
    private enum HandSide { None, Left, Right }

    [Header("Release 判定")]
    [SerializeField, Min(0f), Tooltip("Grab 解除がこの時間以上継続したときに Release を確定します。")]
    private float releaseGraceDuration = 0.15f;

    private Transform leftHandCandidate;
    private Transform rightHandCandidate;
    private bool isHeld;
    private HandSide holdingHand = HandSide.None;
    private Transform heldHandTransform;
    private float releaseTimer;
    private bool hasBeenClassified;

    private static GrabbableSimple leftHandHolding;
    private static GrabbableSimple rightHandHolding;

    public bool IsHeld => isHeld;

    private void Update()
    {
        if (!isHeld)
        {
            TryBeginGrab();
            return;
        }

        // トラッキング消失中は最後の位置を維持し、Release 猶予も進めない。
        if (!IsTracked(holdingHand)) return;
        if (heldHandTransform != null) transform.position = heldHandTransform.position;

        if (IsGrabbing(holdingHand))
        {
            releaseTimer = 0f;
            return;
        }

        releaseTimer += Time.deltaTime;
        if (releaseTimer >= releaseGraceDuration) ReleaseAndClassify();
    }

    private void OnTriggerEnter(Collider other) => SetHandCandidate(other, true);
    private void OnTriggerStay(Collider other) => SetHandCandidate(other, true);

    private void OnTriggerExit(Collider other)
    {
        // 保持中の追従先は Grab 成立時に確定済みなので、ここで解除しない。
        SetHandCandidate(other, false);
    }

    private void OnDisable() => ClearHeldState();
    private void OnDestroy() => ClearHeldState();
    private void OnApplicationQuit() => ClearHeldState();

    private void TryBeginGrab()
    {
        // 両手が同時に候補の場合も左を優先して決定し、フレーム順での上書きを防ぐ。
        if (CanGrab(HandSide.Left, leftHandCandidate)) BeginGrab(HandSide.Left, leftHandCandidate);
        else if (CanGrab(HandSide.Right, rightHandCandidate)) BeginGrab(HandSide.Right, rightHandCandidate);
    }

    private bool CanGrab(HandSide hand, Transform candidate)
    {
        return candidate != null && IsTracked(hand) && IsGrabbing(hand) && GetHoldingObject(hand) == null;
    }

    private void BeginGrab(HandSide hand, Transform handTransform)
    {
        isHeld = true;
        holdingHand = hand;
        heldHandTransform = handTransform;
        releaseTimer = 0f;
        if (hand == HandSide.Left) leftHandHolding = this;
        else rightHandHolding = this;
    }

    private void ReleaseAndClassify()
    {
        ClearHeldState();
        ClassificationZone.TryClassifyReleasedObject(this);
    }

    private void ClearHeldState()
    {
        if (holdingHand == HandSide.Left && leftHandHolding == this) leftHandHolding = null;
        else if (holdingHand == HandSide.Right && rightHandHolding == this) rightHandHolding = null;
        isHeld = false;
        holdingHand = HandSide.None;
        heldHandTransform = null;
        releaseTimer = 0f;
    }

    internal bool TryMarkClassified()
    {
        if (hasBeenClassified) return false;
        hasBeenClassified = true;
        return true;
    }

    internal void CancelClassification() => hasBeenClassified = false;

    private void SetHandCandidate(Collider other, bool isEntering)
    {
        HandSide side = GetHandSide(other);
        if (side == HandSide.Left)
        {
            if (isEntering) leftHandCandidate = other.transform;
            else if (leftHandCandidate == other.transform) leftHandCandidate = null;
        }
        else if (side == HandSide.Right)
        {
            if (isEntering) rightHandCandidate = other.transform;
            else if (rightHandCandidate == other.transform) rightHandCandidate = null;
        }
    }

    private static HandSide GetHandSide(Collider other)
    {
        if (other == null) return HandSide.None;
        if (other.name.Contains("Left")) return HandSide.Left;
        if (other.name.Contains("Right")) return HandSide.Right;
        return HandSide.None;
    }

    private static bool IsGrabbing(HandSide hand) => hand == HandSide.Left ? PalmDataManager.LeftGrabbing : PalmDataManager.RightGrabbing;
    private static bool IsTracked(HandSide hand) => hand == HandSide.Left ? PalmDataManager.LeftTracked : PalmDataManager.RightTracked;
    private static GrabbableSimple GetHoldingObject(HandSide hand) => hand == HandSide.Left ? leftHandHolding : rightHandHolding;
}
