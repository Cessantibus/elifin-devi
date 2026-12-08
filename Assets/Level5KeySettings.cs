using UnityEngine;

[DisallowMultipleComponent]
public sealed class Level5KeySettings : MonoBehaviour
{
    [Header("Duruş ve dönüş")]
    [Tooltip("Modelin başlangıç açısı. X, Y ve Z değerleri derece cinsindendir.")]
    public Vector3 DurusAcisi;

    [Tooltip("Dünya ekseni. Dikey dönüş için X = 0, Y = 1, Z = 0.")]
    public Vector3 DonusEkseni = Vector3.up;

    [Tooltip("Saniyedeki dönüş açısı. Sıfırda durur, negatif değer ters yönde döndürür.")]
    public float DonusHizi = 90f;

    [Header("Salınım")]
    [Tooltip("Dünya ekseni. Yukarı aşağı hareket için X = 0, Y = 1, Z = 0.")]
    public Vector3 SalinimEkseni = Vector3.up;

    [Min(0f)]
    [Tooltip("Doğma noktasından her yöne maksimum uzaklık. Sıfırda salınım durur.")]
    public float SalinimMesafesi = 0.24f;

    [Min(0.05f)]
    [Tooltip("Tam bir yukarı aşağı salınımın süresi, saniye cinsinden.")]
    public float SalinimSuresi = 2f;

    public int SpawnPointCount => transform.childCount;

    private void OnDrawGizmos()
    {
        Gizmos.color = new Color(1f, 0.73f, 0.08f);
        var offset = SalinimEkseni.normalized * SalinimMesafesi;
        foreach (Transform marker in transform)
        {
            Gizmos.DrawWireSphere(marker.position, 0.18f);
            Gizmos.DrawLine(marker.position - offset, marker.position + offset);
        }
    }
}