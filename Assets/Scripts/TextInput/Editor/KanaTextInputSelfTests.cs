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

        // 5. Phase 2.6: 召喚直後の誤入力防止ガード
        KanaSummonGuard guard = default;
        guard.Begin(10f, 0.5f);
        Assert(!guard.UpdateHandState(10.1f, true, true), "Guard locked while grabbing in cooldown");
        Assert(!guard.UpdateHandState(10.2f, true, false), "Guard stays locked on open hand before cooldown");
        Assert(!guard.UpdateHandState(10.3f, true, true), "Guard stays locked if re-grabbed before cooldown");
        Assert(!guard.UpdateHandState(10.6f, true, true), "Guard stays locked after cooldown if still grabbing");
        Assert(!guard.UpdateHandState(10.7f, false, false), "Guard never unlocks on tracking loss pseudo-release");
        Assert(guard.UpdateHandState(10.8f, true, false), "Guard unlocks on tracked open hand after cooldown");
        Assert(guard.CanAcceptNewGrab(10.8f, true), "Guard accepts new grab after unlock");

        // 6. Phase 2.6: カメラ可視範囲∩Canvasでの入力欄回避配置
        Rect camVisible = new Rect(-355f, -133f, 710f, 400f);
        Rect canvasBounds = new Rect(-250f, -250f, 500f, 500f);
        Rect effective = KanaRingLayoutMath.IntersectRects(canvasBounds, camVisible, camVisible);
        Assert(Mathf.Abs(effective.yMin - (-133f)) < 0.1f && Mathf.Abs(effective.yMax - 250f) < 0.1f, "Camera/Canvas intersection");

        Rect inputFieldRect = new Rect(-80f, 160f, 160f, 30f);
        KanaRingLayoutMath.CalculatePlacementAroundInputField(
            effective, inputFieldRect, new Vector2(-115f, -115f), new Vector2(215f, 115f),
            12f, 14f, 0.65f, out Vector2 placedCenter, out float placedScale);
        Assert(placedCenter.y + 115f * placedScale <= inputFieldRect.yMin + 0.1f, "Keyboard placed below inputField without overlap");
        Assert(placedCenter.y - 115f * placedScale >= effective.yMin + 11.9f, "Keyboard bottom stays inside camera visible bounds");

        // 7. Phase 2.6: メインリング回転ロジック（角度差分・デッドゾーン・慣性・即停止）
        KanaRingRotationLogic rot = default;
        rot.Reset(0f);
        rot.BeginDrag(new Vector2(100f, 0f));
        Assert(!rot.UpdateDrag(new Vector2(99.98f, 1f), Vector2.zero, 0.016f, 1.5f, 1.2f), "Rotation ignores tiny jitter below threshold");
        Assert(rot.UpdateDrag(new Vector2(86.6f, 50f), Vector2.zero, 0.016f, 1.5f, 1.2f), "Rotation responds to clear angular motion");
        Assert(rot.CurrentAngleDeg > 20f, "Rotation angle increases");
        rot.EndDrag();
        Assert(rot.HasInertia, "Rotation has inertia after drag");
        rot.StopImmediately();
        Assert(!rot.HasInertia && !rot.IsDragging, "StopImmediately clears inertia and drag");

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
