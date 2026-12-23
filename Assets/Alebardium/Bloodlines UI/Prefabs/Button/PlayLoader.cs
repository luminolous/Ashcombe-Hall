using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

public class PlayLoader : MonoBehaviour
{
    [Header("Scene")]
    public string gameSceneName = "Ashcombe";

    [Header("UI")]
    public GameObject menuCanvas;     // Canvas (Scene Manager)
    public GameObject loadingCanvas;  // Canvas (Loading)

    [Header("Musik")]
    public AudioSource menuMusic;     // MenuMusic
    public float musicFadeTime = 1f;  // lama fade out (detik), isi 0 untuk langsung berhenti

    [Header("Opsional")]
    public Slider progressSlider;
    public TMP_Text progressText;

    public float minLoadTime = 3f;    // lama loading minimal (detik)

    public void StartGame()
    {
        menuCanvas.SetActive(false);
        loadingCanvas.SetActive(true);
        if (menuMusic != null) StartCoroutine(FadeOutMusic());
        StartCoroutine(LoadRoutine());
    }

    IEnumerator FadeOutMusic()
    {
        float startVolume = menuMusic.volume;
        float t = 0f;
        while (t < musicFadeTime)
        {
            t += Time.deltaTime;
            menuMusic.volume = Mathf.Lerp(startVolume, 0f, t / musicFadeTime);
            yield return null;
        }
        menuMusic.Stop();
    }

    IEnumerator LoadRoutine()
    {
        AsyncOperation op = SceneManager.LoadSceneAsync(gameSceneName);
        if (op == null)
        {
            Debug.LogError("Scene '" + gameSceneName + "' gagal di-load. Cek nama scene dan Build Profiles.");
            yield break;
        }
        op.allowSceneActivation = false;

        float timer = 0f;
        while (true)
        {
            timer += Time.deltaTime;
            float real = Mathf.Clamp01(op.progress / 0.9f);
            float fake = Mathf.Clamp01(timer / minLoadTime);
            float shown = Mathf.Min(real, fake);

            if (progressSlider) progressSlider.value = shown;
            if (progressText) progressText.text = Mathf.RoundToInt(shown * 100f) + "%";

            if (shown >= 1f) break;
            yield return null;
        }

        op.allowSceneActivation = true;
    }
}