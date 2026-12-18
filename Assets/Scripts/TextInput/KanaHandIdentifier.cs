using UnityEngine;
using KIS.Core;

/// <summary>
/// 入力欄・行キー・編集キー・閉じるキーで共通利用するカーソル手識別ヘルパーです。
/// 名前文字列のみに依存せず、PalmVisualizer.handType を最優先で参照し、
/// 見つからない場合のみ親を含めたオブジェクト名からフォールバック判定します。
/// </summary>
public static class KanaHandIdentifier
{
    public static bool TryGetHand(Collider other, out KISHand hand)
    {
        if (other == null)
        {
            hand = default;
            return false;
        }

        // 1. 最優先：自身または親にある PalmVisualizer の handType を直接参照
        PalmVisualizer visualizer = other.GetComponentInParent<PalmVisualizer>();
        if (visualizer != null)
        {
            hand = visualizer.handType == PalmVisualizer.HandType.Right
                ? KISHand.Right
                : KISHand.Left;
            return true;
        }

        // 2. フォールバック：自身および親（最大3階層）のオブジェクト名で判定（MouseCursor等）
        Transform current = other.transform;
        for (int depth = 0; depth < 4 && current != null; depth++)
        {
            string objName = current.name;
            if (!string.IsNullOrEmpty(objName))
            {
                if (objName.IndexOf("Right", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    hand = KISHand.Right;
                    return true;
                }

                if (objName.IndexOf("Left", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    hand = KISHand.Left;
                    return true;
                }

                if (objName.IndexOf("Mouse", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    hand = KISHand.Mouse;
                    return true;
                }
            }

            current = current.parent;
        }

        hand = default;
        return false;
    }
}
