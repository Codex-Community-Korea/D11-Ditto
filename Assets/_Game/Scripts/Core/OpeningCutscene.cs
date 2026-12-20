using System.Collections.Generic;
using UnityEngine;

public sealed class OpeningCutscene : MonoBehaviour
{
    private const int Columns = 6;
    private const int Rows = 6;
    private const float TileSize = 2.2f;
    private const float FirstDrop = 1.05f;
    private const float DropSpacing = 0.35f;
    private const float DropDuration = 0.48f;
    private const float TurnStart = 4.13f;
    private const float FadeStart = 5.48f;
    private const float FadeDuration = 0.35f;
    private static readonly Vector3 StageOrigin = new(0f, 0f, -170f);
    private static readonly Quaternion FrontFacing = Quaternion.Euler(0f, 180f, 0f);
    private static readonly Color PitTint = new(0.16f, 0.10f, 0.23f);

    private sealed class Trap
    {
        public Transform actor;
        public Transform tile;
        public Vector3 ground;
        public OpeningTrapEffects.TrapBurst effects;
        public Transform titleCage;
        public Vector3 titleAnchor;
    }

    private readonly List<Trap> traps = new(8);
    private PlayerController player;
    private PartyManager party;
    private IReadOnlyList<AllyDefinition> roster;
    private GameObject floorPrefab;
    private GameObject wallPrefab;
    private GameObject torchPrefab;
    private GameObject cagePrefab;
    private Material stoneMaterial;
    private Transform stage;
    private OpeningTrapEffects trapEffects;
    private Transform lead;
    private Camera view;
    private CameraFollow follow;
    private bool restoreFollow;
    private bool previousOrthographic;
    private float previousFov;
    private Color previousBackgroundColor;
    private Vector3 previousCameraPosition;
    private Quaternion previousCameraRotation;
    private float startedAt;
    private float fade;

    public bool IsPrepared => stage != null;

    internal void Initialize(PlayerController controller, PartyManager squad, IReadOnlyList<AllyDefinition> allies,
        GameObject floor, GameObject wall, GameObject torch, GameObject cage, Material material)
    {
        player = controller;
        party = squad;
        roster = allies;
        floorPrefab = floor;
        wallPrefab = wall;
        torchPrefab = torch;
        cagePrefab = cage;
        stoneMaterial = material;
    }

    internal void Prepare()
    {
        view = player.GameplayCamera;
        if (view == null)
            return;

        stage = new GameObject("Opening Cutscene Stage").transform;
        stage.position = StageOrigin;
        lead = player.CreateOpeningVisual(stage);
        if (lead == null)
        {
            Destroy(stage.gameObject);
            stage = null;
            return;
        }
        lead.SetLocalPositionAndRotation(new Vector3(0f, 0f, -2.35f), FrontFacing);

        BuildRoom();
        trapEffects = stage.gameObject.AddComponent<OpeningTrapEffects>();
        trapEffects.Initialize(stoneMaterial);
        for (int i = 0; i < Mathf.Min(roster.Count, 8); i++)
        {
            AllyDefinition ally = roster[i];
            if (ally.visualPrefab == null)
                continue;

            int row = 2 + i / 4;
            int column = 1 + i % 4;
            Vector3 ground = TileCenter(row, column);
            Transform actor = CreateActor(ally.visualPrefab, party.GetIdleClip(ally.visualPrefab),
                ally.rightHand, ally.leftHand, stage);
            Transform titleCage = BuildTitleCage(i);
            actor.SetParent(titleCage, false);
            actor.SetLocalPositionAndRotation(Vector3.zero, FrontFacing);
            traps.Add(new Trap
            {
                actor = actor,
                tile = AddFloorTile(ground),
                ground = ground,
                effects = trapEffects.CreateBurst(StageOrigin + ground),
                titleCage = titleCage,
                titleAnchor = titleCage.localPosition
            });
        }

        if (traps.Count == 0)
        {
            ClearStage();
            return;
        }

        previousCameraPosition = view.transform.position;
        previousCameraRotation = view.transform.rotation;
        previousOrthographic = view.orthographic;
        previousFov = view.fieldOfView;
        previousBackgroundColor = view.backgroundColor;
        restoreFollow = view.TryGetComponent(out follow) && follow.enabled;
        if (restoreFollow)
            follow.enabled = false;
        view.orthographic = false;
        view.backgroundColor = PitTint;
        UpdateTitleTableau(0f);
    }

    internal void UpdateTitleTableau(float elapsed)
    {
        for (int i = 0; i < traps.Count; i++)
        {
            Trap trap = traps[i];
            float phase = elapsed * 1.45f + i * 1.13f;
            float inward = trap.titleAnchor.x < 0f ? -10f : 10f;
            trap.titleCage.SetLocalPositionAndRotation(
                trap.titleAnchor + Vector3.up * (Mathf.Sin(phase) * 0.20f),
                Quaternion.Euler(Mathf.Sin(phase * 0.7f) * 4f, inward + Mathf.Sin(phase) * 6f, Mathf.Cos(phase) * 4f));
        }
        view.fieldOfView = Mathf.Clamp(44f * Mathf.Max(1f, 1.48f / view.aspect), 44f, 75f);
        view.transform.position = StageOrigin + new Vector3(Mathf.Sin(elapsed * 0.28f) * 0.23f, 3.1f, -12.4f);
        view.transform.LookAt(StageOrigin + new Vector3(0f, 2.28f, 0.55f));
    }

    internal void Begin()
    {
        foreach (Trap trap in traps)
        {
            trap.actor.SetParent(stage, false);
            trap.actor.SetLocalPositionAndRotation(trap.ground, FrontFacing);
            trap.titleCage.gameObject.SetActive(false);
            Destroy(trap.titleCage.gameObject);
        }
        startedAt = Time.unscaledTime;
        UpdateCamera(0f, 0f);
        fade = 1f;
    }

    internal bool Advance()
    {
        float elapsed = Time.unscaledTime - startedAt;
        if (elapsed >= FadeStart + FadeDuration)
        {
            if (stage != null)
                ClearStage();
            fade = 1f - Mathf.Clamp01((elapsed - FadeStart - FadeDuration) / FadeDuration);
            return fade > 0f;
        }

        fade = elapsed < FadeDuration
            ? 1f - Mathf.SmoothStep(0f, 1f, elapsed / FadeDuration)
            : Mathf.SmoothStep(0f, 1f, (elapsed - FadeStart) / FadeDuration);
        float shake = 0f;
        for (int i = 0; i < traps.Count; i++)
        {
            Trap trap = traps[i];
            float fall = elapsed - FirstDrop - i * DropSpacing;
            trapEffects.UpdateBurst(trap.effects, fall);
            if (fall < -0.14f || !trap.actor.gameObject.activeSelf)
                continue;

            if (fall >= DropDuration)
            {
                trap.actor.gameObject.SetActive(false);
                trap.tile.gameObject.SetActive(false);
                continue;
            }

            float progress = Mathf.Clamp01(fall / DropDuration);
            float fallDepth = progress * progress;
            float tremor = fall < 0f ? Mathf.Sin(fall * 135f) * 0.026f : 0f;
            trap.tile.localPosition = trap.ground - Vector3.up * (5f * fallDepth) + Vector3.right * tremor;
            float direction = i % 2 == 0 ? -1f : 1f;
            trap.tile.localRotation = Quaternion.Euler(45f * progress, 0f, direction * 26f * progress);
            trap.actor.localPosition = trap.ground - Vector3.up * (4.1f * fallDepth);
            trap.actor.localRotation = FrontFacing * Quaternion.Euler(-48f * progress, 0f, direction * 24f * progress);
            if (fall >= 0f && fall < 0.22f)
                shake += Mathf.Sin(fall * 61f) * (1f - fall / 0.22f) * 0.15f;
        }

        float turn = Mathf.SmoothStep(0f, 1f, (elapsed - TurnStart) / 0.63f);
        lead.localRotation = Quaternion.Euler(0f, 180f - 180f * turn, 0f);
        UpdateCamera(elapsed, shake);
        return true;
    }

    private Transform BuildTitleCage(int index)
    {
        int column = index % 4;
        bool upper = index >= 4;
        float side = column < 2 ? -1f : 1f;
        bool outer = column == 0 || column == 3;
        float x = side * (outer ? 4.48f : 2.18f);
        Transform cage = new GameObject("Floating Title Cage").transform;
        cage.SetParent(stage, false);
        cage.localPosition = new Vector3(x, (upper ? 2.72f : 0.48f) + (outer ? 0.12f : 0f),
            upper ? 2.65f : (outer ? 0.15f : 0.76f));
        const float halfWidth = 0.96f;
        const float height = 2.42f;

        for (int face = 0; face < 4; face++)
        {
            Transform panel = new GameObject("Cage Grate").transform;
            panel.SetParent(cage, false);
            Quaternion rotation = Quaternion.Euler(0f, face * 90f, 0f);
            panel.SetLocalPositionAndRotation(rotation * Vector3.forward * halfWidth, rotation);
            Vector3 panelSize = new(halfWidth * 2f, height, 0.16f);
            if (cagePrefab != null && DungeonManager.AddFittedVisual(cagePrefab, panel,
                    Vector3.up * (height * 0.5f), panelSize, floor: false, standUpright: true))
                continue;

            for (int bar = -2; bar <= 2; bar++)
                AddStone(null, new Vector3(bar * 0.39f, height * 0.5f, 0f),
                    new Vector3(0.07f, height, 0.07f), Quaternion.identity, panel);
        }
        Vector3 cap = new(2.04f, 0.13f, 2.04f);
        AddStone(floorPrefab, Vector3.down * 0.065f, cap, Quaternion.identity, cage);
        AddStone(floorPrefab, Vector3.up * (height + 0.065f), cap, Quaternion.identity, cage);
        return cage;
    }

    private void UpdateCamera(float elapsed, float shake)
    {
        float push = Mathf.SmoothStep(0f, 1f, elapsed / 3.8f);
        float drift = Mathf.SmoothStep(0f, 1f, (elapsed - 3.65f) / 1.7f);
        Vector3 front = Vector3.Lerp(new Vector3(-1.15f, 5.35f, -10.1f), new Vector3(-0.35f, 5f, -8.85f), push);
        Vector3 position = Vector3.Lerp(front, new Vector3(5.2f, 4.35f, -6.65f), drift);
        view.fieldOfView = Mathf.Clamp(54f * Mathf.Max(1f, 1.5f / view.aspect) - drift * 3f, 51f, 78f);
        view.transform.position = StageOrigin + position + new Vector3(shake * 0.38f, shake, 0f);
        view.transform.LookAt(StageOrigin + Vector3.Lerp(new Vector3(0f, 0.85f, 0.68f),
            new Vector3(0f, 0.55f, -0.15f), drift));
    }

    internal void DrawFade()
    {
        if (fade <= 0f || Event.current.type != EventType.Repaint)
            return;

        Color color = GUI.color;
        GUI.color = new Color(1f, 1f, 1f, fade);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.blackTexture);
        GUI.color = color;
    }

    private void BuildRoom()
    {
        for (int row = 0; row < Rows; row++)
        for (int column = 0; column < Columns; column++)
        {
            int trapIndex = (row - 2) * 4 + column - 1;
            bool hasTrap = (row == 2 || row == 3) && column >= 1 && column <= 4
                && trapIndex < roster.Count && roster[trapIndex].visualPrefab != null;
            if (!hasTrap)
                AddFloorTile(TileCenter(row, column));
        }

        for (int i = 0; i < Columns; i++)
        {
            float x = TileCenter(Rows - 1, i).x;
            AddStone(wallPrefab, new Vector3(x, 1.7f, 7.7f), new Vector3(TileSize, 3.4f, 0.55f), Quaternion.identity);
            float z = TileCenter(i, 0).z;
            AddStone(wallPrefab, new Vector3(-6.6f, 1.7f, z), new Vector3(TileSize, 3.4f, 0.55f), Quaternion.Euler(0f, 90f, 0f));
            AddStone(wallPrefab, new Vector3(6.6f, 1.7f, z), new Vector3(TileSize, 3.4f, 0.55f), Quaternion.Euler(0f, -90f, 0f));
        }

        DungeonDepthBackdrop.Create(stage, StageOrigin + new Vector3(0f, -4.8f, 1.1f),
            new Vector2(37f, 37f), PitTint, 1.5f);
        for (int i = 0; i < Columns; i++)
        {
            float x = TileCenter(Rows - 1, i).x;
            float z = TileCenter(i, 0).z;
            AddStone(wallPrefab, new Vector3(x, -2.45f, 7.7f), new Vector3(TileSize, 4.7f, 0.55f), Quaternion.identity);
            AddStone(wallPrefab, new Vector3(-6.6f, -2.45f, z), new Vector3(TileSize, 4.7f, 0.55f), Quaternion.Euler(0f, 90f, 0f));
            AddStone(wallPrefab, new Vector3(6.6f, -2.45f, z), new Vector3(TileSize, 4.7f, 0.55f), Quaternion.Euler(0f, -90f, 0f));
        }

        AddTorch(new Vector3(-6.05f, 2.25f, 0f), 90f);
        AddTorch(new Vector3(6.05f, 2.25f, 2.2f), -90f);
        AddTorch(new Vector3(-3.3f, 2.35f, 7.3f), 180f);
        AddTorch(new Vector3(3.3f, 2.35f, 7.3f), 180f);
        AddLight("Warm key light", new Vector3(-2.5f, 4.6f, -3.4f), new Color(1f, 0.67f, 0.44f), 2.7f, 12f);
        AddLight("Back light", new Vector3(2f, 3.8f, 5f), new Color(0.63f, 0.37f, 1f), 1.6f, 10f);
    }

    private static Vector3 TileCenter(int row, int column) =>
        new((column - (Columns - 1) * 0.5f) * TileSize, 0f, (row - 2) * TileSize);

    private Transform AddFloorTile(Vector3 ground)
    {
        Transform tile = new GameObject("Trapdoor Tile").transform;
        tile.SetParent(stage, false);
        tile.localPosition = ground;
        AddStone(floorPrefab, new Vector3(0f, -0.2f, 0f), new Vector3(TileSize, 0.4f, TileSize),
            Quaternion.identity, tile);
        return tile;
    }

    private Transform AddStone(GameObject prefab, Vector3 position, Vector3 size, Quaternion rotation, Transform parent = null)
    {
        Transform holder = new GameObject("Cutscene Stone").transform;
        holder.SetParent(parent != null ? parent : stage, false);
        holder.SetLocalPositionAndRotation(position, rotation);
        if (prefab != null && DungeonManager.AddFittedVisual(prefab, holder, Vector3.zero, size, floor: false))
            return holder;

        GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube.transform.SetParent(holder, false);
        cube.transform.localScale = size;
        cube.GetComponent<Collider>().enabled = false;
        if (stoneMaterial != null)
            cube.GetComponent<Renderer>().sharedMaterial = stoneMaterial;
        return holder;
    }

    private void AddTorch(Vector3 position, float yaw)
    {
        if (torchPrefab == null)
            return;

        GameObject torch = Instantiate(torchPrefab, stage);
        torch.transform.SetLocalPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
        foreach (Collider collider in torch.GetComponentsInChildren<Collider>(true))
            collider.enabled = false;
        foreach (ParticleSystem particles in torch.GetComponentsInChildren<ParticleSystem>(true))
        {
            ParticleSystem.MainModule settings = particles.main;
            settings.useUnscaledTime = true;
        }
    }

    private void AddLight(string lightName, Vector3 position, Color color, float intensity, float range)
    {
        Light light = new GameObject(lightName).AddComponent<Light>();
        light.transform.SetParent(stage, false);
        light.transform.localPosition = position;
        light.type = LightType.Point;
        light.color = color;
        light.intensity = intensity;
        light.range = range;
    }

    internal static Transform CreateActor(GameObject prefab, AnimationClip idle, GameObject rightHand,
        GameObject leftHand, Transform parent)
    {
        if (prefab == null)
            return null;

        Transform actor = new GameObject(prefab.name + " Cutscene Actor").transform;
        actor.SetParent(parent, false);
        GameObject model = Instantiate(prefab, actor, false);
        foreach (Collider collider in model.GetComponentsInChildren<Collider>(true))
            collider.enabled = false;
        foreach (Animator animator in model.GetComponentsInChildren<Animator>(true))
            animator.enabled = false;
        if (idle != null)
            idle.SampleAnimation(model, 0.15f);
        model.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        CharacterEquipment.Attach(model, rightHand, leftHand);
        return actor;
    }

    private void ClearStage()
    {
        if (stage == null)
            return;

        stage.gameObject.SetActive(false);
        Destroy(stage.gameObject);
        stage = null;
        traps.Clear();
        if (view == null || previousFov <= 0f)
            return;

        view.orthographic = previousOrthographic;
        view.fieldOfView = previousFov;
        view.backgroundColor = previousBackgroundColor;
        view.transform.SetPositionAndRotation(previousCameraPosition, previousCameraRotation);
        if (restoreFollow && follow != null)
            follow.enabled = true;
    }

    private void OnDisable() => ClearStage();
}
