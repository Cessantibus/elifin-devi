using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class Level5SurvivalSettings : MonoBehaviour
{
    [Header("Can")]
    [Min(0f)]
    [Tooltip("Toplanan can artısının yeniden çıkmasına kadar geçen saniye.")]
    public float CanYenilenmeSuresi = 12f;

    [Tooltip("Bu nesnenin altındaki her nesne bir can doğma noktasıdır.")]
    public Transform CanNoktalari;

    [Header("Hayalet modelleri")]
    public GameObject NormalModel;
    public GameObject KirmiziModel;
    public GameObject SariModel;

    [Header("Hayalet başlangıç konumları")]
    public Transform NormalKonum;
    public Transform KirmiziKonum;
    public Transform SariKonum;

    public IEnumerable<GameObject> GhostModels()
    {
        yield return NormalModel;
        yield return KirmiziModel;
        yield return SariModel;
    }

    private void OnDrawGizmos()
    {
        if (CanNoktalari)
        {
            Gizmos.color = Color.green;
            foreach (Transform point in CanNoktalari)
            {
                Gizmos.DrawLine(point.position - Vector3.right * 0.3f, point.position + Vector3.right * 0.3f);
                Gizmos.DrawLine(point.position - Vector3.up * 0.3f, point.position + Vector3.up * 0.3f);
            }
        }
        DrawGhostMarker(NormalKonum, Color.white);
        DrawGhostMarker(KirmiziKonum, Color.red);
        DrawGhostMarker(SariKonum, Color.yellow);
    }

    private static void DrawGhostMarker(Transform point, Color color)
    {
        if (!point)
            return;
        Gizmos.color = color;
        Gizmos.DrawWireSphere(point.position + Vector3.up * 0.4f, 0.4f);
    }
}