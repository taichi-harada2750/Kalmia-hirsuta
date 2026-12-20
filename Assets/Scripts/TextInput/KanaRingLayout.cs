using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// かな文字盤のメインリング（10行・回転対応）、中央「閉じる」キー（非回転）、
/// 共通サブリング（5候補・非回転）、およびリング外の編集キー群（非回転）を
/// 共通テンプレート/Prefabから自動生成・配置します。
/// </summary>
public class KanaRingLayout : MonoBehaviour
{
    [Header("Containers")]
    [SerializeField] private RectTransform mainRingContainer;
    [SerializeField] private RectTransform centerControlsContainer;
    [SerializeField] private RectTransform subRingContainer;
    [SerializeField] private RectTransform editKeysContainer;

    [Header("Common Prefabs (Optional)")]
    [Tooltip("未指定時は白基調・角丸の共通テンプレートを自動生成します。")]
    [SerializeField] private GameObject rowKeyPrefab;
    [SerializeField] private GameObject candidateKeyPrefab;
    [SerializeField] private GameObject editKeyPrefab;
    [SerializeField] private GameObject closeKeyPrefab;

    [Header("Typography & Style (Fallback Template)")]
    [SerializeField] private TMP_FontAsset fontAsset;
    [SerializeField] private Sprite keyBackgroundSprite;
    [SerializeField] private float rowFontSize = 20f;
    [SerializeField] private float candidateFontSize = 22f;
    [SerializeField] private float editFontSize = 13f;
    [SerializeField] private float closeFontSize = 14f;

    [Header("Key Shape Mode (Phase 2.11)")]
    [Tooltip("Circle: 既存の円形キー方式（既定）。Sector: 環状セクター（扇形）キー方式。")]
    [SerializeField] private KanaKeyShape keyShape = KanaKeyShape.Circle;

    [Header("Input Method & Dial Mode (Phase 3.0)")]
    [Tooltip("Standard: 既存のCircle/Sector直接選択（既定）。Dial: 黒電話型ダイヤル方式（Circle表示を流用）。")]
    [SerializeField] private KanaInputMethodMode inputMethodMode = KanaInputMethodMode.Standard;
    [Tooltip("Dialモード時の正方向回転（既定: Clockwise）。")]
    [SerializeField] private KanaDialDirection dialDirection = KanaDialDirection.Clockwise;
    [Tooltip("Dialモード時の固定ストッパー角（上=0°・時計回り正）。既定18°（あ行0°とか行36°の中間）。")]
    [SerializeField] private float dialStopperAngleDeg = 18f;
    [Tooltip("メインリング外縁から固定ストッパー中心までの追加距離（Canvasローカル単位）。")]
    [SerializeField] private float dialStopperRadiusOffset = 14f;
    [SerializeField] private Vector2 dialStopperSize = new Vector2(26f, 26f);
    [SerializeField] private Color dialStopperIdleColor = new Color(0.95f, 0.58f, 0.16f, 0.96f);
    [SerializeField] private Color dialStopperDraggingColor = new Color(0.98f, 0.78f, 0.20f, 1f);
    [SerializeField] private Color dialStopperReachedColor = new Color(0.20f, 0.82f, 0.42f, 1f);
    [Tooltip("Sectorモード時のセクター間の視覚的な隙間（度）。HitTestの論理境界には隙間を作りません。")]
    [SerializeField] private float sectorVisualGapDeg = 2f;
    [SerializeField] private float sectorOutlineThickness = 1.5f;
    [SerializeField] private int sectorArcSegments = 16;
    [Tooltip("OFF（既定）時は既存のリング半径・キー直径から比較可能な内外半径を自動算出します。ON時のみ下の個別値を使用します。")]
    [SerializeField] private bool overrideSectorRadii = false;
    [SerializeField] private float customMainSectorInnerRadius = 76f;
    [SerializeField] private float customMainSectorOuterRadius = 128f;
    [SerializeField] private float customSubSectorInnerRadius = 49f;
    [SerializeField] private float customSubSectorOuterRadius = 99f;

    [Header("Main Ring Geometry (Canvas Local Units)")]
    [Tooltip("メインリング半径 R。10キー時の隣接中心間距離は 2*R*sin(pi/10) ≈ 0.618*R。")]
    [SerializeField] private float mainRingRadius = 90f;
    [Tooltip("開始角度（度）。0度で上を「あ」、時計回りに配置します。")]
    [SerializeField] private float startAngleDeg = 0f;
    [SerializeField] private float rowKeyDiameter = 44f;
    [SerializeField] private float closeKeyDiameter = 56f;

    [Header("Sub Ring Geometry (Canvas Local Units)")]
    [SerializeField] private float subRingRadius = 68f;
    [SerializeField] private float candidateKeyDiameter = 42f;

    [Header("Edit Panel Geometry (Canvas Local Units)")]
    [Tooltip("補助・編集キー群をメインリングの右側に置くか左側に置くかを選択します（左配置は外接範囲を鏡像配置し、文字やキー順は反転しません）。")]
    [SerializeField] private KanaEditPanelSide editPanelSide = KanaEditPanelSide.Right;
    [Tooltip("右配置基準の左上キー中心オフセット。左配置時はこの設定を基準にリング中心に対して自動鏡像算出します。")]
    [SerializeField] private Vector2 editPanelOffset = new Vector2(148f, 62f);
    [SerializeField] private Vector2 editKeySize = new Vector2(56f, 40f);
    [SerializeField] private Vector2 editKeySpacing = new Vector2(8f, 10f);
    [SerializeField] private int editColumns = 2;

    [Header("Collider")]
    [Tooltip("視覚サイズに対するColliderの増減余白（0で視覚領域と完全一致）。")]
    [SerializeField] private float colliderPadding = 0f;
    [SerializeField] private float colliderDepth = 15f;
    [Tooltip("生成キーのBoxCollider中心Zオフセット。手カーソルとの接触位置に合わせて調整可能。")]
    [SerializeField] private float colliderCenterZ = 0f;

    private readonly List<KanaRowTrigger> rowTriggers = new List<KanaRowTrigger>();
    private readonly List<KanaCharacterView> candidateViews = new List<KanaCharacterView>();
    private readonly List<KanaActionKeyTrigger> actionTriggers = new List<KanaActionKeyTrigger>();
    private RectTransform dialStopperRect;
    private Image dialStopperImage;
    private TMP_Text dialStopperLabel;

    public IReadOnlyList<KanaRowTrigger> RowTriggers => rowTriggers;
    public IReadOnlyList<KanaCharacterView> CandidateViews => candidateViews;
    public IReadOnlyList<KanaActionKeyTrigger> ActionTriggers => actionTriggers;
    public RectTransform MainRingContainer => mainRingContainer;
    public RectTransform CenterControlsContainer => centerControlsContainer;
    public RectTransform SubRingContainer => subRingContainer;
    public RectTransform EditKeysContainer => editKeysContainer;

    public KanaKeyShape KeyShape => keyShape;
    public KanaInputMethodMode InputMethodMode => inputMethodMode;
    public KanaDialDirection DialDirection => dialDirection;
    public float DialStopperAngleDeg => dialStopperAngleDeg;
    public bool IsDialMode => inputMethodMode == KanaInputMethodMode.Dial;
    public bool UsesSectorShape => inputMethodMode == KanaInputMethodMode.Standard && keyShape == KanaKeyShape.Sector;
    public float MainRingRadius => mainRingRadius;
    public float StartAngleDeg => startAngleDeg;
    public float RowKeyDiameter => rowKeyDiameter;
    public float CloseKeyDiameter => closeKeyDiameter;
    public float SubRingRadius => subRingRadius;
    public float CandidateKeyDiameter => candidateKeyDiameter;
    public KanaEditPanelSide EditPanelSide => editPanelSide;
    public Vector2 EditPanelOffset => editPanelOffset;
    public Vector2 EditKeySize => editKeySize;
    public float SectorVisualGapDeg => sectorVisualGapDeg;
    public bool OverrideSectorRadii => overrideSectorRadii;

    /// <summary>
    /// 実行時にキー形状（Circle / Sector）を切り替え、生成済みキーへ即時反映します（Phase 2.12）。
    /// 既存のキー生成・破棄を行わず、配置・描画・HitTestを整合させます。
    /// </summary>
    public bool SetKeyShape(KanaKeyShape newShape, KanaRingController controller = null)
    {
        if (keyShape == newShape)
            return false;

        keyShape = newShape;
        ApplyLayoutOnly(controller);
        return true;
    }

    /// <summary>
    /// 実行時に操作方式（Standard / Dial）を切り替えます（Phase 3.0）。
    /// Dial選択時はCircle表示コンポーネントを流用し、固定ストッパーを表示します。
    /// </summary>
    public bool SetInputMethodMode(KanaInputMethodMode newMode, KanaRingController controller = null)
    {
        if (inputMethodMode == newMode)
            return false;

        inputMethodMode = newMode;
        ApplyLayoutOnly(controller);
        return true;
    }

    /// <summary>
    /// 指定した行のリングローカル基準角（上=0°・時計回り正）を返します。
    /// </summary>
    public float GetRowLocalClockwiseAngleDeg(KanaRow row)
    {
        int count = rowTriggers.Count > 0 ? rowTriggers.Count : 10;
        for (int i = 0; i < rowTriggers.Count; i++)
        {
            if (rowTriggers[i] != null && rowTriggers[i].Row == row)
                return KanaRingLayoutMath.NormalizeAngle360(startAngleDeg + (360f * i / count));
        }

        return KanaRingLayoutMath.NormalizeAngle360(startAngleDeg + (360f * ((int)row) / count));
    }

    /// <summary>
    /// Dialモードの固定ストッパーに対応するリング上のローカル基準座標（サブリング展開基準）を返します。
    /// </summary>
    public Vector2 GetDialStopperRingAnchorLocalPosition()
    {
        return KanaRingLayoutMath.ClockwiseTopAngleToUnitVector(dialStopperAngleDeg) * mainRingRadius;
    }

    /// <summary>
    /// Dialモードの固定ストッパー表示状態（通常 / 回転中 / 到達強調）を更新します。
    /// </summary>
    public void SetDialStopperVisualState(bool isDragging, bool isReached)
    {
        if (dialStopperRect == null)
            return;

        bool visible = IsDialMode;
        if (dialStopperRect.gameObject.activeSelf != visible)
            dialStopperRect.gameObject.SetActive(visible);

        if (!visible)
            return;

        if (dialStopperImage != null)
        {
            if (isReached)
                dialStopperImage.color = dialStopperReachedColor;
            else if (isDragging)
                dialStopperImage.color = dialStopperDraggingColor;
            else
                dialStopperImage.color = dialStopperIdleColor;
        }

        if (dialStopperLabel != null)
        {
            dialStopperLabel.text = isReached
                ? "●"
                : (dialDirection == KanaDialDirection.Clockwise ? "↻" : "↺");
        }

        float scale = isReached ? 1.18f : (isDragging ? 1.06f : 1.0f);
        dialStopperRect.localScale = new Vector3(scale, scale, 1f);
    }

    /// <summary>
    /// メインリングのSector描画・HitTestで共通利用する内外半径を返します（Phase 2.11）。
    /// </summary>
    public void GetMainSectorRadii(out float innerRadius, out float outerRadius)
    {
        if (overrideSectorRadii)
        {
            innerRadius = Mathf.Max(closeKeyDiameter * 0.5f + 2f, customMainSectorInnerRadius);
            outerRadius = Mathf.Max(innerRadius + 8f, customMainSectorOuterRadius);
            return;
        }

        float minHole = closeKeyDiameter * 0.5f + 4f;
        innerRadius = Mathf.Max(minHole, mainRingRadius - rowKeyDiameter * 0.5f);
        outerRadius = Mathf.Max(innerRadius + 8f, mainRingRadius + rowKeyDiameter * 0.5f);
    }

    /// <summary>
    /// サブリングのSector描画・HitTestで共通利用する中央円半径および外周セクターの内外半径を返します（Phase 2.11）。
    /// </summary>
    public void GetSubSectorRadii(out float centerRadius, out float innerRadius, out float outerRadius)
    {
        centerRadius = Mathf.Max(4f, candidateKeyDiameter * 0.5f);
        if (overrideSectorRadii)
        {
            innerRadius = Mathf.Max(centerRadius + 2f, customSubSectorInnerRadius);
            outerRadius = Mathf.Max(innerRadius + 8f, customSubSectorOuterRadius);
            return;
        }

        innerRadius = Mathf.Max(centerRadius + 4f, subRingRadius - candidateKeyDiameter * 0.5f);
        outerRadius = Mathf.Max(innerRadius + 8f, subRingRadius + candidateKeyDiameter * 0.5f);
    }

    private struct EditKeySpec
    {
        public KanaEditAction Action;
        public string Label;
        public string ObjectName;

        public EditKeySpec(KanaEditAction action, string label, string objectName)
        {
            Action = action;
            Label = label;
            ObjectName = objectName;
        }
    }

    private static readonly EditKeySpec[] EditKeySpecs =
    {
        new EditKeySpec(KanaEditAction.Backspace, "削除",   "EditKey_Backspace"),
        new EditKeySpec(KanaEditAction.Dakuten,   "゛゜",   "EditKey_Dakuten"),
        new EditKeySpec(KanaEditAction.SmallKana, "小文字", "EditKey_SmallKana"),
        new EditKeySpec(KanaEditAction.Space,     "空白",   "EditKey_Space"),
        new EditKeySpec(KanaEditAction.Touten,    "、",     "EditKey_Touten"),
        new EditKeySpec(KanaEditAction.Kuten,     "。",     "EditKey_Kuten"),
        new EditKeySpec(KanaEditAction.NewLine,   "改行",   "EditKey_NewLine"),
        new EditKeySpec(KanaEditAction.ClearAll,  "全消去", "EditKey_ClearAll"),
    };

    /// <summary>
    /// 既存の生成済みキーがあれば再利用し、不足している場合のみ生成して配置を適用します。
    /// 再表示・再有効化時の重複生成を防ぎます。
    /// </summary>
    public void EnsureBuilt(KanaRingController controller, KanaRowEntry[] rows)
    {
        if (rows == null || rows.Length == 0)
            rows = KanaTable.CreateDefaultRows();

        EnsureContainers();
        ResolveDefaultAssets();
        CollectExistingGeneratedKeys();

        bool hasAllRows = rowTriggers.Count == rows.Length;
        bool hasAllCandidates = candidateViews.Count == KanaTable.AllDirections.Length;
        bool hasAllActions = actionTriggers.Count == EditKeySpecs.Length + 1;

        if (!hasAllRows || !hasAllCandidates || !hasAllActions)
        {
            Rebuild(controller, rows, null);
            return;
        }

        // 旧バージョンのシーンで「閉じる」キーが mainRingContainer 配下にある場合、非回転コンテナへ移す
        ReparentCloseKeyToCenterControls();
        ApplyConfigurationAndLayout(controller, rows);
    }

    /// <summary>
    /// 自動生成マーク付きのキーのみを安全に破棄し、全キーを再生成・配置します。
    /// </summary>
    public void Rebuild(
        KanaRingController controller,
        KanaRowEntry[] rows,
        Action<GameObject> onObjectCreated = null,
        Action<GameObject> onObjectDestroyed = null)
    {
        if (rows == null || rows.Length == 0)
            rows = KanaTable.CreateDefaultRows();

        EnsureContainers(onObjectCreated);
        ResolveDefaultAssets();
        ClearGeneratedKeys(onObjectDestroyed);

        rowTriggers.Clear();
        candidateViews.Clear();
        actionTriggers.Clear();

        // 1. メインリング 10行キー（回転コンテナ配下）
        for (int i = 0; i < rows.Length; i++)
        {
            KanaRowEntry entry = rows[i];
            GameObject keyObj = CreateKeyObject(
                rowKeyPrefab,
                mainRingContainer,
                $"RowKey_{entry.row}",
                $"row_{entry.row}",
                rowFontSize,
                onObjectCreated);

            KanaRowTrigger trigger = EnsureComponent<KanaRowTrigger>(keyObj);
            trigger.Configure(controller, entry.row, entry.rowLabel);
            rowTriggers.Add(trigger);
        }

        // 2. 中央「閉じる」キー（メインリング回転に巻き込まれない独立コンテナ配下）
        GameObject closeObj = CreateKeyObject(
            closeKeyPrefab != null ? closeKeyPrefab : editKeyPrefab,
            centerControlsContainer,
            "ActionKey_Close",
            "action_Close",
            closeFontSize,
            onObjectCreated);

        KanaActionKeyTrigger closeTrigger = EnsureComponent<KanaActionKeyTrigger>(closeObj);
        closeTrigger.Configure(controller, KanaEditAction.Close, "閉じる");
        actionTriggers.Add(closeTrigger);

        // 3. 共通サブリング 5候補キー（非回転コンテナ配下）
        for (int i = 0; i < KanaTable.AllDirections.Length; i++)
        {
            KanaFlickDirection dir = KanaTable.AllDirections[i];
            GameObject candObj = CreateKeyObject(
                candidateKeyPrefab,
                subRingContainer,
                $"CandidateKey_{dir}",
                $"candidate_{dir}",
                candidateFontSize,
                onObjectCreated);

            KanaCharacterView view = EnsureComponent<KanaCharacterView>(candObj);
            string previewChar = rows[0].GetCharacter(dir);
            view.Configure(dir, previewChar);
            candidateViews.Add(view);
        }

        // 4. リング外 編集キー群（非回転コンテナ配下）
        for (int i = 0; i < EditKeySpecs.Length; i++)
        {
            EditKeySpec spec = EditKeySpecs[i];
            GameObject editObj = CreateKeyObject(
                editKeyPrefab,
                editKeysContainer,
                spec.ObjectName,
                $"action_{spec.Action}",
                editFontSize,
                onObjectCreated);

            KanaActionKeyTrigger trigger = EnsureComponent<KanaActionKeyTrigger>(editObj);
            trigger.Configure(controller, spec.Action, spec.Label);
            actionTriggers.Add(trigger);
        }

        ApplyConfigurationAndLayout(controller, rows);
    }

    public void ClearGeneratedKeys(Action<GameObject> onObjectDestroyed = null)
    {
        HashSet<GameObject> targets = new HashSet<GameObject>();

        KanaGeneratedKeyMarker[] markers = GetComponentsInChildren<KanaGeneratedKeyMarker>(true);
        for (int i = 0; i < markers.Length; i++)
        {
            if (markers[i] != null)
                targets.Add(markers[i].gameObject);
        }

        // 旧シーンでKanaGeneratedKeyMarkerが欠落していた生成済みキーも確実に回収して重複を防ぐ
        KanaRowTrigger[] rows = GetComponentsInChildren<KanaRowTrigger>(true);
        for (int i = 0; i < rows.Length; i++)
        {
            if (rows[i] != null)
                targets.Add(rows[i].gameObject);
        }

        KanaCharacterView[] views = GetComponentsInChildren<KanaCharacterView>(true);
        for (int i = 0; i < views.Length; i++)
        {
            if (views[i] != null)
                targets.Add(views[i].gameObject);
        }

        KanaActionKeyTrigger[] actions = GetComponentsInChildren<KanaActionKeyTrigger>(true);
        for (int i = 0; i < actions.Length; i++)
        {
            if (actions[i] != null)
                targets.Add(actions[i].gameObject);
        }

        foreach (GameObject target in targets)
        {
            if (target == null)
                continue;

            // Play中はDestroyがフレーム末遅延のため、即座に非表示・親離脱して重複表示を防ぐ
            if (onObjectDestroyed != null)
            {
                onObjectDestroyed(target);
            }
            else if (Application.isPlaying)
            {
                target.SetActive(false);
                Destroy(target);
            }
            else
            {
                DestroyImmediate(target);
            }
        }

        rowTriggers.Clear();
        candidateViews.Clear();
        actionTriggers.Clear();
    }

    /// <summary>
    /// メインリングを指定角度（Z軸）に回転し、全10行キーの文字を正立維持します。
    /// キーの再生成は行わず、Collider・閉じるキー・編集キー・サブリングとの整合を保ちます。
    /// </summary>
    public void ApplyRowRingRotation(float angleDeg)
    {
        ReparentCloseKeyToCenterControls();

        if (mainRingContainer != null)
            mainRingContainer.localRotation = Quaternion.Euler(0f, 0f, angleDeg);

        if (centerControlsContainer != null)
            centerControlsContainer.localRotation = Quaternion.identity;

        for (int i = 0; i < rowTriggers.Count; i++)
        {
            if (rowTriggers[i] != null)
                rowTriggers[i].SetUprightRotation(angleDeg);
        }

        // 参照漏れによる傾き残存を防ぐため、mainRingContainer直下の全KanaRowTriggerにも正立を同期
        if (mainRingContainer != null)
        {
            KanaRowTrigger[] allMainRows = mainRingContainer.GetComponentsInChildren<KanaRowTrigger>(true);
            for (int i = 0; i < allMainRows.Length; i++)
            {
                if (allMainRows[i] != null)
                    allMainRows[i].SetUprightRotation(angleDeg);
            }
        }
    }

    /// <summary>
    /// 既存の生成済みキーを破棄・再生成せず、現在のInspector寸法（半径・キー径・フォント・Collider）を
    /// すべての一貫した配置・サイズへ安全に反映します（Phase 2.9.3）。
    /// </summary>
    public bool ApplyLayoutOnly(KanaRingController controller = null, KanaRowEntry[] rows = null)
    {
        EnsureContainers();
        CollectExistingGeneratedKeys();
        if (rowTriggers.Count == 0 && candidateViews.Count == 0 && actionTriggers.Count == 0)
            return false;

        if (controller == null)
            controller = GetComponentInChildren<KanaRingController>(true);
        if (rows == null || rows.Length == 0)
            rows = controller != null ? controller.GetRowEntries() : KanaTable.CreateDefaultRows();

        ReparentCloseKeyToCenterControls();
        ApplyConfigurationAndLayout(controller, rows);
        return true;
    }

    /// <summary>
    /// 現在の左右配置設定における補助・編集キー群のローカル外接矩形を算出します。
    /// </summary>
    public void GetEditPanelLocalBounds(out Vector2 boundsMin, out Vector2 boundsMax)
    {
        KanaRingLayoutMath.CalculateEditPanelPlacement(
            editPanelSide,
            editPanelOffset,
            editKeySize,
            editKeySpacing,
            editColumns,
            EditKeySpecs.Length,
            out _,
            out boundsMin,
            out boundsMax);
    }

    /// <summary>
    /// 現在の寸法設定および左右配置に対する間隔・重複・干渉の診断レポートを返します（Phase 2.9.3 / 2.10.4）。
    /// </summary>
    public KanaLayoutDiagnosticReport DiagnoseLayout(float hysteresisMargin = 4f)
    {
        GetEditPanelLocalBounds(out Vector2 editMin, out Vector2 editMax);
        return KanaRingLayoutMath.DiagnoseLayoutMetrics(
            10,
            mainRingRadius,
            rowKeyDiameter,
            subRingRadius,
            candidateKeyDiameter,
            editPanelSide,
            editMin.x,
            editMax.x,
            hysteresisMargin);
    }

    public void ApplyConfigurationAndLayout(KanaRingController controller, KanaRowEntry[] rows)
    {
        if (rows == null || rows.Length == 0)
            rows = KanaTable.CreateDefaultRows();

        float currentRingAngle = mainRingContainer != null ? mainRingContainer.localEulerAngles.z : 0f;

        // メインリングの10行を等間隔配置（Circle / Sector 切替対応。DialはCircle表示を流用）
        int rowCount = rowTriggers.Count;
        bool useSector = UsesSectorShape;
        GetMainSectorRadii(out float mainInR, out float mainOutR);
        float mainMidR = (mainInR + mainOutR) * 0.5f;
        float rowHalfSpan = rowCount > 0 ? (180f / rowCount) : 18f;
        float halfVisualGap = Mathf.Clamp(sectorVisualGapDeg * 0.5f, 0f, rowHalfSpan * 0.4f);
        Vector2 rowSize = new Vector2(rowKeyDiameter, rowKeyDiameter);

        for (int i = 0; i < rowCount; i++)
        {
            KanaRowTrigger trigger = rowTriggers[i];
            if (trigger == null)
                continue;

            KanaRowEntry entry = i < rows.Length ? rows[i] : rows[0];
            trigger.Configure(controller, entry.row, entry.rowLabel);

            RectTransform rt = trigger.GetComponent<RectTransform>();
            float centerCwDeg = startAngleDeg + (360f * i / rowCount);
            if (useSector)
            {
                ConfigureCenteredRect(rt, Vector2.zero, Vector2.zero);
                Vector2 labelPos = KanaRingLayoutMath.ClockwiseTopAngleToUnitVector(centerCwDeg) * mainMidR;
                trigger.ConfigureVisualShape(
                    true,
                    mainInR,
                    mainOutR,
                    centerCwDeg - rowHalfSpan + halfVisualGap,
                    centerCwDeg + rowHalfSpan - halfVisualGap,
                    labelPos,
                    rowSize,
                    sectorArcSegments,
                    sectorOutlineThickness);
            }
            else
            {
                Vector2 pos = KanaRingLayoutMath.CalculateRingPosition(i, rowCount, mainRingRadius, startAngleDeg);
                ConfigureCenteredRect(rt, pos, rowSize);
                trigger.ConfigureVisualShape(false, 0f, 0f, 0f, 0f, Vector2.zero, rowSize);
            }

            SyncLabelFontSize(trigger.gameObject, rowFontSize);
            SyncBoxCollider(trigger.gameObject, rowSize);
        }

        ApplyRowRingRotation(currentRingAngle);

        // サブリング5候補（中央は常に円形、外周4方向はCircle / Sector切替対応）
        if (subRingContainer != null)
            subRingContainer.localRotation = Quaternion.identity;

        GetSubSectorRadii(out _, out float subInR, out float subOutR);
        float subMidR = (subInR + subOutR) * 0.5f;
        float subHalfVisualGap = Mathf.Clamp(sectorVisualGapDeg * 0.5f, 0f, 15f);
        Vector2 candSize = new Vector2(candidateKeyDiameter, candidateKeyDiameter);
        Transform centerCandidateTransform = null;

        for (int i = 0; i < candidateViews.Count; i++)
        {
            KanaCharacterView view = candidateViews[i];
            if (view == null)
                continue;

            RectTransform rt = view.GetComponent<RectTransform>();
            if (view.Direction == KanaFlickDirection.Center)
            {
                ConfigureCenteredRect(rt, Vector2.zero, candSize);
                view.ConfigureVisualShape(false, 0f, 0f, 0f, 0f, Vector2.zero, candSize);
                centerCandidateTransform = view.transform;
            }
            else if (useSector)
            {
                float dirCwDeg = KanaRingLayoutMath.GetSubRingDirectionClockwiseAngleDeg(view.Direction);
                ConfigureCenteredRect(rt, Vector2.zero, Vector2.zero);
                Vector2 labelPos = KanaRingLayoutMath.ClockwiseTopAngleToUnitVector(dirCwDeg) * subMidR;
                view.ConfigureVisualShape(
                    true,
                    subInR,
                    subOutR,
                    dirCwDeg - 45f + subHalfVisualGap,
                    dirCwDeg + 45f - subHalfVisualGap,
                    labelPos,
                    candSize,
                    Mathf.Max(sectorArcSegments, 20),
                    sectorOutlineThickness);
            }
            else
            {
                Vector2 pos = KanaTable.GetDirectionOffset(view.Direction, subRingRadius);
                ConfigureCenteredRect(rt, pos, candSize);
                view.ConfigureVisualShape(false, 0f, 0f, 0f, 0f, Vector2.zero, candSize);
            }

            view.SetFontSize(candidateFontSize);
        }

        if (centerCandidateTransform != null)
            centerCandidateTransform.SetAsLastSibling();

        // 中央「閉じる」キーとリング外編集キー群（左右配置対応）
        int cols = Mathf.Max(1, editColumns);
        int editIndex = 0;
        Vector2 closeSize = new Vector2(closeKeyDiameter, closeKeyDiameter);
        KanaRingLayoutMath.CalculateEditPanelPlacement(
            editPanelSide,
            editPanelOffset,
            editKeySize,
            editKeySpacing,
            cols,
            EditKeySpecs.Length,
            out Vector2 editTopLeftCenter,
            out _,
            out _);

        for (int i = 0; i < actionTriggers.Count; i++)
        {
            KanaActionKeyTrigger trigger = actionTriggers[i];
            if (trigger == null)
                continue;

            RectTransform rt = trigger.GetComponent<RectTransform>();
            if (trigger.Action == KanaEditAction.Close)
            {
                trigger.Configure(controller, KanaEditAction.Close, "閉じる");
                ConfigureCenteredRect(rt, Vector2.zero, closeSize);
                SyncLabelFontSize(trigger.gameObject, closeFontSize);
                SyncBoxCollider(trigger.gameObject, closeSize);
            }
            else
            {
                EditKeySpec spec = FindEditSpec(trigger.Action);
                trigger.Configure(controller, spec.Action, spec.Label);

                int col = editIndex % cols;
                int row = editIndex / cols;
                float x = editTopLeftCenter.x + col * (editKeySize.x + editKeySpacing.x);
                float y = editTopLeftCenter.y - row * (editKeySize.y + editKeySpacing.y);
                ConfigureCenteredRect(rt, new Vector2(x, y), editKeySize);
                SyncLabelFontSize(trigger.gameObject, editFontSize);
                SyncBoxCollider(trigger.gameObject, editKeySize);
                editIndex++;
            }
        }

        SyncDialStopperVisual();

        if (subRingContainer != null)
            subRingContainer.SetAsLastSibling();
    }

    private void SyncDialStopperVisual()
    {
        if (centerControlsContainer == null)
            return;

        if (dialStopperRect == null)
        {
            Transform existing = centerControlsContainer.Find("DialStopper");
            if (existing != null)
            {
                dialStopperRect = existing.GetComponent<RectTransform>();
                dialStopperImage = existing.GetComponent<Image>();
                dialStopperLabel = existing.GetComponentInChildren<TMP_Text>(true);
            }
            else if (IsDialMode)
            {
                GameObject obj = new GameObject("DialStopper", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                obj.layer = gameObject.layer;
                obj.transform.SetParent(centerControlsContainer, false);
                EnsureComponent<KanaGeneratedKeyMarker>(obj).SetKeyId("dial_stopper");

                dialStopperRect = obj.GetComponent<RectTransform>();
                dialStopperImage = obj.GetComponent<Image>();
                dialStopperImage.raycastTarget = false;
                if (keyBackgroundSprite != null)
                {
                    dialStopperImage.sprite = keyBackgroundSprite;
                    dialStopperImage.type = Image.Type.Sliced;
                }

                GameObject lblObj = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
                lblObj.layer = gameObject.layer;
                lblObj.transform.SetParent(obj.transform, false);
                RectTransform lblRt = lblObj.GetComponent<RectTransform>();
                lblRt.anchorMin = Vector2.zero;
                lblRt.anchorMax = Vector2.one;
                lblRt.offsetMin = Vector2.zero;
                lblRt.offsetMax = Vector2.zero;

                TextMeshProUGUI tmp = lblObj.GetComponent<TextMeshProUGUI>();
                if (fontAsset != null)
                    tmp.font = fontAsset;
                tmp.fontSize = 15f;
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.color = Color.white;
                tmp.raycastTarget = false;
                dialStopperLabel = tmp;
            }
        }

        if (dialStopperRect == null)
            return;

        float stopperR = mainRingRadius + rowKeyDiameter * 0.5f + dialStopperRadiusOffset;
        Vector2 stopperPos = KanaRingLayoutMath.ClockwiseTopAngleToUnitVector(dialStopperAngleDeg) * stopperR;
        ConfigureCenteredRect(dialStopperRect, stopperPos, dialStopperSize);
        SetDialStopperVisualState(false, false);
    }

    private static void SyncLabelFontSize(GameObject keyObj, float fontSize)
    {
        if (keyObj == null)
            return;

        TMP_Text tmp = keyObj.GetComponentInChildren<TMP_Text>(true);
        if (tmp == null)
            return;

        tmp.fontSize = fontSize;
        if (tmp.enableAutoSizing)
        {
            tmp.fontSizeMin = Mathf.Max(8f, fontSize * 0.55f);
            tmp.fontSizeMax = fontSize;
        }
    }

    /// <summary>
    /// サブリング非表示時のメインリング（回転時の最大外接円を含む）と編集キー群のローカル外接矩形を算出します。
    /// 固定サイズ配置の領域評価に使用します。
    /// </summary>
    public void GetMainLayoutLocalBounds(out Vector2 min, out Vector2 max)
    {
        float mainExtent;
        if (UsesSectorShape)
        {
            GetMainSectorRadii(out _, out mainExtent);
        }
        else
        {
            mainExtent = mainRingRadius + rowKeyDiameter * 0.5f;
        }

        if (IsDialMode)
        {
            float stopperExtent = mainRingRadius + rowKeyDiameter * 0.5f + dialStopperRadiusOffset +
                                  Mathf.Max(dialStopperSize.x, dialStopperSize.y) * 0.5f;
            mainExtent = Mathf.Max(mainExtent, stopperExtent);
        }

        float closeExtent = closeKeyDiameter * 0.5f;
        float ringExtent = Mathf.Max(mainExtent, closeExtent);
        min = new Vector2(-ringExtent, -ringExtent);
        max = new Vector2(ringExtent, ringExtent);

        GetEditPanelLocalBounds(out Vector2 editMin, out Vector2 editMax);
        min.x = Mathf.Min(min.x, editMin.x);
        min.y = Mathf.Min(min.y, editMin.y);
        max.x = Mathf.Max(max.x, editMax.x);
        max.y = Mathf.Max(max.y, editMax.y);
    }

    public void GetKeyboardLocalBounds(bool subRingAtCenter, out Vector2 min, out Vector2 max)
    {
        GetMainLayoutLocalBounds(out min, out max);
        float subOuter = GetSubRingHalfExtent();
        float subExtent = subRingAtCenter
            ? subOuter
            : (mainRingRadius + subOuter * 0.65f);

        min.x = Mathf.Min(min.x, -subExtent);
        min.y = Mathf.Min(min.y, -subExtent);
        max.x = Mathf.Max(max.x, subExtent);
        max.y = Mathf.Max(max.y, subExtent);
    }

    public float GetSubRingHalfExtent()
    {
        if (UsesSectorShape)
        {
            GetSubSectorRadii(out _, out _, out float subOutR);
            return subOutR;
        }

        return subRingRadius + candidateKeyDiameter * 0.5f;
    }

    public float GetAdjacentRowCenterDistance(int rowCount = 10)
    {
        return KanaRingLayoutMath.CalculateAdjacentCenterDistance(rowCount, mainRingRadius);
    }

    private void ReparentCloseKeyToCenterControls()
    {
        if (centerControlsContainer == null)
            return;

        for (int i = 0; i < actionTriggers.Count; i++)
        {
            KanaActionKeyTrigger trigger = actionTriggers[i];
            if (trigger != null && trigger.Action == KanaEditAction.Close &&
                trigger.transform.parent != centerControlsContainer)
            {
                trigger.transform.SetParent(centerControlsContainer, false);
            }
        }
    }

    private void CollectExistingGeneratedKeys()
    {
        rowTriggers.Clear();
        candidateViews.Clear();
        actionTriggers.Clear();

        // KanaGeneratedKeyMarkerが欠落していても既存キーを確実に収集し、重複生成を防ぐ
        HashSet<KanaRow> seenRows = new HashSet<KanaRow>();
        KanaRowTrigger[] allRows = GetComponentsInChildren<KanaRowTrigger>(true);
        for (int i = 0; i < allRows.Length; i++)
        {
            KanaRowTrigger rt = allRows[i];
            if (rt == null || !rt.gameObject.activeSelf)
                continue;

            if (seenRows.Add(rt.Row))
            {
                rowTriggers.Add(rt);
                EnsureComponent<KanaGeneratedKeyMarker>(rt.gameObject).SetKeyId($"row_{rt.Row}");
            }
            else if (Application.isPlaying)
            {
                // 同一行の重複キーが残存していた場合は非表示にして二重描画・傾き残存を防ぐ
                rt.gameObject.SetActive(false);
            }
        }

        HashSet<KanaFlickDirection> seenDirs = new HashSet<KanaFlickDirection>();
        KanaCharacterView[] allViews = GetComponentsInChildren<KanaCharacterView>(true);
        for (int i = 0; i < allViews.Length; i++)
        {
            KanaCharacterView view = allViews[i];
            if (view == null)
                continue;

            if (seenDirs.Add(view.Direction))
            {
                candidateViews.Add(view);
                EnsureComponent<KanaGeneratedKeyMarker>(view.gameObject).SetKeyId($"candidate_{view.Direction}");
            }
        }

        HashSet<KanaEditAction> seenActions = new HashSet<KanaEditAction>();
        KanaActionKeyTrigger[] allActions = GetComponentsInChildren<KanaActionKeyTrigger>(true);
        for (int i = 0; i < allActions.Length; i++)
        {
            KanaActionKeyTrigger act = allActions[i];
            if (act == null || !act.gameObject.activeSelf)
                continue;

            if (seenActions.Add(act.Action))
            {
                actionTriggers.Add(act);
                EnsureComponent<KanaGeneratedKeyMarker>(act.gameObject).SetKeyId($"action_{act.Action}");
            }
        }

        rowTriggers.Sort((a, b) => a.Row.CompareTo(b.Row));
        candidateViews.Sort((a, b) => a.Direction.CompareTo(b.Direction));
    }

    private void EnsureContainers(Action<GameObject> onObjectCreated = null)
    {
        if (mainRingContainer == null)
            mainRingContainer = FindOrCreateContainer("MainRing", onObjectCreated);
        if (centerControlsContainer == null)
            centerControlsContainer = FindOrCreateContainer("CenterControls", onObjectCreated);
        if (editKeysContainer == null)
            editKeysContainer = FindOrCreateContainer("EditKeys", onObjectCreated);
        if (subRingContainer == null)
            subRingContainer = FindOrCreateContainer("SubRing", onObjectCreated);

        ConfigureContainerRect(mainRingContainer, preserveRotation: true);
        ConfigureContainerRect(centerControlsContainer, preserveRotation: false);
        ConfigureContainerRect(editKeysContainer, preserveRotation: false);
        ConfigureContainerRect(subRingContainer, preserveRotation: false);
    }

    private RectTransform FindOrCreateContainer(string containerName, Action<GameObject> onObjectCreated)
    {
        Transform existing = transform.Find(containerName);
        if (existing != null)
        {
            RectTransform existingRect = existing.GetComponent<RectTransform>();
            if (existingRect != null)
                return existingRect;
        }

        GameObject obj = new GameObject(containerName, typeof(RectTransform));
        obj.layer = gameObject.layer;
        obj.transform.SetParent(transform, false);
        onObjectCreated?.Invoke(obj);
        return obj.GetComponent<RectTransform>();
    }

    private static void ConfigureContainerRect(RectTransform rt, bool preserveRotation)
    {
        if (rt == null)
            return;

        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.localScale = Vector3.one;
        if (!preserveRotation)
            rt.localRotation = Quaternion.identity;
    }

    private GameObject CreateKeyObject(
        GameObject prefab,
        RectTransform parent,
        string objectName,
        string keyId,
        float defaultFontSize,
        Action<GameObject> onObjectCreated)
    {
        GameObject instance;
        if (prefab != null)
        {
            instance = Instantiate(prefab, parent, false);
            instance.name = objectName;
        }
        else
        {
            instance = CreateDefaultKeyTemplate(parent, objectName, defaultFontSize);
        }

        instance.layer = gameObject.layer;
        KanaGeneratedKeyMarker marker = EnsureComponent<KanaGeneratedKeyMarker>(instance);
        marker.SetKeyId(keyId);

        TMP_Text label = instance.GetComponentInChildren<TMP_Text>(true);
        if (label != null && fontAsset != null && label.font == null)
            label.font = fontAsset;

        onObjectCreated?.Invoke(instance);
        return instance;
    }

    private GameObject CreateDefaultKeyTemplate(RectTransform parent, string objectName, float fontSize)
    {
        GameObject obj = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        obj.layer = gameObject.layer;
        obj.transform.SetParent(parent, false);

        Image img = obj.GetComponent<Image>();
        img.color = new Color(1f, 1f, 1f, 0.96f);
        img.raycastTarget = false;
        if (keyBackgroundSprite != null)
        {
            img.sprite = keyBackgroundSprite;
            img.type = Image.Type.Sliced;
        }

        GameObject textObj = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        textObj.layer = gameObject.layer;
        textObj.transform.SetParent(obj.transform, false);

        RectTransform textRt = textObj.GetComponent<RectTransform>();
        textRt.anchorMin = Vector2.zero;
        textRt.anchorMax = Vector2.one;
        textRt.offsetMin = new Vector2(3f, 2f);
        textRt.offsetMax = new Vector2(-3f, -2f);

        TextMeshProUGUI tmp = textObj.GetComponent<TextMeshProUGUI>();
        if (fontAsset != null)
            tmp.font = fontAsset;
        tmp.fontSize = fontSize;
        tmp.enableAutoSizing = true;
        tmp.fontSizeMin = Mathf.Max(8f, fontSize * 0.55f);
        tmp.fontSizeMax = fontSize;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.enableWordWrapping = false;
        tmp.overflowMode = TextOverflowModes.Overflow;
        tmp.color = new Color(0.14f, 0.16f, 0.22f, 1f);
        tmp.raycastTarget = false;

        return obj;
    }

    private void ResolveDefaultAssets()
    {
        if (fontAsset == null)
        {
            TMP_Text[] sceneTexts = FindObjectsOfType<TMP_Text>(true);
            for (int i = 0; i < sceneTexts.Length; i++)
            {
                if (sceneTexts[i] != null && sceneTexts[i].font != null &&
                    sceneTexts[i].font.name.IndexOf("NotoSansJP", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    fontAsset = sceneTexts[i].font;
                    break;
                }
            }
        }

        if (fontAsset == null)
        {
            TMP_FontAsset[] loadedFonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            for (int i = 0; i < loadedFonts.Length; i++)
            {
                if (loadedFonts[i] != null &&
                    loadedFonts[i].name.IndexOf("NotoSansJP", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    fontAsset = loadedFonts[i];
                    break;
                }
            }
        }

#if UNITY_EDITOR
        if (fontAsset == null)
        {
            string[] guids = UnityEditor.AssetDatabase.FindAssets("NotoSansJP t:TMP_FontAsset");
            if (guids != null && guids.Length > 0)
            {
                string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guids[0]);
                fontAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            }
        }
#endif

        if (keyBackgroundSprite == null)
        {
            Image[] sceneImages = FindObjectsOfType<Image>(true);
            for (int i = 0; i < sceneImages.Length; i++)
            {
                if (sceneImages[i] != null && sceneImages[i].sprite != null &&
                    sceneImages[i].sprite.name.IndexOf("UISprite", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    keyBackgroundSprite = sceneImages[i].sprite;
                    break;
                }
            }
        }
    }

    private static void ConfigureCenteredRect(RectTransform rt, Vector2 anchoredPosition, Vector2 size)
    {
        if (rt == null)
            return;

        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = anchoredPosition;
        rt.sizeDelta = size;
        rt.localRotation = Quaternion.identity;
        rt.localScale = Vector3.one;
    }

    private void SyncBoxCollider(GameObject obj, Vector2 visualSize)
    {
        BoxCollider col = EnsureComponent<BoxCollider>(obj);
        col.isTrigger = true;
        col.center = new Vector3(0f, 0f, colliderCenterZ);
        col.size = new Vector3(
            Mathf.Max(1f, visualSize.x + colliderPadding),
            Mathf.Max(1f, visualSize.y + colliderPadding),
            Mathf.Max(1f, colliderDepth));
    }

    private static T EnsureComponent<T>(GameObject obj) where T : Component
    {
        T comp = obj.GetComponent<T>();
        if (comp == null)
            comp = obj.AddComponent<T>();
        return comp;
    }

    private static EditKeySpec FindEditSpec(KanaEditAction action)
    {
        for (int i = 0; i < EditKeySpecs.Length; i++)
        {
            if (EditKeySpecs[i].Action == action)
                return EditKeySpecs[i];
        }

        return new EditKeySpec(action, action.ToString(), $"EditKey_{action}");
    }
}
