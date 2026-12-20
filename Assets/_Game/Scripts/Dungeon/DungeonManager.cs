using System;
using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

public sealed partial class DungeonManager : MonoBehaviour
{
    [Serializable]
    private sealed class Room
    {
        [Min(0)] public int melee;
        [Min(0)] public int ranged;
        [Min(0)] public int elite;
        public bool prison;
        [Min(0)] public int extraPrisons;
        public bool augment;
        public bool boss;
    }

    private const float RoomSize = 16f;
    private const float DoorWidth = 3.5f;
    private const float WallHeight = 3.6f;
    private const float GateHeight = 2.8f;
    private const int MaxPrisonsPerRun = 3;

    [SerializeField] private GameManager game;
    [SerializeField] private PartyManager party;
    [SerializeField] private Health meleeTemplate;
    [SerializeField] private Health rangedTemplate;
    [SerializeField] private Health eliteTemplate;
    [SerializeField, Range(0f, 1f)] private float regularEnemyCountMultiplier = 0.7f;
    [SerializeField, Min(1)] private int emptyRoomEnemyCount = 8;
    [SerializeField] private Health[] prisonTemplates;
    [SerializeField, Min(0.1f)] private float prisonInteractionRange = 2f;
    [SerializeField] private Material roomMaterial;
    [SerializeField] private GameObject floorTile;
    [SerializeField] private GameObject stoneWall;
    [SerializeField] private GameObject dungeonDoor;
    [SerializeField] private GameObject wallTorch;
    [SerializeField] private GameObject ceilingTile;
    [SerializeField] private bool showCeiling = true;
    [SerializeField] private GameObject cellGrate;
    [SerializeField] private Color floorColor = new(0.17f, 0.24f, 0.31f);
    [SerializeField] private Color wallColor = new(0.29f, 0.39f, 0.48f);
    [SerializeField] private Color gateColor = new(0.15f, 0.7f, 0.88f);
    [SerializeField, Min(0f)] private float roomLightIntensity = 0.7f;
    [SerializeField] private Color roomLightColor = new(0.7f, 0.84f, 1f);
    [SerializeField] private LayerMask groundLayers;
    [SerializeField, Min(1f)] private float bossMaxHealth = 650f;
    [SerializeField, Min(0.01f)] private float enemySizeMultiplier = 1.5f;
    [SerializeField, Min(1)] private int enemiesPerWave = 14;
    [SerializeField, Min(1)] private int maxActiveEnemies = 26;
    [SerializeField, Min(0.1f)] private float waveInterval = 3.5f;
#if UNITY_EDITOR
    [SerializeField] private bool startAtBossForRecording = true;
#endif
    [SerializeField] private Room[] rooms =
    {
        new() { melee = 20, prison = true },
        new() { melee = 32, ranged = 4, augment = true },
        new() { melee = 37, ranged = 7, prison = true, augment = true },
        new() { melee = 44, ranged = 10, augment = true },
        new() { melee = 50, ranged = 12, elite = 2, prison = true, augment = true },
        new() { augment = true },
        new() { boss = true }
    };

    private readonly HashSet<Health> enemies = new();
    private readonly List<Health> availablePrisons = new();
    private readonly HashSet<Prison> activePrisons = new();
    private Prison nearbyPrison;
    private readonly List<AllyDefinition> roster = new();
    private GameObject[] gates;
    private Transform roomActors;
    private Health boss;
    private int roomIndex;
    private int prisonsSpawned;
    private bool awaitingAugment;
    private bool cleared;
    private NavMeshSurface allyNavigation;
    private bool navigationDirty;
    private int pendingMelee;
    private int pendingRanged;
    private int pendingElite;
    private int spawnCursor;
    private float nextWaveAt;
    private int PendingEnemies => pendingMelee + pendingRanged + pendingElite;

    public event Action<int> AugmentRequested;

    private void Start()
    {
        GameObject player = party.Player.gameObject;
        if (player.TryGetComponent(out PlayerCombat combat))
        {
            if (!player.TryGetComponent(out AugmentManager augments))
                augments = player.AddComponent<AugmentManager>();

            augments.Connect(this, combat.Commands, party);
        }

        if (prisonTemplates != null)
        {
            foreach (Health template in prisonTemplates)
            {
                if (template != null && !availablePrisons.Contains(template)
                    && template.TryGetComponent(out Prison rescue))
                {
                    availablePrisons.Add(template);
                    roster.Add(rescue.Ally);
                }
            }
        }
        game.gameObject.AddComponent<AllyRosterCards>().Initialize(game, party, roster);
        BuildRooms();
        if (player.TryGetComponent(out PlayerController playerController))
        {
            OpeningCutscene cutscene = game.gameObject.AddComponent<OpeningCutscene>();
            cutscene.Initialize(playerController, party, roster, floorTile, stoneWall, wallTorch, cellGrate, roomMaterial);
            game.SetOpening(cutscene);
        }
        allyNavigation = gameObject.AddComponent<NavMeshSurface>();
        allyNavigation.collectObjects = CollectObjects.Children;
        allyNavigation.layerMask = LayerMask.GetMask("Ground", "Wall");
        allyNavigation.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
#if UNITY_EDITOR
        if (startAtBossForRecording && TryStartBossRecording(player))
            return;
#endif
        EnterRoom(0);
    }

#if UNITY_EDITOR
    private bool TryStartBossRecording(GameObject player)
    {
        int bossRoom = Array.FindIndex(rooms, room => room.boss);
        if (bossRoom < 0 || eliteTemplate == null)
            return false;

        Vector3 forward = RoomForward(bossRoom);
        Vector3 position = roomCenters[bossRoom] - forward * 4.5f + Vector3.up;
        Quaternion facing = Quaternion.LookRotation(forward);
        player.TryGetComponent(out CharacterController motor);
        bool restoreMotor = motor != null && motor.enabled;
        if (restoreMotor)
            motor.enabled = false;
        player.transform.SetPositionAndRotation(position, facing);
        if (restoreMotor)
            motor.enabled = true;

        EnterRoom(bossRoom);
        party.RegroupAt(position, facing);
        if (player.TryGetComponent(out PlayerController controller) && controller.GameplayCamera != null
            && controller.GameplayCamera.TryGetComponent(out CameraFollow cameraFollow))
            cameraFollow.SnapToTarget();
        game.StartBossRecording();
        return true;
    }
#endif

    private void LateUpdate()
    {
        if (!navigationDirty)
            return;

        navigationDirty = false;
        Physics.SyncTransforms();
        allyNavigation.BuildNavMesh();
        party.RefreshNavigation();
    }

    private void Update()
    {
        if (game.State != GameManager.RunState.Playing)
            return;

        UpdatePrisonInteraction();
        if (!cleared && !awaitingAugment)
        {
            if (PendingEnemies > 0 && enemies.Count < maxActiveEnemies && Time.time >= nextWaveAt)
                SpawnWave();
            if (PendingEnemies == 0 && enemies.Count == 0 && activePrisons.Count == 0)
                ResolveRoom();
        }

        if (cleared && roomIndex + 1 < rooms.Length && HasEnteredRoom(roomIndex + 1, party.Player.position))
        {
            gates[roomIndex].SetActive(true);
            EnterRoom(roomIndex + 1);
            Vector3 position = party.Player.position;
            position.y = 1f;
            party.RegroupAt(position, Quaternion.LookRotation(RoomForward(roomIndex)));
        }
    }

    private void UpdatePrisonInteraction()
    {
        nearbyPrison = null;
        Vector3 playerPosition = party.Player.position;
        float nearestDistance = float.PositiveInfinity;
        foreach (Prison prison in activePrisons)
        {
            float distance = (prison.transform.position - playerPosition).sqrMagnitude;
            if (distance < nearestDistance && prison.CanOpenFrom(playerPosition, prisonInteractionRange))
            {
                nearbyPrison = prison;
                nearestDistance = distance;
            }
        }

        if (nearbyPrison != null && Keyboard.current != null && Keyboard.current.fKey.wasPressedThisFrame
            && nearbyPrison.TryOpen(party))
        {
            activePrisons.Remove(nearbyPrison);
            nearbyPrison = null;
            navigationDirty = true;
        }
    }

    public void CompleteAugmentSelection()
    {
        if (!awaitingAugment)
            return;

        awaitingAugment = false;
        game.EndAugmentSelection();
        OpenExit();
    }

    private void ResolveRoom()
    {
        if (rooms[roomIndex].boss)
        {
            cleared = true;
            game.Win();
            return;
        }

        if (rooms[roomIndex].augment && AugmentRequested != null && game.BeginAugmentSelection())
        {
            awaitingAugment = true;
            AugmentRequested.Invoke(roomIndex + 1);
            return;
        }

        OpenExit();
    }

    private void OpenExit()
    {
        cleared = true;
        if (roomIndex < gates.Length)
        {
            gates[roomIndex].SetActive(false);
            navigationDirty = true;
        }
    }

    private void EnterRoom(int index)
    {
        navigationDirty = true;
        if (roomActors != null)
        {
            roomActors.gameObject.SetActive(false);
            Destroy(roomActors.gameObject);
        }

        roomIndex = index;
        cleared = false;
        awaitingAugment = false;
        boss = null;
        activePrisons.Clear();
        nearbyPrison = null;
        enemies.Clear();
        pendingMelee = pendingRanged = pendingElite = 0;
        nextWaveAt = Time.time;
        spawnCursor = 0;
        roomActors = new GameObject($"Room {index + 1} Actors").transform;
        roomActors.SetParent(transform, false);

        Room room = rooms[index];
        Vector3 center = roomCenters[index];
        Vector3 forward = RoomForward(index);
        if (roomLightIntensity > 0f)
        {
            GameObject lamp = new("Room Light");
            lamp.transform.SetParent(roomActors, false);
            lamp.transform.position = center + Vector3.up * 3.15f;
            Light light = lamp.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = RoomSize * 0.75f;
            light.color = room.boss ? new Color(1f, 0.26f, 0.16f) : roomLightColor;
            light.intensity = roomLightIntensity * 0.48f;
        }
        if (room.boss)
        {
            boss = Spawn(eliteTemplate, center + forward * 3f + Vector3.up * 1.35f);
            boss.name = "Dungeon Warden";
            boss.transform.localScale = Vector3.one * 1.35f;
            boss.Initialize(Team.Enemies, bossMaxHealth);
            if (boss.TryGetComponent(out EnemyController standardEnemy))
            {
                standardEnemy.EnlargeBossModel(2.4f);
                standardEnemy.enabled = false;
            }
            boss.gameObject.AddComponent<BossController>().Initialize(party.PlayerHealth, roomMaterial, groundLayers, standardEnemy);
            ActivateEnemy(boss);
        }
        else
        {
            pendingMelee = meleeTemplate != null ? Mathf.RoundToInt(room.melee * regularEnemyCountMultiplier) : 0;
            pendingRanged = rangedTemplate != null ? Mathf.RoundToInt(room.ranged * regularEnemyCountMultiplier) : 0;
            pendingElite = eliteTemplate != null ? room.elite : 0;
            if (PendingEnemies == 0)
            {
                if (meleeTemplate != null)
                    pendingMelee = emptyRoomEnemyCount;
                else if (rangedTemplate != null)
                    pendingRanged = emptyRoomEnemyCount;
                else if (eliteTemplate != null)
                    pendingElite = 1;
            }
        }

        int prisonCount = Mathf.Min((room.prison ? 1 : 0) + room.extraPrisons,
            Mathf.Min(availablePrisons.Count, MaxPrisonsPerRun - prisonsSpawned));
        for (int i = 0; i < prisonCount; i++)
        {
            int choice = UnityEngine.Random.Range(0, availablePrisons.Count);
            Vector3 facing = PrisonWall(index, i / 2);
            Vector3 side = Vector3.Cross(Vector3.up, facing);
            float offset = i % 2 == 0 ? -2.3f : 2.3f;
            Prison prison = SpawnCell(availablePrisons[choice], center + facing * 4f + side * offset, facing);
            prisonsSpawned++;
            availablePrisons.RemoveAt(choice);
            activePrisons.Add(prison);
            prison.gameObject.SetActive(true);
        }
    }

    private void SpawnWave()
    {
        int count = Mathf.Min(PendingEnemies, Mathf.Min(enemiesPerWave, maxActiveEnemies - enemies.Count));
        int spawned = 0;
        for (int i = 0; i < count && TryFindSpawnPoint(out Vector3 position); i++)
        {
            int roll = UnityEngine.Random.Range(0, PendingEnemies);
            Health template;
            if (roll < pendingMelee)
            {
                pendingMelee--;
                template = meleeTemplate;
            }
            else if (roll < pendingMelee + pendingRanged)
            {
                pendingRanged--;
                template = rangedTemplate;
            }
            else
            {
                pendingElite--;
                template = eliteTemplate;
            }
            ActivateEnemy(Spawn(template, position));
            spawned++;
        }
        nextWaveAt = Time.time + (spawned == count ? waveInterval : 0.5f);
    }

    private bool TryFindSpawnPoint(out Vector3 position)
    {
        const int columns = 7;
        const int rows = 4;
        const int slots = columns * rows;
        int wallLayer = LayerMask.GetMask("Wall");
        Vector3 center = roomCenters[roomIndex];
        Vector3 forward = RoomForward(roomIndex);
        Vector3 side = Vector3.Cross(Vector3.up, forward);
        for (int i = 0; i < slots; i++)
        {
            int slot = spawnCursor++ % slots;
            int row = slot / columns;
            float x = (slot % columns - 3) * 1.85f + (row % 2 == 0 ? 0f : 0.35f);
            position = center + side * x + Vector3.up + forward * (6.45f - row * 1.55f);
            if (Physics.CheckSphere(position, Mathf.Max(0.65f, 0.55f * enemySizeMultiplier), wallLayer,
                    QueryTriggerInteraction.Ignore))
                continue;

            bool occupied = false;
            foreach (Health actor in Health.ActiveTargets)
            {
                Vector3 separation = actor.transform.position - position;
                separation.y = 0f;
                float clearance = actor == party.PlayerHealth ? 2.5f
                    : actor.Team == Team.Enemies ? Mathf.Max(1.35f, enemySizeMultiplier) : 1.35f;
                if (actor.IsAlive && separation.sqrMagnitude < clearance * clearance)
                {
                    occupied = true;
                    break;
                }
            }
            if (!occupied)
                return true;
        }
        position = default;
        return false;
    }

    private Prison SpawnCell(Health template, Vector3 entrance, Vector3 facing)
    {
        const float width = 3.5f;
        const float depth = 3.8f;
        const float wallThickness = 0.4f;
        int wallLayer = LayerMask.NameToLayer("Wall");
        float side = (width + wallThickness) * 0.5f;
        var sideWall = new Vector3(wallThickness, WallHeight, depth + wallThickness);
        Vector3 lateral = Vector3.Cross(Vector3.up, facing);
        Vector3 wallCenter = Vector3.up * (WallHeight * 0.5f);
        Vector3 sideCenter = entrance + facing * (depth * 0.5f) + wallCenter;
        Block("Cell Left Wall", sideCenter - lateral * side, AxisSize(sideWall, facing), wallLayer, wallColor);
        Block("Cell Right Wall", sideCenter + lateral * side, AxisSize(sideWall, facing), wallLayer, wallColor);
        Block("Cell Back Wall", entrance + facing * depth + wallCenter,
            AxisSize(new Vector3(width, WallHeight, wallThickness), facing), wallLayer, wallColor);
        AddGateHeader("Cell Lintel", entrance, width, wallLayer, facing);
        AddTorch(entrance + lateral * (side + 0.18f) + Vector3.up * 2.15f - facing * 0.25f,
            Quaternion.LookRotation(-facing).eulerAngles.y);

        Health bars = Spawn(template, entrance + Vector3.up * (GateHeight * 0.5f));
        bars.name = template.name + " Grate";
        bars.transform.localScale = Vector3.one;
        bars.transform.rotation = Quaternion.LookRotation(facing);
        if (wallLayer >= 0)
            bars.gameObject.layer = wallLayer;
        Vector3 gateSize = new(width, GateHeight, 0.24f);
        if (bars.TryGetComponent(out BoxCollider blocker))
            blocker.size = gateSize;
        if (cellGrate != null && AddFittedVisual(cellGrate, bars.transform, Vector3.zero, gateSize,
                floor: false, standUpright: true) && bars.TryGetComponent(out Renderer placeholder))
            placeholder.enabled = false;

        Prison prison = bars.GetComponent<Prison>();
        AllyDefinition ally = template.GetComponent<Prison>().Ally;
        Transform captiveVisual = null;
        if (ally.visualPrefab != null)
        {
            GameObject captive = Instantiate(ally.visualPrefab, bars.transform, false);
            captiveVisual = captive.transform;
            captiveVisual.SetLocalPositionAndRotation(new Vector3(0f, -GateHeight * 0.5f, depth * 0.6f),
                Quaternion.Euler(0f, 180f, 0f));
            foreach (Collider collider in captive.GetComponentsInChildren<Collider>())
                collider.enabled = false;
            CharacterLocomotion.Attach(captive, party.GetIdleClip(ally.visualPrefab), party.GetIdleClip(ally.visualPrefab));
        }
        prison.ConfigureCaptive(ally, entrance + Vector3.up - facing * 0.7f, captiveVisual, width);

        return prison;
    }

    private void AddGateHeader(string label, Vector3 threshold, float width, int wallLayer, Vector3 facing)
    {
        float headerHeight = WallHeight - GateHeight;
        Block(label, threshold + Vector3.up * (GateHeight + headerHeight * 0.5f),
            AxisSize(new Vector3(width, headerHeight, 0.5f), facing), wallLayer, wallColor);
    }

    private Health Spawn(Health template, Vector3 position)
    {
        Health actor = Instantiate(template, position, Quaternion.identity, roomActors);
        actor.name = template.name;
        return actor;
    }

    private void ActivateEnemy(Health enemy)
    {
        if (enemy.TryGetComponent(out CharacterController motor))
        {
            float groundOffset = (motor.height * 0.5f - motor.center.y) * Mathf.Abs(enemy.transform.lossyScale.y);
            enemy.transform.position += Vector3.up * (groundOffset * (enemySizeMultiplier - 1f));
        }
        enemy.transform.localScale *= enemySizeMultiplier;
        enemies.Add(enemy);
        enemy.Died += OnEnemyDied;
        enemy.gameObject.SetActive(true);
    }

    private void OnEnemyDied(Health enemy)
    {
        enemy.Died -= OnEnemyDied;
        enemies.Remove(enemy);
        if (enemy != boss)
            Destroy(enemy.gameObject, 1f);
        if (enemies.Count == 0)
            nextWaveAt = Mathf.Min(nextWaveAt, Time.time + 0.5f);
    }

    private GameObject Block(string label, Vector3 position, Vector3 size, int layer, Color color,
        bool gate = false, bool ceiling = false)
    {
        GameObject block = GameObject.CreatePrimitive(PrimitiveType.Cube);
        block.name = label;
        block.transform.SetParent(transform, false);
        block.transform.position = position;
        block.transform.localScale = size;
        if (layer >= 0)
            block.layer = layer;
        Renderer body = block.GetComponent<Renderer>();
        if (roomMaterial != null)
            body.sharedMaterial = roomMaterial;
        MaterialPropertyBlock properties = new();
        properties.SetColor("_BaseColor", color);
        properties.SetColor("_Color", color);
        body.SetPropertyBlock(properties);
        bool floor = layer == LayerMask.NameToLayer("Ground");
        bool tiled = floor || ceiling;
        GameObject prefab = ceiling ? ceilingTile : gate ? dungeonDoor : floor ? floorTile : stoneWall;
        if (prefab != null)
        {
            var visuals = new GameObject(label + " Visuals").transform;
            visuals.SetParent(transform, false);
            visuals.position = position;
            bool sideways = !tiled && size.z > size.x;
            if (sideways)
            {
                visuals.rotation = Quaternion.Euler(0f, 90f, 0f);
                size = new Vector3(size.z, size.y, size.x);
            }

            int columns = gate ? 1 : Mathf.CeilToInt(size.x / (tiled ? 4f : 2f));
            int rows = tiled ? Mathf.CeilToInt(size.z / 4f) : 1;
            Vector3 tileSize = new(size.x / columns, size.y, size.z / rows);
            bool hasVisuals = false;
            for (int row = 0; row < rows; row++)
            for (int column = 0; column < columns; column++)
            {
                Vector3 center = new((column - (columns - 1) * 0.5f) * tileSize.x,
                    0f, (row - (rows - 1) * 0.5f) * tileSize.z);
                hasVisuals |= AddFittedVisual(prefab, visuals, center, tileSize, floor);
            }

            if (hasVisuals)
            {
                visuals.SetParent(block.transform, true);
                body.enabled = false;
            }
        }
        return block;
    }

    internal static bool AddFittedVisual(GameObject prefab, Transform parent, Vector3 center, Vector3 size,
        bool floor, bool standUpright = false)
    {
        var pivot = new GameObject(prefab.name).transform;
        pivot.SetParent(parent, false);
        GameObject model = Instantiate(prefab, pivot, false);
        foreach (Collider collider in model.GetComponentsInChildren<Collider>())
            collider.enabled = false;

        Renderer[] renderers = model.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
        {
            Destroy(pivot.gameObject);
            return false;
        }

        // Measure before rotating or scaling so the same wall tile fits either axis.
        pivot.SetParent(null, false);
        Bounds bounds = GetVisualBounds(renderers);
        if (standUpright && bounds.size.y < bounds.size.z)
        {
            model.transform.localRotation = Quaternion.Euler(90f, 0f, 0f) * model.transform.localRotation;
            bounds = GetVisualBounds(renderers);
        }
        model.transform.localPosition -= bounds.center;
        pivot.SetParent(parent, false);
        pivot.localScale = new Vector3(size.x / Mathf.Max(0.01f, bounds.size.x),
            size.y / Mathf.Max(0.01f, bounds.size.y), size.z / Mathf.Max(0.01f, bounds.size.z));
        if (floor)
            center.y += (size.y - bounds.size.y * pivot.localScale.y) * 0.5f;
        pivot.localPosition = center;
        return true;
    }

    private static Bounds GetVisualBounds(Renderer[] renderers)
    {
        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
            bounds.Encapsulate(renderers[i].bounds);
        return bounds;
    }

    private void AddTorch(Vector3 position, float yaw)
    {
        if (wallTorch == null)
            return;

        GameObject torch = Instantiate(wallTorch, position, Quaternion.Euler(0f, yaw, 0f), transform);
        foreach (Collider collider in torch.GetComponentsInChildren<Collider>())
            collider.enabled = false;
        foreach (Light lamp in torch.GetComponentsInChildren<Light>())
        {
            lamp.color = new Color(1f, 0.48f, 0.21f);
            lamp.range = 5f;
            lamp.intensity = 2.3f;
        }
    }

    private void OnGUI()
    {
        if (gates == null || GameManager.HidesGameplayHud)
            return;

        if (game.State == GameManager.RunState.Playing && nearbyPrison != null)
            GUI.Box(new Rect((Screen.width - 200f) * 0.5f, Screen.height * 0.72f, 200f, 34f), "F   Open Cage");

        if (boss != null)
        {
            float left = Screen.width - 204f;
            Color previous = GUI.color;
            GUI.color = new Color(0.23f, 0.12f, 0.12f);
            GUI.DrawTexture(new Rect(left, 16f, 174f, 5f), Texture2D.whiteTexture);
            GUI.color = new Color(0.98f, 0.36f, 0.27f);
            GUI.DrawTexture(new Rect(left, 16f, 174f * Mathf.Clamp01(boss.CurrentHealth / boss.MaxHealth), 5f),
                Texture2D.whiteTexture);
            GUI.color = previous;
        }
    }
}
