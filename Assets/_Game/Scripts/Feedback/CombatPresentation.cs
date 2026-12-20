using UnityEngine;

public sealed class CombatPresentation : ScriptableObject
{
    internal enum Cue
    {
        Swing, Spin, Blade, Frenzy, Roll, BorrowSword, BorrowArcher, BorrowMage, BorrowGuardian,
        AllyAttack, AllyCommand, EnemySkill, BossSword, BossBones
    }

    [SerializeField] private AudioClip[] skillSounds;
    [SerializeField] private AnimationClip bossSlash;
    private static CombatPresentation loaded;
    private static float lastAllyAttack = float.NegativeInfinity;
    private static float lastEnemySkill = float.NegativeInfinity;

    private static CombatPresentation Current => loaded != null
        ? loaded : loaded = Resources.Load<CombatPresentation>("CombatPresentation");
    internal static AnimationClip BossSlash => Current != null ? Current.bossSlash : null;

    internal static void Play(Cue cue, Vector3 position, float volume = 0.48f)
    {
        CombatPresentation palette = Current;
        int index = (int)cue;
        if (palette == null || palette.skillSounds == null || index >= palette.skillSounds.Length)
            return;

        AudioClip clip = palette.skillSounds[index];
        if (clip == null)
            return;

        float now = Time.unscaledTime;
        if (cue == Cue.AllyAttack)
        {
            if (now - lastAllyAttack < 0.17f)
                return;
            lastAllyAttack = now;
        }
        else if (cue == Cue.EnemySkill)
        {
            if (now - lastEnemySkill < 0.14f)
                return;
            lastEnemySkill = now;
        }

        AudioSource source = new GameObject(clip.name + " Sound").AddComponent<AudioSource>();
        source.transform.position = position;
        source.clip = clip;
        source.volume = volume;
        source.spatialBlend = 0.75f;
        source.minDistance = 6f;
        source.maxDistance = 32f;
        source.Play();
        Destroy(source.gameObject, clip.length + 0.1f);
    }
}
