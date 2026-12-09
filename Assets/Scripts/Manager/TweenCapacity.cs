using DG.Tweening;
using UnityEngine;

public static class TweenCapacity
{
    private const int Tweeners = 200;
    private const int Sequences = 50;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Apply()
    {
        DOTween.SetTweensCapacity(Tweeners, Sequences);
    }
}
