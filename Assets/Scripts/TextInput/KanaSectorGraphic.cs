using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 環状セクター（内半径・外半径・開始角・終了角を持つ扇形）を描画するカスタムUI Graphicです（Phase 2.11）。
/// 角度規則は KanaRingLayoutMath と同一の「上(0, +1)を0度・時計回り正」を使用します。
/// 形状・色が変わったときのみ SetVerticesDirty() を呼び、毎フレームの再生成やGCを避けます。
/// </summary>
[RequireComponent(typeof(CanvasRenderer))]
public class KanaSectorGraphic : MaskableGraphic
{
    [SerializeField] private float innerRadius = 76f;
    [SerializeField] private float outerRadius = 128f;
    [SerializeField] private float startAngleCwDeg = -17f;
    [SerializeField] private float endAngleCwDeg = 17f;
    [SerializeField] private int arcSegments = 16;
    [SerializeField] private float outlineThickness = 1.5f;
    [SerializeField] private Color outlineColor = new Color(0.76f, 0.80f, 0.86f, 0.9f);

    public float InnerRadius => innerRadius;
    public float OuterRadius => outerRadius;
    public float StartAngleCwDeg => startAngleCwDeg;
    public float EndAngleCwDeg => endAngleCwDeg;

    protected override void Awake()
    {
        base.Awake();
        raycastTarget = false;
    }

    /// <summary>
    /// セクターの幾何パラメータを更新します。値が変化した場合のみメッシュを再構築します。
    /// </summary>
    public void SetSectorGeometry(
        float newInnerRadius,
        float newOuterRadius,
        float newStartAngleCwDeg,
        float newEndAngleCwDeg,
        int newArcSegments = 16,
        float newOutlineThickness = 1.5f)
    {
        float safeInner = Mathf.Max(0f, newInnerRadius);
        float safeOuter = Mathf.Max(safeInner + 0.5f, newOuterRadius);
        int safeSegments = Mathf.Clamp(newArcSegments, 4, 64);
        float safeOutline = Mathf.Clamp(newOutlineThickness, 0f, (safeOuter - safeInner) * 0.25f);

        if (Mathf.Approximately(innerRadius, safeInner) &&
            Mathf.Approximately(outerRadius, safeOuter) &&
            Mathf.Approximately(startAngleCwDeg, newStartAngleCwDeg) &&
            Mathf.Approximately(endAngleCwDeg, newEndAngleCwDeg) &&
            arcSegments == safeSegments &&
            Mathf.Approximately(outlineThickness, safeOutline))
        {
            return;
        }

        innerRadius = safeInner;
        outerRadius = safeOuter;
        startAngleCwDeg = newStartAngleCwDeg;
        endAngleCwDeg = newEndAngleCwDeg;
        arcSegments = safeSegments;
        outlineThickness = safeOutline;
        SetVerticesDirty();
    }

    public void SetColors(Color fillColor, Color borderColor)
    {
        bool changed = false;
        if (color != fillColor)
        {
            color = fillColor;
            changed = true;
        }

        if (outlineColor != borderColor)
        {
            outlineColor = borderColor;
            changed = true;
        }

        if (changed)
            SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();

        float span = endAngleCwDeg - startAngleCwDeg;
        if (span <= 0.1f || outerRadius <= innerRadius)
            return;

        int segs = Mathf.Clamp(arcSegments, 4, 64);

        // 1. 塗りつぶし本体
        AddAnnularSector(vh, innerRadius, outerRadius, startAngleCwDeg, endAngleCwDeg, segs, color);

        // 2. 視認性用の細い境界枠（内弧・外弧・両端の放射辺）
        if (outlineThickness > 0.05f && outlineColor.a > 0.01f)
        {
            float t = Mathf.Min(outlineThickness, (outerRadius - innerRadius) * 0.25f);
            AddAnnularSector(vh, outerRadius - t, outerRadius, startAngleCwDeg, endAngleCwDeg, segs, outlineColor);
            AddAnnularSector(vh, innerRadius, innerRadius + t, startAngleCwDeg, endAngleCwDeg, segs, outlineColor);

            AddRadialEdge(vh, innerRadius, outerRadius, startAngleCwDeg, t, inwardSign: +1f, outlineColor);
            AddRadialEdge(vh, innerRadius, outerRadius, endAngleCwDeg, t, inwardSign: -1f, outlineColor);
        }
    }

    private static void AddAnnularSector(
        VertexHelper vh,
        float rIn,
        float rOut,
        float startCwDeg,
        float endCwDeg,
        int segments,
        Color32 col)
    {
        int baseIndex = vh.currentVertCount;
        UIVertex vert = UIVertex.simpleVert;
        vert.color = col;

        for (int i = 0; i <= segments; i++)
        {
            float t = (float)i / segments;
            float angleDeg = Mathf.Lerp(startCwDeg, endCwDeg, t);
            float rad = angleDeg * Mathf.Deg2Rad;
            float sin = Mathf.Sin(rad);
            float cos = Mathf.Cos(rad);

            vert.position = new Vector3(rIn * sin, rIn * cos, 0f);
            vert.uv0 = new Vector2(t, 0f);
            vh.AddVert(vert);

            vert.position = new Vector3(rOut * sin, rOut * cos, 0f);
            vert.uv0 = new Vector2(t, 1f);
            vh.AddVert(vert);
        }

        for (int i = 0; i < segments; i++)
        {
            int idx = baseIndex + i * 2;
            vh.AddTriangle(idx, idx + 1, idx + 3);
            vh.AddTriangle(idx, idx + 3, idx + 2);
        }
    }

    private static void AddRadialEdge(
        VertexHelper vh,
        float rIn,
        float rOut,
        float angleCwDeg,
        float thickness,
        float inwardSign,
        Color32 col)
    {
        float rad = angleCwDeg * Mathf.Deg2Rad;
        Vector2 dir = new Vector2(Mathf.Sin(rad), Mathf.Cos(rad));
        // 時計回り方向の接線ベクトル = (cos, -sin)
        Vector2 tangent = new Vector2(Mathf.Cos(rad), -Mathf.Sin(rad)) * (inwardSign * thickness);

        Vector2 p0 = dir * rIn;
        Vector2 p1 = dir * rOut;
        Vector2 p2 = p1 + tangent;
        Vector2 p3 = p0 + tangent;

        int baseIndex = vh.currentVertCount;
        UIVertex vert = UIVertex.simpleVert;
        vert.color = col;

        vert.position = new Vector3(p0.x, p0.y, 0f);
        vh.AddVert(vert);
        vert.position = new Vector3(p1.x, p1.y, 0f);
        vh.AddVert(vert);
        vert.position = new Vector3(p2.x, p2.y, 0f);
        vh.AddVert(vert);
        vert.position = new Vector3(p3.x, p3.y, 0f);
        vh.AddVert(vert);

        vh.AddTriangle(baseIndex, baseIndex + 1, baseIndex + 2);
        vh.AddTriangle(baseIndex, baseIndex + 2, baseIndex + 3);
    }
}
