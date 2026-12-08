using DG.Tweening;
using UnityEngine;

// 08/12 perf: room for 200 tweens / 50 sequences before the first scene, so the card deal, the chain playback and the
// floating numbers never make DOTween grow its pools in the middle of a fight (a growth = a GC spike + the Console
// warning "Max Tweens reached: capacity has automatically been increased"). 200 / 50 is also DOTween's own default:
// raise the numbers here only if that warning ever shows.
// SetTweensCapacity, not DOTween.Init().SetCapacity: with Domain Reload off, DOTween keeps "isQuitting" from the last
// Play until its own BeforeSceneLoad reset, and Init() returns null while it is set (the order of BeforeSceneLoad
// methods is not fixed) -> NullReferenceException on the 2nd Play. SetTweensCapacity needs no Init.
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
