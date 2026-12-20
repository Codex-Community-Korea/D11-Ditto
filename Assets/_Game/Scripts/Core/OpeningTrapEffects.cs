using UnityEngine;

public sealed class OpeningTrapEffects : MonoBehaviour
{
    internal sealed class TrapBurst
    {
        internal Vector3 ground;
        internal Light glow;
        internal LineRenderer[] cracks;
        internal Transform[] stones;
        internal Vector3[] directions;
        internal bool emitted;
        internal bool completed;
    }

    private readonly System.Random random = new(812);
    private Material lineMaterial;
    private Material particleMaterial;
    private Material stoneMaterial;
    private ParticleSystem particles;

    internal void Initialize(Material stone)
    {
        stoneMaterial = stone;
        Shader shader = Resources.Load<Shader>("OpeningBurst");
        if (shader == null || !shader.isSupported)
            return;

        lineMaterial = new Material(shader);
        lineMaterial.SetFloat("_Radial", 0f);
        particleMaterial = new Material(shader);

        Transform emitter = new GameObject("Collapse Dust and Sparks").transform;
        emitter.SetParent(transform, false);
        particles = emitter.gameObject.AddComponent<ParticleSystem>();
        particles.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystem.MainModule main = particles.main;
        main.useUnscaledTime = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.playOnAwake = false;
        main.maxParticles = 400;
        main.gravityModifier = 0.12f;
        ParticleSystem.EmissionModule emission = particles.emission;
        emission.enabled = false;
        ParticleSystem.ColorOverLifetimeModule lifetime = particles.colorOverLifetime;
        lifetime.enabled = true;
        Gradient fade = new();
        fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.55f, 0.55f), new GradientAlphaKey(0f, 1f) });
        lifetime.color = fade;
        ParticleSystemRenderer renderer = emitter.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = particleMaterial;
        renderer.alignment = ParticleSystemRenderSpace.View;
        particles.Play();
    }

    internal TrapBurst CreateBurst(Vector3 ground)
    {
        var burst = new TrapBurst { ground = ground, stones = new Transform[6], directions = new Vector3[6] };
        burst.glow = new GameObject("Trap Glow").AddComponent<Light>();
        burst.glow.transform.SetParent(transform, false);
        burst.glow.transform.position = ground + Vector3.up * 0.44f;
        burst.glow.type = LightType.Point;
        burst.glow.range = 3.7f;
        burst.glow.color = new Color(0.69f, 0.26f, 1f);
        burst.glow.enabled = false;

        if (lineMaterial != null)
        {
            burst.cracks = new LineRenderer[5];
            for (int i = 0; i < burst.cracks.Length; i++)
            {
                float angle = (i + Next(-0.17f, 0.17f)) * Mathf.PI * 2f / burst.cracks.Length;
                Vector3 outward = new(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
                Vector3 tangent = Vector3.Cross(Vector3.up, outward);
                LineRenderer crack = new GameObject("Trap Fissure").AddComponent<LineRenderer>();
                crack.transform.SetParent(transform, false);
                crack.sharedMaterial = lineMaterial;
                crack.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                crack.positionCount = 4;
                Vector3 surface = ground + Vector3.up * 0.021f;
                crack.SetPosition(0, surface);
                crack.SetPosition(1, surface + outward * 0.25f + tangent * Next(-0.12f, 0.12f));
                crack.SetPosition(2, surface + outward * 0.58f + tangent * Next(-0.20f, 0.20f));
                crack.SetPosition(3, surface + outward * Next(0.78f, 1.01f));
                crack.enabled = false;
                burst.cracks[i] = crack;
            }
        }

        for (int i = 0; i < burst.stones.Length; i++)
        {
            GameObject fragment = GameObject.CreatePrimitive(PrimitiveType.Cube);
            fragment.name = "Broken Floor Fragment";
            fragment.transform.SetParent(transform, false);
            fragment.GetComponent<Collider>().enabled = false;
            if (stoneMaterial != null)
                fragment.GetComponent<Renderer>().sharedMaterial = stoneMaterial;
            fragment.transform.localScale = new Vector3(Next(0.10f, 0.22f), Next(0.06f, 0.15f), Next(0.10f, 0.25f));
            fragment.SetActive(false);
            float angle = i * Mathf.PI * 2f / burst.stones.Length + Next(-0.3f, 0.3f);
            burst.directions[i] = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * Next(0.85f, 2.1f);
            burst.stones[i] = fragment.transform;
        }
        return burst;
    }

    internal void UpdateBurst(TrapBurst burst, float timeFromDrop)
    {
        if (timeFromDrop < -0.28f || burst.completed)
            return;

        if (timeFromDrop >= 1.2f)
        {
            burst.completed = true;
            burst.glow.enabled = false;
            if (burst.cracks != null)
                foreach (LineRenderer crack in burst.cracks)
                    crack.enabled = false;
            foreach (Transform stone in burst.stones)
                stone.gameObject.SetActive(false);
            return;
        }

        float warning = Mathf.InverseLerp(-0.28f, 0f, timeFromDrop);
        float trail = 1f - Mathf.InverseLerp(0f, 0.62f, timeFromDrop);
        burst.glow.enabled = trail > 0f;
        burst.glow.intensity = timeFromDrop < 0f ? warning * 1.35f : trail * trail * 5.5f;
        if (burst.cracks != null)
        {
            float alpha = warning * (1f - Mathf.InverseLerp(0f, 0.22f, timeFromDrop));
            foreach (LineRenderer crack in burst.cracks)
            {
                crack.enabled = alpha > 0f;
                crack.startWidth = 0.035f + warning * 0.023f;
                crack.endWidth = 0.009f;
                crack.startColor = new Color(1f, 0.66f, 1f, alpha);
                crack.endColor = new Color(0.7f, 0.26f, 1f, alpha * 0.45f);
            }
        }
        if (timeFromDrop < 0f)
            return;

        if (!burst.emitted)
        {
            burst.emitted = true;
            Emit(burst.ground);
        }
        for (int i = 0; i < burst.stones.Length; i++)
        {
            Transform stone = burst.stones[i];
            bool visible = timeFromDrop < 0.77f;
            if (stone.gameObject.activeSelf != visible)
                stone.gameObject.SetActive(visible);
            if (!visible)
                continue;

            Vector3 direction = burst.directions[i];
            stone.position = burst.ground + direction * (0.25f + timeFromDrop)
                + Vector3.up * (0.13f + 2.4f * timeFromDrop - 4.7f * timeFromDrop * timeFromDrop);
            stone.rotation = Quaternion.Euler(timeFromDrop * (200f + i * 64f), i * 52f, timeFromDrop * 390f);
        }
    }

    private void Emit(Vector3 ground)
    {
        if (particles == null)
            return;

        for (int i = 0; i < 34; i++)
        {
            bool spark = i < 19;
            float angle = Next(0f, Mathf.PI * 2f);
            Vector3 side = new(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
            var particle = new ParticleSystem.EmitParams
            {
                position = ground + side * Next(0.15f, 0.7f) + Vector3.up * 0.12f,
                velocity = side * Next(0.75f, 2.65f) + Vector3.up * (spark ? Next(0.95f, 3.4f) : Next(0.2f, 1f)),
                startSize = spark ? Next(0.11f, 0.24f) : Next(0.68f, 1.45f),
                startLifetime = spark ? Next(0.34f, 0.75f) : Next(0.65f, 1.1f),
                startColor = spark ? new Color(1f, 0.58f, 0.96f, 0.95f) : new Color(0.65f, 0.46f, 0.54f, 0.42f)
            };
            particles.Emit(particle, 1);
        }
    }

    private float Next(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());

    private void OnDestroy()
    {
        if (lineMaterial != null)
            Destroy(lineMaterial);
        if (particleMaterial != null)
            Destroy(particleMaterial);
    }
}
