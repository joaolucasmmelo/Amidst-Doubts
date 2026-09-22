using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using TMPro;

public class SceneSelector : MonoBehaviour
{
    [Header("UI References")]
    [SerializeField] private Transform contentContainer;
    [SerializeField] private GameObject buttonPrefab;

    void Start()
    {
        PopulateSceneMenu();
    }

    void PopulateSceneMenu()
    {
        // get the total number of scenes added to your build settings
        // remember to do Build Profiles > Scene List > Open Scene List > Add Open Scenes
        int sceneCount = SceneManager.sceneCountInBuildSettings;

        for (int i = 0; i < sceneCount; i++)
        {
            string scenePath = SceneUtility.GetScenePathByBuildIndex(i);
            string sceneName = System.IO.Path.GetFileNameWithoutExtension(scenePath);

            GameObject newButton = Instantiate(buttonPrefab, contentContainer);

            TMP_Text buttonText = newButton.GetComponentInChildren<TMP_Text>();
            if (buttonText != null) buttonText.text = sceneName;

            int buildIndex = i;
            newButton.GetComponent<Button>().onClick.AddListener(() => LoadTargetScene(buildIndex));
        }
    }

    void LoadTargetScene(int index)
    {
        SceneManager.LoadScene(index);
    }
}
