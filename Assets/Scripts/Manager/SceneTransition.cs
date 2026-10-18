using System;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

// Full-screen flash between scenes (ported from GMTK-Game-Jam-2026): fade in -> callback (load the scene) -> wait
// -> fade out. Lives on CanvasInAllScene (DontDestroyOnLoad, sorting order 9999, above every other canvas).
// Real time: it works while the game is paused or in slow motion. Blocks clicks only while it plays.
[RequireComponent(typeof(Canvas))]
[RequireComponent(typeof(CanvasScaler))]
[RequireComponent(typeof(GraphicRaycaster))]
public class SceneTransition : MonoBehaviour
{
    public static SceneTransition Instance { get; private set; }

    [Header("Parts")]
    [SerializeField] private Image flashImage;

    [Header("Settings (real seconds)")]
    [SerializeField] private int sortingOrder = 9999;
    [SerializeField] private Color flashColor = Color.black;
    [SerializeField, Min(0f)] private float fadeInTime = 0.25f;
    [SerializeField, Min(0f)] private float fadeOutTime = 0.35f;
    [SerializeField, Min(0f)] private float waitTime = 0.2f;

    private Sequence flashSequence;

    public bool IsTransitioning { get; private set; }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        if (transform.parent == null) DontDestroyOnLoad(gameObject);

        Canvas canvas = GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;

        if (flashImage != null)
        {
            flashImage.color = new Color(flashColor.r, flashColor.g, flashColor.b, 0f);
            flashImage.raycastTarget = false;
            flashImage.gameObject.SetActive(true);
        }
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;   // Domain Reload is off
        flashSequence?.Kill();
    }

    // midFlashCallback runs when the screen is fully covered (load the next scene there).
    public void PlayTransition(Action midFlashCallback = null)
    {
        if (IsTransitioning || flashImage == null)
        {
            if (flashImage == null) midFlashCallback?.Invoke();
            return;
        }
        IsTransitioning = true;
        flashImage.raycastTarget = true;

        flashSequence = DOTween.Sequence().SetUpdate(true).SetLink(gameObject)
            .Append(flashImage.DOFade(1f, fadeInTime))
            .AppendCallback(() => midFlashCallback?.Invoke())
            .AppendInterval(waitTime)
            .Append(flashImage.DOFade(0f, fadeOutTime))
            .OnComplete(() =>
            {
                IsTransitioning = false;
                flashImage.raycastTarget = false;
            });
    }
}
