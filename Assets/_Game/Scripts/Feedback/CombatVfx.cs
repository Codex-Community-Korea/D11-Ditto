using UnityEngine;

public sealed class CombatVfx : MonoBehaviour
{
    private ParticleSystem[] particles;
    private GameObject model;
    private bool continuous;
    private float earliestCleanup;
    private float quietSince = -1f;
    private float tailDuration;

    public static CombatVfx Play(GameObject prefab, Vector3 position, Quaternion rotation, Transform parent = null,
        bool continuous = false, bool localParticles = false, float scale = 1f)
    {
        if (prefab == null)
            return null;

        var root = new GameObject(prefab.name + " Playback");
        root.SetActive(false);
        root.transform.SetParent(parent);
        root.transform.SetPositionAndRotation(position, rotation);
        root.transform.localScale = Vector3.one * scale;
        var effect = root.AddComponent<CombatVfx>();
        effect.continuous = continuous;
        effect.model = Instantiate(prefab, root.transform, false);
        effect.model.transform.localPosition = Vector3.zero;
        foreach (Collider collider in effect.model.GetComponentsInChildren<Collider>(true))
            collider.enabled = false;

        effect.particles = effect.model.GetComponentsInChildren<ParticleSystem>(true);
        foreach (ParticleSystem particle in effect.particles)
        {
            ParticleSystem.MainModule main = particle.main;
            main.stopAction = ParticleSystemStopAction.None;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            if (scale != 1f)
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            if (localParticles)
                main.simulationSpace = ParticleSystemSimulationSpace.Local;
            if (!continuous)
                main.loop = false;
        }
        foreach (TrailRenderer trail in effect.model.GetComponentsInChildren<TrailRenderer>(true))
            effect.tailDuration = Mathf.Max(effect.tailDuration, trail.time);

        float minimumDuration = effect.particles.Length > 0 ? 0.2f : 1f;
        effect.earliestCleanup = Time.time + minimumDuration;
        effect.model.SetActive(true);
        root.SetActive(true);
        return effect;
    }

    public void StopEmitting()
    {
        continuous = false;
        foreach (ParticleSystem particle in particles)
        {
            if (particle != null && particle.gameObject.activeInHierarchy)
                particle.Stop(false, ParticleSystemStopBehavior.StopEmitting);
        }
        foreach (TrailRenderer trail in GetComponentsInChildren<TrailRenderer>())
            trail.emitting = false;
    }

    private void LateUpdate()
    {
        if (continuous || Time.time < earliestCleanup || Time.deltaTime == 0f)
            return;
        if (model == null || !model.activeInHierarchy)
        {
            Destroy(gameObject);
            return;
        }

        foreach (ParticleSystem particle in particles)
        {
            if (particle != null && particle.gameObject.activeInHierarchy && particle.IsAlive(false))
            {
                quietSince = -1f;
                return;
            }
        }

        if (quietSince < 0f)
            quietSince = Time.time;
        if (Time.time >= quietSince + Mathf.Max(0.1f, tailDuration))
            Destroy(gameObject);
    }
}
