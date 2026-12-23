using UnityEngine;

public class GamePause : MonoBehaviour
{
    public static GamePause Instance { get; private set; }
    public bool IsPaused { get; private set; }
    // [SerializeField] private UnityEngine.Rendering.Volume pauseVolume;

    private void Awake()
    {
        Instance = this;
        IsPaused = false;
    }

    public void TogglePause()
    {
        IsPaused = !IsPaused;
        // pauseVolume.weight = IsPaused ? 1f : 0f;
    }
    
}