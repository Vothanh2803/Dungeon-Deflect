using System;
using UnityEngine;

// Music list of one scene: put it on any object of the scene, AudioManager plays the tracks in random order
// (ported from GMTK-Game-Jam-2026; the file there was SceneBMG.cs).
public class SceneBGM : MonoBehaviour
{
    [Serializable]
    public class BGMTrack
    {
        public string trackName;
        public AudioClip clip;
        [Range(0f, 2f)] public float baseVolume = 1f;
    }

    [SerializeField] private BGMTrack[] tracks = new BGMTrack[0];

    public BGMTrack[] Tracks => tracks;
}
