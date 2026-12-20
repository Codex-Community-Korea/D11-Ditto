using UnityEngine;

internal static class DungeonAudio
{
    private static AudioClip footsteps;
    private static AudioClip skeletonRattle;
    private static AudioClip gate;
    private static AudioClip explosion;

    internal static AudioClip Footsteps => Load(ref footsteps, "stone-footsteps");
    internal static AudioClip SkeletonRattle => Load(ref skeletonRattle, "skeleton-rattle");

    internal static void PlayGate(Vector3 position)
    {
        AudioClip clip = Load(ref gate, "iron-gate");
        if (clip == null)
            return;

        var sound = new GameObject("Iron Gate Sound");
        sound.transform.position = position;
        AudioSource source = sound.AddComponent<AudioSource>();
        source.spatialBlend = 0.75f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = 6f;
        source.maxDistance = 27f;
        source.PlayOneShot(clip, 0.48f);
        Object.Destroy(sound, clip.length + 0.15f);
    }

    internal static void PlayOpeningExplosion(Transform stage, Vector3 position)
    {
        AudioClip clip = Load(ref explosion, "explosion");
        if (clip == null)
            return;

        var sound = new GameObject("Opening Explosion Sound");
        sound.transform.SetParent(stage, false);
        sound.transform.position = position;
        AudioSource source = sound.AddComponent<AudioSource>();
        source.spatialBlend = 0.15f;
        source.PlayOneShot(clip, 0.68f);
    }

    private static AudioClip Load(ref AudioClip clip, string name)
    {
        if (clip == null)
            clip = Resources.Load<AudioClip>("DungeonAudio/" + name);
        return clip;
    }
}
