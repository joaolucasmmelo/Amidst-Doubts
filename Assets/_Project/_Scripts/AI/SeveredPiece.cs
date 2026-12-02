using UnityEngine;

// A body part that came off (EnemyDismember). Its mesh was baked at runtime: free it with the piece
public class SeveredPiece : MonoBehaviour
{
    void OnDestroy()
    {
        MeshFilter filter = GetComponent<MeshFilter>();
        if (filter != null && filter.sharedMesh != null)
        {
            Destroy(filter.sharedMesh);
        }
    }
}
