using System.Collections.Generic;
using UnityEngine;

/// <summary>Release 時にだけ分類結果を判定する領域。</summary>
public class ClassificationZone : MonoBehaviour
{
    public enum AcceptedType { Sphere, Cube }
    public AcceptedType acceptedType;

    private static readonly List<ClassificationZone> ActiveZones = new List<ClassificationZone>();
    private Collider[] zoneColliders;

    private void Awake() => zoneColliders = GetComponentsInChildren<Collider>();

    private void OnEnable()
    {
        if (!ActiveZones.Contains(this)) ActiveZones.Add(this);
    }

    private void OnDisable() => ActiveZones.Remove(this);

    /// <summary>有効な Release からのみ呼ぶ。正しい領域が一つでも重なれば正解扱いにする。</summary>
    public static void TryClassifyReleasedObject(GrabbableSimple grabbable)
    {
        if (grabbable == null || grabbable.IsHeld || !grabbable.TryMarkClassified()) return;

        Physics.SyncTransforms();
        bool overlapsAnyZone = false;
        bool overlapsCorrectZone = false;
        foreach (ClassificationZone zone in ActiveZones)
        {
            if (zone == null || !zone.Overlaps(grabbable)) continue;
            overlapsAnyZone = true;
            if (zone.Accepts(grabbable.gameObject)) overlapsCorrectZone = true;
        }

        // 領域外への Release は得点変更も削除も行わないため、再度掴めるようにする。
        if (!overlapsAnyZone)
        {
            grabbable.CancelClassification();
            return;
        }

        if (SortGameManager.Instance != null) SortGameManager.Instance.AddScore(overlapsCorrectZone);
        Destroy(grabbable.gameObject);
    }

    private bool Accepts(GameObject grabbable)
    {
        return (acceptedType == AcceptedType.Sphere && grabbable.CompareTag("Sphere")) ||
               (acceptedType == AcceptedType.Cube && grabbable.CompareTag("Cube"));
    }

    private bool Overlaps(GrabbableSimple grabbable)
    {
        Collider[] objectColliders = grabbable.GetComponentsInChildren<Collider>();
        foreach (Collider zoneCollider in zoneColliders)
        {
            if (zoneCollider == null || !zoneCollider.enabled || !zoneCollider.gameObject.activeInHierarchy) continue;
            foreach (Collider objectCollider in objectColliders)
            {
                if (objectCollider == null || !objectCollider.enabled || !objectCollider.gameObject.activeInHierarchy) continue;
                if (Physics.ComputePenetration(zoneCollider, zoneCollider.transform.position, zoneCollider.transform.rotation,
                    objectCollider, objectCollider.transform.position, objectCollider.transform.rotation, out _, out _)) return true;
            }
        }
        return false;
    }
}
