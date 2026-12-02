using UnityEngine;

// Something to look at in the world (painting, drawing, note on a table): interacting shows its text at the bottom
public class ExamineText : MonoBehaviour, IInteractable, IInteractionPrompt
{
    [TextArea(2, 5)]
    [SerializeField] string text;
    [Tooltip("Seconds the text stays on screen")]
    [SerializeField] float duration = 5f;
    [SerializeField] float promptHeight = 0.1f;

    public string PromptLabel => null;
    public Vector3 PromptAnchor => PromptAnchors.Above(this, promptHeight);

    public void Interact()
    {
        WorldMessage.Show(text, duration);
    }
}
