using UnityEngine;

public sealed class MovementAudio : MonoBehaviour
{
    private AudioSource source;
    private CharacterController motor;
    private PlayerController player;
    private Health health;
    private Vector3 previousPosition;
    private bool started;

    internal static void Attach(GameObject actor, AudioClip clip, bool playerFootsteps)
    {
        if (clip == null)
            return;

        MovementAudio audio = actor.AddComponent<MovementAudio>();
        audio.source = actor.AddComponent<AudioSource>();
        audio.source.playOnAwake = false;
        audio.source.loop = true;
        audio.source.clip = clip;
        audio.source.volume = playerFootsteps ? 0.16f : 0.1f;
        audio.source.priority = playerFootsteps ? 64 : 176;
        audio.source.spatialBlend = playerFootsteps ? 0f : 1f;
        audio.source.rolloffMode = AudioRolloffMode.Linear;
        audio.source.minDistance = 5f;
        audio.source.maxDistance = 21f;
        audio.source.dopplerLevel = 0f;
    }

    private void Awake()
    {
        motor = GetComponent<CharacterController>();
        player = GetComponent<PlayerController>();
        health = GetComponent<Health>();
    }

    private void OnEnable() => previousPosition = transform.position;

    private void LateUpdate()
    {
        Vector3 current = transform.position;
        Vector3 movement = current - previousPosition;
        previousPosition = current;
        movement.y = 0f;
        float threshold = 0.18f * Time.deltaTime;
        bool moving = Time.deltaTime > 0f && movement.sqrMagnitude > threshold * threshold
            && movement.sqrMagnitude < 4f && motor != null && motor.isGrounded
            && (health == null || health.IsAlive) && (player == null || !player.IsRolling);
        if (source == null)
            return;
        if (!moving)
        {
            if (source.isPlaying)
                source.Pause();
            return;
        }
        if (source.isPlaying)
            return;
        if (started)
        {
            source.UnPause();
            return;
        }

        source.Play();
        if (player == null)
            source.time = Mathf.Repeat(GetInstanceID() * 0.217f, source.clip.length);
        started = true;
    }

    private void OnDisable()
    {
        if (source != null)
            source.Stop();
        started = false;
    }
}
