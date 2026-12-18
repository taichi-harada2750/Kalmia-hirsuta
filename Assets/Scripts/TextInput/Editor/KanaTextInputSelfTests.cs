using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 文字テーブル・フリック方向判定・濁点/小文字変換・円形レイアウト計算の
/// 純粋ロジックを検証するEditor内セルフテストです。
/// </summary>
public static class KanaTextInputSelfTests
{
    [MenuItem("Tools/Kalmia/TextInput/Run Pure Logic Tests")]
    public static void RunAll()
    {
        List<string> failures = new List<string>();
        int passed = 0;

        void Assert(bool condition, string name)
        {
            if (condition) passed++;
            else failures.Add(name);
        }

        // 1. 全10行テーブル・疎な行の検証
        KanaRowEntry[] rows = KanaTable.CreateDefaultRows();
        Assert(rows.Length == 10, "KanaTable has 10 rows");
        Assert(rows[0].row == KanaRow.A && rows[0].center == "あ", "Row 0 is A(あ)");
        Assert(KanaTable.TryFindRow(rows, KanaRow.Ya, out KanaRowEntry ya) &&
            ya.TryGetCharacter(KanaFlickDirection.Center, out string yaC) && yaC == "や" &&
            !ya.TryGetCharacter(KanaFlickDirection.TopRight, out _) &&
            ya.TryGetCharacter(KanaFlickDirection.BottomRight, out string yu) && yu == "ゆ" &&
            !ya.TryGetCharacter(KanaFlickDirection.BottomLeft, out _) &&
            ya.TryGetCharacter(KanaFlickDirection.TopLeft, out string yo) && yo == "よ",
            "Ya row sparse mapping");
        Assert(KanaTable.TryFindRow(rows, KanaRow.Wa, out KanaRowEntry wa) &&
            wa.TryGetCharacter(KanaFlickDirection.Center, out string waC) && waC == "わ" &&
            !wa.TryGetCharacter(KanaFlickDirection.TopRight, out _) &&
            wa.TryGetCharacter(KanaFlickDirection.BottomRight, out string wo) && wo == "を" &&
            !wa.TryGetCharacter(KanaFlickDirection.BottomLeft, out _) &&
            wa.TryGetCharacter(KanaFlickDirection.TopLeft, out string nn) && nn == "ん",
            "Wa row sparse mapping");

        // 2. フリック方向判定と表示方向の一致・ヒステリシス
        foreach (KanaFlickDirection dir in KanaTable.AllDirections)
        {
            Vector2 offset = KanaTable.GetDirectionOffset(dir, 60f);
            KanaFlickDirection resolved = KanaFlickDirectionResolver.Resolve(
                offset, KanaFlickDirection.Center, deadZone: 22f);
            Assert(resolved == dir, $"Visual offset matches resolver for {dir}");
        }

        // デッドゾーン内は中央
        Assert(KanaFlickDirectionResolver.Resolve(new Vector2(10f, 10f), KanaFlickDirection.Center, 22f)
            == KanaFlickDirection.Center, "Inside deadZone stays Center");
        // 距離ヒステリシス（TopRight選択中にdeadZone付近でも維持、returnThreshold未満でCenter復帰）
        Assert(KanaFlickDirectionResolver.Resolve(new Vector2(14f, 14f), KanaFlickDirection.TopRight, 22f, 5f)
            == KanaFlickDirection.TopRight, "Distance hysteresis keeps TopRight");
        Assert(KanaFlickDirectionResolver.Resolve(new Vector2(10f, 10f), KanaFlickDirection.TopRight, 22f, 5f)
            == KanaFlickDirection.Center, "Returns to Center below returnThreshold");
        // 角度ヒステリシス（TopRightから0度を少し下回った-5度ではTopRight維持、-15度でBottomRight遷移）
        Vector2 slightDown = new Vector2(Mathf.Cos(-5f * Mathf.Deg2Rad), Mathf.Sin(-5f * Mathf.Deg2Rad)) * 50f;
        Assert(KanaFlickDirectionResolver.Resolve(slightDown, KanaFlickDirection.TopRight, 22f, 5f, 10f)
            == KanaFlickDirection.TopRight, "Angle hysteresis holds TopRight near boundary");
        Vector2 clearDown = new Vector2(Mathf.Cos(-15f * Mathf.Deg2Rad), Mathf.Sin(-15f * Mathf.Deg2Rad)) * 50f;
        Assert(KanaFlickDirectionResolver.Resolve(clearDown, KanaFlickDirection.TopRight, 22f, 5f, 10f)
            == KanaFlickDirection.BottomRight, "Angle hysteresis switches to BottomRight beyond margin");

        // 3. 濁点・半濁点・小文字変換とサロゲートペア保護
        Assert(KanaTextTransformer.TryToggleDakutenAtCaret("か", 1, 1, out string t1, out int c1) && t1 == "が" && c1 == 1, "か->が");
        Assert(KanaTextTransformer.TryToggleDakutenAtCaret("は", 1, 1, out string t2, out _) && t2 == "ば", "は->ば");
        Assert(KanaTextTransformer.TryToggleDakutenAtCaret("ば", 1, 1, out string t3, out _) && t3 == "ぱ", "ば->ぱ");
        Assert(KanaTextTransformer.TryToggleDakutenAtCaret("ぱ", 1, 1, out string t4, out _) && t4 == "は", "ぱ->は");
        Assert(KanaTextTransformer.TryToggleDakutenAtCaret("う", 1, 1, out string t5, out _) && t5 == "ゔ", "う->ゔ");
        Assert(KanaTextTransformer.TryToggleSmallKanaAtCaret("つ", 1, 1, out string t6, out _) && t6 == "っ", "つ->っ");
        Assert(KanaTextTransformer.TryToggleSmallKanaAtCaret("っ", 1, 1, out string t7, out _) && t7 == "つ", "っ->つ");
        Assert(!KanaTextTransformer.TryToggleDakutenAtCaret("あ", 1, 1, out _, out _), "あ unchanged by dakuten");
        Assert(!KanaTextTransformer.TryToggleDakutenAtCaret("😀", 2, 2, out _, out _), "Surrogate pair protected");
        Assert(!KanaTextTransformer.TryToggleDakutenAtCaret("かき", 0, 2, out _, out _), "Range selection protected");

        // 4. 円形レイアウトとクランプ計算
        Vector2 topPos = KanaRingLayoutMath.CalculateRingPosition(0, 10, 112f, 0f);
        Assert(Mathf.Abs(topPos.x) < 0.01f && Mathf.Abs(topPos.y - 112f) < 0.01f, "Index 0 is top (0, R)");
        float adj = KanaRingLayoutMath.CalculateAdjacentCenterDistance(10, 112f);
        Assert(adj > 54f, "Adjacent center distance exceeds key diameter 54");

        KanaRingLayoutMath.FitBoundsInParent(
            new Rect(-250f, -250f, 500f, 500f),
            new Vector2(240f, 240f),
            new Vector2(-140f, -140f),
            new Vector2(270f, 140f),
            10f,
            0.55f,
            out Vector2 fittedCenter,
            out float fittedScale);
        Assert(fittedCenter.x + 270f * fittedScale <= 240.1f, "Fitted right edge stays within parent bounds");
        Assert(fittedCenter.y + 140f * fittedScale <= 240.1f, "Fitted top edge stays within parent bounds");

        if (failures.Count == 0)
        {
            Debug.Log($"[KanaTextInputSelfTests] ALL PASSED ({passed}/{passed})");
        }
        else
        {
            Debug.LogError($"[KanaTextInputSelfTests] FAILED {failures.Count} / {passed + failures.Count}: {string.Join(", ", failures)}");
        }
    }
}
