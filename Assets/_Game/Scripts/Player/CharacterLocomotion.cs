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

    public static void Attach(GameObject visual, AnimationClip idle, AnimationClip run)
    {
        Animator animator = visual.GetComponentInChildren<Animator>();
        if (animator == null || idle == null || run == null)
            return;

        var locomotion = visual.AddComponent<CharacterLocomotion>();
        locomotion.actor = visual.transform.parent;
        locomotion.previousPosition = locomotion.actor.position;
        animator.applyRootMotion = false;
        locomotion.graph = PlayableGraph.Create("Character Locomotion");
        locomotion.graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
        locomotion.mixer = AnimationMixerPlayable.Create(locomotion.graph, 2);
        locomotion.mixer.ConnectInput(0, AnimationClipPlayable.Create(locomotion.graph, idle), 0, 1f);
        locomotion.mixer.ConnectInput(1, AnimationClipPlayable.Create(locomotion.graph, run), 0, 0f);
        AnimationPlayableOutput.Create(locomotion.graph, "Locomotion", animator).SetSourcePlayable(locomotion.mixer);
        locomotion.graph.Play();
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
        mixer.SetInputWeight(0, 1f - runWeight);
        mixer.SetInputWeight(1, runWeight);
    }

    private void OnDestroy()
    {
        if (graph.IsValid())
            graph.Destroy();
    }
}
