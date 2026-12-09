using System.Collections.Generic;
using UnityEngine;

// The arena background follows the stage (on the "Arena" object, added by Tools > Project D > Setup Everything):
// every fight shows StageDataSO.GetBackground(index) with its torch flames (torch_flame flipbooks placed at
// GetTorches(index), art px from the top-left of the background, flame pivot = bottom centre). A fight without a
// background (and no stage background) keeps whatever the scene shows. Vignette / enemy-turn tint stay as they are.
public class StageBackgroundView : MonoBehaviour
{
    [SerializeField] private SpriteRenderer background;
    [SerializeField] private Sprite[] flameFrames = new Sprite[0];
    [SerializeField, Min(1f)] private float flameFps = 8f;
    [SerializeField] private int flameSortingOrder = -95;

    private readonly List<GameObject> flames = new List<GameObject>();
    private StageManager stage;
    private bool hasReplacedSceneFlames;

    public SpriteRenderer Background => background;   // CombatCameraFx keeps the view inside it (09/12)

    private void Start()
    {
        stage = FindAnyObjectByType<StageManager>();
        if (stage == null || background == null) return;
        stage.EncounterStarted += Apply;
        if (stage.IsRunning) Apply(stage.CurrentIndex);
    }

    private void OnDestroy()
    {
        if (stage != null) stage.EncounterStarted -= Apply;
    }

    private void Apply(int index)
    {
        if (stage.StageData == null) return;
        Sprite sprite = stage.StageData.GetBackground(index);
        if (sprite == null || (sprite == background.sprite && hasReplacedSceneFlames)) return;

        background.sprite = sprite;
        RebuildFlames(stage.StageData.GetTorches(index));
    }

    private void RebuildFlames(Vector2[] torches)
    {
        if (!hasReplacedSceneFlames)   // the flames the scene was built with (bg_dungeon's torches)
        {
            foreach (SpriteFlipbook old in GetComponentsInChildren<SpriteFlipbook>(true)) Destroy(old.gameObject);
            hasReplacedSceneFlames = true;
        }
        foreach (GameObject flame in flames) Destroy(flame);
        flames.Clear();
        if (flameFrames == null || flameFrames.Length == 0) return;

        Sprite sprite = background.sprite;
        Transform bgTransform = background.transform;
        float artPixel = bgTransform.lossyScale.x / sprite.pixelsPerUnit;   // 9 / 100 = 0.09 units
        Vector3 center = bgTransform.position;
        foreach (Vector2 torch in torches)
        {
            GameObject flame = new GameObject("TorchFlame");
            flame.transform.SetParent(transform, false);
            flame.transform.position = center + new Vector3((torch.x - sprite.rect.width * 0.5f) * artPixel,
                                                            (sprite.rect.height * 0.5f - torch.y) * artPixel, 0f);
            flame.transform.localScale = bgTransform.localScale;
            SpriteRenderer renderer = flame.AddComponent<SpriteRenderer>();
            renderer.sprite = flameFrames[0];
            renderer.sortingOrder = flameSortingOrder;
            flame.AddComponent<SpriteFlipbook>().SetFrames(flameFrames, flameFps);
            flames.Add(flame);
        }
    }

#if UNITY_EDITOR
    public void EditorSetup(SpriteRenderer backgroundRenderer, Sprite[] frames)
    {
        background = backgroundRenderer;
        flameFrames = frames ?? new Sprite[0];
    }
#endif
}
