using UnityEngine;

// A letter or a torn diary page lying in the world. It isn't picked up: interacting shows the sheet full screen
// with its text (in the current language) until the player closes it. Unlike inspecting an item, the sheet can't
// be turned around: it's only held up to be read. Placed by Tools > Amidst Doubts > Props > Place Story Letters
public class ReadableNote : MonoBehaviour, IInteractable, IInteractionPrompt
{
    [Tooltip("What is written on the sheet. Written in either language: it must be a line of LocTable")]
    [TextArea(4, 12)]
    [SerializeField] string text;
    [Tooltip("Optional name at the bottom right, under the text (names aren't translated)")]
    [SerializeField] string signature;

    [Header("Sheet on screen")]
    [Tooltip("The blank sheet shown when reading (the text is written over it)")]
    [SerializeField] Texture2D paper;
    [Tooltip("Free space around the text, as a fraction of the sheet: left, top, right, bottom")]
    [SerializeField] Vector4 margins = new Vector4(0.1f, 0.1f, 0.1f, 0.1f);
    [SerializeField] Color ink = new Color(0.12f, 0.1f, 0.12f);
    [Tooltip("Largest font size; long texts shrink to fit the sheet")]
    [SerializeField] float fontSize = 44f;
    [Tooltip("Degrees the sheet is turned on screen, so it looks held rather than scanned")]
    [SerializeField] float tilt = -1.5f;

    [Header("Interaction prompt")]
    [SerializeField] float promptHeight = 0.08f;

    public string Text => text;
    public string Signature => signature;
    public Texture2D Paper => paper;
    public Vector4 Margins => margins;
    public Color Ink => ink;
    public float FontSize => fontSize;
    public float Tilt => tilt;

    public string PromptLabel => Loc.T("Read");
    public Vector3 PromptAnchor => PromptAnchors.Above(this, promptHeight);
    public bool PromptVisible => !NoteReader.IsOpen;

    public void Interact()
    {
        NoteReader.Open(this);
    }

    // Used by the editor tool that places the letters
    public void Setup(string text, string signature, Texture2D paper, Vector4 margins, Color ink, float fontSize, float tilt)
    {
        this.text = text;
        this.signature = signature;
        this.paper = paper;
        this.margins = margins;
        this.ink = ink;
        this.fontSize = fontSize;
        this.tilt = tilt;
    }
}
