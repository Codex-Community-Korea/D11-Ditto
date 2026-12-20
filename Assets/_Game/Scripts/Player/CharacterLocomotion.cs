using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

public sealed class CharacterLocomotion : MonoBehaviour
{
    private PlayableGraph graph;
    private AnimationMixerPlayable mixer;
    private Transform actor;
    private Vector3 previousPosition;
    private float runWeight;
    private AnimationClipPlayable swing;
    private float swingEndsAt;
    private AnimationClipPlayable aim;
    private float aimWeight;
    public bool IsAiming { get; set; }

    public static CharacterLocomotion Attach(GameObject visual, AnimationClip idle, AnimationClip run,
        AnimationClip swingClip = null, AnimationClip aimClip = null)
    {
        Animator animator = visual.GetComponentInChildren<Animator>();
        if (animator == null || idle == null || run == null)
            return null;

        var locomotion = visual.AddComponent<CharacterLocomotion>();
        locomotion.actor = visual.transform.parent;
        locomotion.previousPosition = locomotion.actor.position;
        animator.applyRootMotion = false;
        locomotion.graph = PlayableGraph.Create("Character Locomotion");
        locomotion.graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
        locomotion.mixer = AnimationMixerPlayable.Create(locomotion.graph, aimClip != null ? 4 : swingClip != null ? 3 : 2);
        locomotion.mixer.ConnectInput(0, AnimationClipPlayable.Create(locomotion.graph, idle), 0, 1f);
        locomotion.mixer.ConnectInput(1, AnimationClipPlayable.Create(locomotion.graph, run), 0, 0f);
        if (swingClip != null)
        {
            locomotion.swing = AnimationClipPlayable.Create(locomotion.graph, swingClip);
            locomotion.mixer.ConnectInput(2, locomotion.swing, 0, 0f);
        }
        if (aimClip != null)
        {
            locomotion.aim = AnimationClipPlayable.Create(locomotion.graph, aimClip);
            locomotion.aim.SetTime(aimClip.length * 0.7f);
            locomotion.aim.SetSpeed(0);
            locomotion.IsAiming = true;
            locomotion.aimWeight = 1f;
            locomotion.mixer.SetInputWeight(0, 0f);
            locomotion.mixer.ConnectInput(3, locomotion.aim, 0, 1f);
        }
        AnimationPlayableOutput.Create(locomotion.graph, "Locomotion", animator).SetSourcePlayable(locomotion.mixer);
        locomotion.graph.Play();
        return locomotion;
    }

    public void PlaySwing(float duration)
    {
        if (!swing.IsValid())
            return;
        swing.SetTime(0);
        swing.SetSpeed(swing.GetAnimationClip().length / duration);
        swingEndsAt = Time.time + duration;
    }

    private void LateUpdate()
    {
        Vector3 position = actor.position;
        Vector3 delta = position - previousPosition;
        previousPosition = position;
        delta.y = 0f;
        if (Time.deltaTime <= 0f)
            return;

        float speed = delta.magnitude / Time.deltaTime;
        float targetWeight = speed > 0.2f && delta.sqrMagnitude < 4f ? 1f : 0f;
        runWeight = Mathf.MoveTowards(runWeight, targetWeight, Time.deltaTime * 9f);
        aimWeight = Mathf.MoveTowards(aimWeight, aim.IsValid() && IsAiming ? 1f : 0f, Time.deltaTime * 14f);
        float attackWeight = Mathf.Clamp01((swingEndsAt - Time.time) / 0.06f) * (1f - aimWeight * 0.75f);
        float locomotionWeight = (1f - attackWeight) * (1f - aimWeight);
        mixer.SetInputWeight(0, (1f - runWeight) * locomotionWeight);
        mixer.SetInputWeight(1, runWeight * locomotionWeight);
        if (swing.IsValid())
            mixer.SetInputWeight(2, attackWeight);
        if (aim.IsValid())
            mixer.SetInputWeight(3, aimWeight * (1f - attackWeight));
    }

    private void OnDestroy()
    {
        if (graph.IsValid())
            graph.Destroy();
    }
}
