using UnityEngine;

// Marks where the two open pages of a diary are, so the save screen can write on them.
// Each anchor sits on the page surface: its local XY plane is the page (Y = toward the top of the page)
// and it faces its -Z, toward the reader. Filled by Tools > Amidst Doubts > Props > Build Save Room Props
public class DiaryPages : MonoBehaviour
{
    [Tooltip("Page on the reader's left")]
    public Transform leftPage;
    [Tooltip("Page on the reader's right")]
    public Transform rightPage;
    [Tooltip("Writable area of one page, in meters (width, height)")]
    public Vector2 pageSize = new Vector2(0.16f, 0.24f);

    [Header("Close-up view")]
    public Renderer book;
    public Renderer pen;
    [Tooltip("Where the pen rests while the diary is held up: in the fold between the pages, along it")]
    public Transform penRest;
    [Tooltip("Unlit look used up close, so the room's lights never wash the pages out")]
    public Material bookViewMaterial;
    public Material penViewMaterial;
}
