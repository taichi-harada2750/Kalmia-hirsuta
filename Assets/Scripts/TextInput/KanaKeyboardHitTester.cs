using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 文字盤の座標ベースHitTestで解決されるターゲット種別です。
/// </summary>
public enum KanaHitTargetKind
{
    None = 0,
    Row = 1,
    Action = 2
}

/// <summary>
/// 座標ベースHitTestの決定的な結果を表します。
/// </summary>
public struct KanaHitTarget : IEquatable<KanaHitTarget>
{
    public KanaHitTargetKind Kind;
    public KanaRow Row;
    public KanaEditAction Action;
    public float DistanceToCenter;

    public bool IsValid => Kind != KanaHitTargetKind.None;

    public static KanaHitTarget None => new KanaHitTarget
    {
        Kind = KanaHitTargetKind.None,
        DistanceToCenter = float.PositiveInfinity
    };

    public static KanaHitTarget ForRow(KanaRow row, float distance = 0f)
    {
        return new KanaHitTarget
        {
            Kind = KanaHitTargetKind.Row,
            Row = row,
            DistanceToCenter = distance
        };
    }

    public static KanaHitTarget ForAction(KanaEditAction action, float distance = 0f)
    {
        return new KanaHitTarget
        {
            Kind = KanaHitTargetKind.Action,
            Action = action,
            DistanceToCenter = distance
        };
    }

    public bool SameTarget(KanaHitTarget other)
    {
        if (Kind != other.Kind)
            return false;

        switch (Kind)
        {
            case KanaHitTargetKind.Row:
                return Row == other.Row;
            case KanaHitTargetKind.Action:
                return Action == other.Action;
            default:
                return true;
        }
    }

    public bool Equals(KanaHitTarget other) => SameTarget(other);

    public override bool Equals(object obj) => obj is KanaHitTarget other && SameTarget(other);

    public override int GetHashCode()
    {
        unchecked
        {
            int hash = (int)Kind * 397;
            if (Kind == KanaHitTargetKind.Row) hash ^= (int)Row;
            else if (Kind == KanaHitTargetKind.Action) hash ^= (int)Action;
            return hash;
        }
    }

    public override string ToString()
    {
        switch (Kind)
        {
            case KanaHitTargetKind.Row:
                return $"Row({Row})";
            case KanaHitTargetKind.Action:
                return $"Action({Action})";
            default:
                return "None";
        }
    }
}

/// <summary>
/// 円形キー（行キー）の共通座標系における判定領域定義です。
/// </summary>
public struct KanaCircleHitArea
{
    public KanaHitTarget Target;
    public Vector2 Center;
    public float Radius;

    public KanaCircleHitArea(KanaHitTarget target, Vector2 center, float radius)
    {
        Target = target;
        Center = center;
        Radius = Mathf.Max(0f, radius);
    }
}

/// <summary>
/// 矩形キー（編集キー・閉じるキー）の共通座標系における判定領域定義です。
/// </summary>
public struct KanaRectHitArea
{
    public KanaHitTarget Target;
    public Vector2 Center;
    public Vector2 HalfSize;

    public KanaRectHitArea(KanaHitTarget target, Vector2 center, Vector2 halfSize)
    {
        Target = target;
        Center = center;
        HalfSize = new Vector2(Mathf.Max(0f, halfSize.x), Mathf.Max(0f, halfSize.y));
    }
}

/// <summary>
/// 物理Colliderに依存せず、カーソル中心座標と各キーのRectTransform領域から
/// 常に最大1つの操作対象を決定的に算出する座標ベースHitTesterです。
/// </summary>
public static class KanaKeyboardHitTester
{
    /// <summary>
    /// 共通座標系（keyboardRectローカル座標）上のカーソル中心位置に対し、
    /// 円形キーおよび矩形キーの領域判定と中心間距離比較を行い、対象を1つだけ返します。
    /// 範囲外なら None、完全同距離なら前候補維持（前候補が同距離でなければ None）とします。
    /// </summary>
    public static KanaHitTarget ResolveTarget(
        Vector2 pointerLocal,
        IReadOnlyList<KanaCircleHitArea> circleAreas,
        IReadOnlyList<KanaRectHitArea> rectAreas,
        KanaHitTarget previousTarget,
        float hysteresisMargin = 3f,
        float tieEpsilon = 0.01f)
    {
        float safeHysteresis = Mathf.Max(0f, hysteresisMargin);
        float safeTieEps = Mathf.Max(0.0001f, tieEpsilon);

        KanaHitTarget bestStrict = KanaHitTarget.None;
        float bestStrictDist = float.PositiveInfinity;
        bool strictTied = false;
        bool previousInStrictTie = false;

        bool previousWithinHysteresis = false;
        float previousHysteresisDist = float.PositiveInfinity;

        if (circleAreas != null)
        {
            for (int i = 0; i < circleAreas.Count; i++)
            {
                KanaCircleHitArea area = circleAreas[i];
                if (!area.Target.IsValid || area.Radius <= 0f)
                    continue;

                float dist = (pointerLocal - area.Center).magnitude;
                bool isPrev = previousTarget.IsValid && area.Target.SameTarget(previousTarget);

                if (dist <= area.Radius)
                {
                    EvaluateStrictCandidate(
                        area.Target, dist, isPrev, safeTieEps,
                        ref bestStrict, ref bestStrictDist, ref strictTied, ref previousInStrictTie);
                }
                else if (isPrev && safeHysteresis > 0f && dist <= area.Radius + safeHysteresis)
                {
                    previousWithinHysteresis = true;
                    previousHysteresisDist = dist;
                }
            }
        }

        if (rectAreas != null)
        {
            for (int i = 0; i < rectAreas.Count; i++)
            {
                KanaRectHitArea area = rectAreas[i];
                if (!area.Target.IsValid || area.HalfSize.x <= 0f || area.HalfSize.y <= 0f)
                    continue;

                Vector2 d = pointerLocal - area.Center;
                float absX = Mathf.Abs(d.x);
                float absY = Mathf.Abs(d.y);
                float dist = d.magnitude;
                bool isPrev = previousTarget.IsValid && area.Target.SameTarget(previousTarget);

                if (absX <= area.HalfSize.x && absY <= area.HalfSize.y)
                {
                    EvaluateStrictCandidate(
                        area.Target, dist, isPrev, safeTieEps,
                        ref bestStrict, ref bestStrictDist, ref strictTied, ref previousInStrictTie);
                }
                else if (isPrev && safeHysteresis > 0f &&
                         absX <= area.HalfSize.x + safeHysteresis &&
                         absY <= area.HalfSize.y + safeHysteresis)
                {
                    previousWithinHysteresis = true;
                    previousHysteresisDist = dist;
                }
            }
        }

        if (bestStrict.IsValid)
        {
            if (strictTied)
            {
                if (previousInStrictTie)
                {
                    KanaHitTarget kept = previousTarget;
                    kept.DistanceToCenter = bestStrictDist;
                    return kept;
                }
                return KanaHitTarget.None;
            }

            bestStrict.DistanceToCenter = bestStrictDist;
            return bestStrict;
        }

        if (previousWithinHysteresis && previousTarget.IsValid)
        {
            KanaHitTarget kept = previousTarget;
            kept.DistanceToCenter = previousHysteresisDist;
            return kept;
        }

        return KanaHitTarget.None;
    }

    private static void EvaluateStrictCandidate(
        KanaHitTarget candidate,
        float dist,
        bool isPrev,
        float tieEpsilon,
        ref KanaHitTarget bestTarget,
        ref float bestDist,
        ref bool tied,
        ref bool prevInTie)
    {
        if (!bestTarget.IsValid || dist < bestDist - tieEpsilon)
        {
            bestTarget = candidate;
            bestDist = dist;
            tied = false;
            prevInTie = isPrev;
        }
        else if (Mathf.Abs(dist - bestDist) <= tieEpsilon)
        {
            tied = true;
            if (isPrev)
                prevInTie = true;
        }
    }
}
