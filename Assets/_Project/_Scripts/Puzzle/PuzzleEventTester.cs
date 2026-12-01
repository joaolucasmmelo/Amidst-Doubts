using UnityEngine;

// Test only: called by the PuzzleObject events to show in the Console (and by color) which one fired
public class PuzzleEventTester : MonoBehaviour
{
    [Tooltip("Optional: object that changes color with each event")]
    [SerializeField] Renderer target;
    [SerializeField] Color acceptedColor = Color.yellow;
    [SerializeField] Color solvedColor = Color.green;
    [SerializeField] Color restoredColor = Color.cyan;

    public void OnItemAccepted()
    {
        Debug.Log("[PuzzleEventTester] onItemAccepted: a required item was used, others are still missing", this);
        Paint(acceptedColor);
    }

    public void OnSolved()
    {
        Debug.Log("[PuzzleEventTester] onSolved: the puzzle was solved now", this);
        Paint(solvedColor);
    }

    public void OnRestoredSolved()
    {
        Debug.Log("[PuzzleEventTester] onRestoredSolved: the scene loaded with the puzzle already solved", this);
        Paint(restoredColor);
    }

    // URP Lit maps Material.color to _BaseColor
    void Paint(Color color)
    {
        if (target != null)
        {
            target.material.color = color;
        }
    }
}
