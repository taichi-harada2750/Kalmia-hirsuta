using System.Collections.Generic;
using UnityEngine;
using KIS.Core;

public enum KanaRow
{
    A
}

/// <summary>
/// 行キーに重なっているカーソルの手だけを記録します。
/// Grab、Hold、Releaseの判定は行わず、KanaRingControllerへHover状態を通知します。
/// </summary>
public class KanaRowTrigger : MonoBehaviour
{
    [SerializeField] private KanaRingController ringController;
    [SerializeField] private KanaRow row = KanaRow.A;

    private readonly Dictionary<int, KISHand> hoveringPointers =
        new Dictionary<int, KISHand>();

    public KanaRow Row => row;

    private void Awake()
    {
        if (ringController == null)
            ringController = GetComponentInParent<KanaRingController>();
    }

    private void OnTriggerEnter(Collider other)
    {
        RegisterPointer(other);
    }

    private void OnTriggerStay(Collider other)
    {
        RegisterPointer(other);
    }

    private void OnTriggerExit(Collider other)
    {
        if (!TryGetHand(other, out KISHand hand))
            return;

        hoveringPointers.Remove(other.GetInstanceID());
        NotifyHoverChanged(hand);
    }

    private void OnDisable()
    {
        foreach (KISHand hand in hoveringPointers.Values)
            ringController?.SetRowHover(row, hand, false);

        hoveringPointers.Clear();
    }

    public bool IsHovering(KISHand hand)
    {
        foreach (KISHand hoveringHand in hoveringPointers.Values)
        {
            if (hoveringHand == hand)
                return true;
        }

        return false;
    }

    private void RegisterPointer(Collider other)
    {
        if (!TryGetHand(other, out KISHand hand))
            return;

        hoveringPointers[other.GetInstanceID()] = hand;
        ringController?.SetRowHover(row, hand, true);
    }

    private void NotifyHoverChanged(KISHand hand)
    {
        ringController?.SetRowHover(row, hand, IsHovering(hand));
    }

    private static bool TryGetHand(Collider other, out KISHand hand)
    {
        if (other != null && other.name.Contains("Right"))
        {
            hand = KISHand.Right;
            return true;
        }

        if (other != null && other.name.Contains("Left"))
        {
            hand = KISHand.Left;
            return true;
        }

        if (other != null && other.name.Contains("Mouse"))
        {
            hand = KISHand.Mouse;
            return true;
        }

        hand = default(KISHand);
        return false;
    }
}
