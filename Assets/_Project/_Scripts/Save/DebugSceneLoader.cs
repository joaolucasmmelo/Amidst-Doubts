using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

// Test helper for the session save: loads another scene when a key is pressed (U by default).
// The current scene is unloaded, so everything is saved to GameSession and restored in the new scene
public class DebugSceneLoader : MonoBehaviour
{
    [Tooltip("Scene to load; it must be in the Build Profiles scene list")]
    [SerializeField] string sceneName = "TestScene2";
    [SerializeField] Key key = Key.U;

    void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null || !keyboard[key].wasPressedThisFrame)
        {
            return;
        }
        // Loading while paused would carry the frozen time scale into the new scene
        Time.timeScale = 1f;
        Debug.Log($"[DebugSceneLoader] Loading '{sceneName}'");
        SceneManager.LoadScene(sceneName);
    }
}
