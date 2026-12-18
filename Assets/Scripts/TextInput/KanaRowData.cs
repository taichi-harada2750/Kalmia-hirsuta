using System;
using UnityEngine;

/// <summary>
/// かな文字盤の10行を識別します。
/// 既存シーンのシリアライズ互換性を保つため、A = 0 を維持します。
/// </summary>
public enum KanaRow
{
    A = 0,
    Ka = 1,
    Sa = 2,
    Ta = 3,
    Na = 4,
    Ha = 5,
    Ma = 6,
    Ya = 7,
    Ra = 8,
    Wa = 9
}

/// <summary>
/// サブリングの5方向（中央＋斜め4方向）を表します。
/// 表示配置と角度判定で共通利用します。
/// </summary>
public enum KanaFlickDirection
{
    Center = 0,
    TopRight = 1,
    BottomRight = 2,
    BottomLeft = 3,
    TopLeft = 4
}

/// <summary>
/// 1行分の表示ラベルと5方向の候補文字を保持するデータ構造です。
/// 疎な行の未割当方向は空文字列として扱います。
/// </summary>
[Serializable]
public struct KanaRowEntry
{
    public KanaRow row;
    public string rowLabel;
    public string center;
    public string topRight;
    public string bottomRight;
    public string bottomLeft;
    public string topLeft;

    public KanaRowEntry(
        KanaRow row,
        string rowLabel,
        string center,
        string topRight,
        string bottomRight,
        string bottomLeft,
        string topLeft)
    {
        this.row = row;
        this.rowLabel = rowLabel;
        this.center = center ?? string.Empty;
        this.topRight = topRight ?? string.Empty;
        this.bottomRight = bottomRight ?? string.Empty;
        this.bottomLeft = bottomLeft ?? string.Empty;
        this.topLeft = topLeft ?? string.Empty;
    }

    public string GetCharacter(KanaFlickDirection direction)
    {
        switch (direction)
        {
            case KanaFlickDirection.Center:
                return center ?? string.Empty;
            case KanaFlickDirection.TopRight:
                return topRight ?? string.Empty;
            case KanaFlickDirection.BottomRight:
                return bottomRight ?? string.Empty;
            case KanaFlickDirection.BottomLeft:
                return bottomLeft ?? string.Empty;
            case KanaFlickDirection.TopLeft:
                return topLeft ?? string.Empty;
            default:
                return string.Empty;
        }
    }

    public bool TryGetCharacter(KanaFlickDirection direction, out string character)
    {
        character = GetCharacter(direction);
        return !string.IsNullOrEmpty(character);
    }
}

/// <summary>
/// 全10行のデフォルトかな配列と、表示・判定で共有する方向テーブルを提供します。
/// </summary>
public static class KanaTable
{
    public static readonly KanaFlickDirection[] AllDirections =
    {
        KanaFlickDirection.Center,
        KanaFlickDirection.TopRight,
        KanaFlickDirection.BottomRight,
        KanaFlickDirection.BottomLeft,
        KanaFlickDirection.TopLeft
    };

    public static KanaRowEntry[] CreateDefaultRows()
    {
        return new[]
        {
            new KanaRowEntry(KanaRow.A,  "あ", "あ", "い", "う", "え", "お"),
            new KanaRowEntry(KanaRow.Ka, "か", "か", "き", "く", "け", "こ"),
            new KanaRowEntry(KanaRow.Sa, "さ", "さ", "し", "す", "せ", "そ"),
            new KanaRowEntry(KanaRow.Ta, "た", "た", "ち", "つ", "て", "と"),
            new KanaRowEntry(KanaRow.Na, "な", "な", "に", "ぬ", "ね", "の"),
            new KanaRowEntry(KanaRow.Ha, "は", "は", "ひ", "ふ", "へ", "ほ"),
            new KanaRowEntry(KanaRow.Ma, "ま", "ま", "み", "む", "め", "も"),
            new KanaRowEntry(KanaRow.Ya, "や", "や", "",   "ゆ", "",   "よ"),
            new KanaRowEntry(KanaRow.Ra, "ら", "ら", "り", "る", "れ", "ろ"),
            new KanaRowEntry(KanaRow.Wa, "わ", "わ", "",   "を", "",   "ん"),
        };
    }

    public static bool TryFindRow(KanaRowEntry[] rows, KanaRow targetRow, out KanaRowEntry entry)
    {
        if (rows != null)
        {
            for (int i = 0; i < rows.Length; i++)
            {
                if (rows[i].row == targetRow)
                {
                    entry = rows[i];
                    return true;
                }
            }
        }

        entry = default;
        return false;
    }

    /// <summary>
    /// サブリング上の各方向の単位ベクトルを返します。
    /// 配置とフリック角度判定で必ずこの定義を共有します。
    /// </summary>
    public static Vector2 GetDirectionUnitVector(KanaFlickDirection direction)
    {
        const float diag = 0.70710678f; // 1 / sqrt(2)
        switch (direction)
        {
            case KanaFlickDirection.TopRight:
                return new Vector2(diag, diag);
            case KanaFlickDirection.BottomRight:
                return new Vector2(diag, -diag);
            case KanaFlickDirection.BottomLeft:
                return new Vector2(-diag, -diag);
            case KanaFlickDirection.TopLeft:
                return new Vector2(-diag, diag);
            default:
                return Vector2.zero;
        }
    }

    public static Vector2 GetDirectionOffset(KanaFlickDirection direction, float radius)
    {
        return GetDirectionUnitVector(direction) * Mathf.Max(0f, radius);
    }
}

/// <summary>
/// 位置差に基づくフリック方向判定（デッドゾーン＋距離/角度ヒステリシス付き）。
/// </summary>
public static class KanaFlickDirectionResolver
{
    /// <summary>
    /// Grab開始位置からの2Dローカル差分と直前の方向から、次のフリック方向を算出します。
    /// </summary>
    public static KanaFlickDirection Resolve(
        Vector2 localDelta,
        KanaFlickDirection currentDirection,
        float deadZone,
        float deadZoneHysteresis = 4f,
        float angleHysteresisDeg = 10f)
    {
        float safeDeadZone = Mathf.Max(0f, deadZone);
        float safeDeadZoneHysteresis = Mathf.Clamp(deadZoneHysteresis, 0f, safeDeadZone * 0.5f);
        float distance = localDelta.magnitude;

        if (currentDirection == KanaFlickDirection.Center)
        {
            if (distance < safeDeadZone)
                return KanaFlickDirection.Center;
        }
        else
        {
            float returnThreshold = Mathf.Max(0f, safeDeadZone - safeDeadZoneHysteresis);
            if (distance < returnThreshold)
                return KanaFlickDirection.Center;
        }

        float angleDeg = Mathf.Atan2(localDelta.y, localDelta.x) * Mathf.Rad2Deg;
        KanaFlickDirection rawDirection = ResolveQuadrant(angleDeg);

        if (currentDirection == KanaFlickDirection.Center || currentDirection == rawDirection)
            return rawDirection;

        // 軸上の境界付近（0°, 90°, -90°, ±180°）でのチラつきを抑える角度ヒステリシス
        float safeAngleHysteresis = Mathf.Clamp(angleHysteresisDeg, 0f, 35f);
        float currentCenterAngle = GetDirectionCenterAngleDeg(currentDirection);
        float diffFromCurrentCenter = Mathf.Abs(Mathf.DeltaAngle(currentCenterAngle, angleDeg));

        if (diffFromCurrentCenter <= 45f + safeAngleHysteresis)
            return currentDirection;

        return rawDirection;
    }

    public static KanaFlickDirection ResolveQuadrant(float angleDeg)
    {
        if (angleDeg >= 0f && angleDeg < 90f)
            return KanaFlickDirection.TopRight;
        if (angleDeg >= -90f && angleDeg < 0f)
            return KanaFlickDirection.BottomRight;
        if (angleDeg >= -180f && angleDeg < -90f)
            return KanaFlickDirection.BottomLeft;
        return KanaFlickDirection.TopLeft;
    }

    public static float GetDirectionCenterAngleDeg(KanaFlickDirection direction)
    {
        switch (direction)
        {
            case KanaFlickDirection.TopRight:
                return 45f;
            case KanaFlickDirection.BottomRight:
                return -45f;
            case KanaFlickDirection.BottomLeft:
                return -135f;
            case KanaFlickDirection.TopLeft:
                return 135f;
            default:
                return 0f;
        }
    }
}

/// <summary>
/// 円形レイアウトおよび画面内クランプの純粋な幾何計算を提供します。
/// </summary>
public static class KanaRingLayoutMath
{
    /// <summary>
    /// theta = startAngle + i * 360 / N
    /// x = R * sin(theta), y = R * cos(theta)
    /// startAngle = 0 で上が index 0、時計回りに配置されます。
    /// </summary>
    public static Vector2 CalculateRingPosition(int index, int count, float radius, float startAngleDeg = 0f)
    {
        if (count <= 0)
            return Vector2.zero;

        float angleDeg = startAngleDeg + (360f * index / count);
        float angleRad = angleDeg * Mathf.Deg2Rad;
        return new Vector2(
            radius * Mathf.Sin(angleRad),
            radius * Mathf.Cos(angleRad));
    }

    /// <summary>
    /// 隣接するキーの中心間距離 2 * R * sin(pi / N) を返します。
    /// </summary>
    public static float CalculateAdjacentCenterDistance(int count, float radius)
    {
        if (count <= 1)
            return 0f;

        return 2f * Mathf.Max(0f, radius) * Mathf.Sin(Mathf.PI / count);
    }

    /// <summary>
    /// 親矩形のローカル境界内に文字盤全体の外接矩形（中心基準の min/max）が収まるよう、
    /// 必要なスケールとクランプ後の位置を算出します。
    /// </summary>
    public static void FitBoundsInParent(
        Rect parentRect,
        Vector2 desiredCenter,
        Vector2 localBoundsMin,
        Vector2 localBoundsMax,
        float margin,
        float minScale,
        out Vector2 fittedCenter,
        out float fittedScale)
    {
        float safeMargin = Mathf.Max(0f, margin);
        float availWidth = Mathf.Max(1f, parentRect.width - safeMargin * 2f);
        float availHeight = Mathf.Max(1f, parentRect.height - safeMargin * 2f);

        float contentWidth = Mathf.Max(1f, localBoundsMax.x - localBoundsMin.x);
        float contentHeight = Mathf.Max(1f, localBoundsMax.y - localBoundsMin.y);

        float scaleX = availWidth / contentWidth;
        float scaleY = availHeight / contentHeight;
        fittedScale = Mathf.Clamp(Mathf.Min(1f, Mathf.Min(scaleX, scaleY)), Mathf.Clamp(minScale, 0.1f, 1f), 1f);

        float scaledMinX = localBoundsMin.x * fittedScale;
        float scaledMaxX = localBoundsMax.x * fittedScale;
        float scaledMinY = localBoundsMin.y * fittedScale;
        float scaledMaxY = localBoundsMax.y * fittedScale;

        float minCenterX = parentRect.xMin + safeMargin - scaledMinX;
        float maxCenterX = parentRect.xMax - safeMargin - scaledMaxX;
        float minCenterY = parentRect.yMin + safeMargin - scaledMinY;
        float maxCenterY = parentRect.yMax - safeMargin - scaledMaxY;

        float x = minCenterX <= maxCenterX
            ? Mathf.Clamp(desiredCenter.x, minCenterX, maxCenterX)
            : (minCenterX + maxCenterX) * 0.5f;

        float y = minCenterY <= maxCenterY
            ? Mathf.Clamp(desiredCenter.y, minCenterY, maxCenterY)
            : (minCenterY + maxCenterY) * 0.5f;

        fittedCenter = new Vector2(x, y);
    }
}
