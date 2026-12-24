using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public class GamePause : MonoBehaviour
{
    public static GamePause Instance { get; private set; }
    public bool IsPaused { get; private set; }

    [SerializeField] private Volume pauseVolume;
    [SerializeField] private float blurFadeSpeed = 14f;
    [SerializeField] private float dimAlpha = 0.35f;

    private Texture2D dimTexture;

    private void Awake()
    {
        Instance = this;
        IsPaused = false;
        EnsurePauseVolume();
        if (pauseVolume != null)
        {
            pauseVolume.weight = 0f;
        }
    }

    private void EnsurePauseVolume()
    {
        if (pauseVolume == null)
        {
            GameObject existing = GameObject.Find("PauseBlur");
            if (existing != null)
            {
                pauseVolume = existing.GetComponent<Volume>();
            }
        }

        if (pauseVolume == null)
        {
            GameObject volGo = new GameObject("PauseBlurRuntime");
            volGo.transform.SetParent(transform);
            pauseVolume = volGo.AddComponent<Volume>();
            pauseVolume.isGlobal = true;
            pauseVolume.priority = 10f;
            pauseVolume.weight = 0f;

            VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();
            DepthOfField dof = profile.Add<DepthOfField>(true);
            dof.mode.overrideState = true;
            dof.mode.value = DepthOfFieldMode.Gaussian;
            dof.gaussianStart.overrideState = true;
            dof.gaussianStart.value = 0f;
            dof.gaussianEnd.overrideState = true;
            dof.gaussianEnd.value = 0.1f;
            dof.gaussianMaxRadius.overrideState = true;
            dof.gaussianMaxRadius.value = 1.5f;
            dof.highQualitySampling.overrideState = true;
            dof.highQualitySampling.value = true;
            pauseVolume.profile = profile;
        }
        else
        {
            pauseVolume.isGlobal = true;
            if (pauseVolume.priority < 10f)
            {
                pauseVolume.priority = 10f;
            }
        }
    }

    public void TogglePause()
    {
        IsPaused = !IsPaused;
    }

    public void SetPaused(bool paused)
    {
        IsPaused = paused;
    }

    private void Update()
    {
        if (IsPaused && NetworkManager.Singleton != null && !NetworkManager.Singleton.IsListening)
        {
            IsPaused = false;
        }

        if (pauseVolume != null)
        {
            float target = IsPaused ? 1f : 0f;
            pauseVolume.weight = Mathf.MoveTowards(pauseVolume.weight, target, Time.unscaledDeltaTime * blurFadeSpeed);
        }
    }

    private void OnGUI()
    {
        if (!IsPaused) return;

        if (dimTexture == null)
        {
            dimTexture = new Texture2D(1, 1);
            dimTexture.SetPixel(0, 0, Color.black);
            dimTexture.Apply();
        }

        // Рисуем затемнение позади кнопок RelayManager, чтобы GUI читался на любом фоне
        GUI.depth = 10;
        Color prev = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, dimAlpha);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), dimTexture);
        GUI.color = prev;
    }

    private void OnDestroy()
    {
        if (dimTexture != null)
        {
            Destroy(dimTexture);
        }
    }
}
