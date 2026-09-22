using System;
using System.Runtime.Serialization;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.SceneManagement;

public class MainMenu : MonoBehaviour
{
    [SerializeField] private GameObject scenesMenu;

    public void LoadScene(string sceneName)
    {
        SceneManager.LoadScene(sceneName);
    }

    public void OpenScenesMenu()
    {
        scenesMenu.SetActive(true);
    }   
    
    public void CloseScenesMenu()
    {
        scenesMenu.SetActive(false);
    }

    public void QuitGame()
    {
        Application.Quit();
    }
}
