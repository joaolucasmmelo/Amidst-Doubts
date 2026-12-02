using UnityEngine;

// Turns on the PS1 screen look (Shaders/PS1Screen, a URP Full Screen Pass added by Setup PS1 Effect) while this
// component is in the scene and enabled. Scenes without it look normal. Values can be tuned live in Play mode.
// Defaults are a softer take than the real console (240 lines, 32 levels, full dither)
public class PS1Effect : MonoBehaviour
{
    [Tooltip("0 = off, 1 = full effect")]
    [SerializeField, Range(0f, 1f)] float strength = 1f;
    [Tooltip("Screen lines of the 'console' resolution: lower = bigger pixels (PS1: 240)")]
    [SerializeField, Range(120f, 720f)] float lines = 360f;
    [Tooltip("Levels per color channel (PS1: 32). Lower = more banding")]
    [SerializeField, Range(4f, 64f)] float colorSteps = 40f;
    [Tooltip("How much the ordered dither mixes neighbouring color levels")]
    [SerializeField, Range(0f, 1f)] float dither = 0.5f;

    static readonly int StrengthId = Shader.PropertyToID("_PS1Strength");
    static readonly int LinesId = Shader.PropertyToID("_PS1Lines");
    static readonly int ColorStepsId = Shader.PropertyToID("_PS1ColorSteps");
    static readonly int DitherId = Shader.PropertyToID("_PS1Dither");

    void OnEnable()
    {
        Apply();
    }

    void OnValidate()
    {
        if (isActiveAndEnabled)
        {
            Apply();
        }
    }

    void OnDisable()
    {
        Shader.SetGlobalFloat(StrengthId, 0f);
    }

    void Apply()
    {
        Shader.SetGlobalFloat(StrengthId, strength);
        Shader.SetGlobalFloat(LinesId, lines);
        Shader.SetGlobalFloat(ColorStepsId, colorSteps);
        Shader.SetGlobalFloat(DitherId, dither);
    }
}
