using UnityEngine;

/// <summary>
/// KanaRingLayoutによって自動生成されたオブジェクトを識別するためのマーカーです。
/// UnityのMonoScript参照を安定させるため、単独ファイルとして定義しています。
/// </summary>
public class KanaGeneratedKeyMarker : MonoBehaviour
{
    [SerializeField] private string keyId;

    public string KeyId => keyId;

    public void SetKeyId(string id)
    {
        keyId = id;
    }
}
