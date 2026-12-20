using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class DungeonManager : MonoBehaviour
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
    [SerializeField] private Health[] prisonTemplates;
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
    [SerializeField] private Room[] rooms =
    {
        new() { melee = 2, prison = true },
        new() { melee = 5, augment = true },
        new() { melee = 4, ranged = 3, prison = true, augment = true },
        new() { melee = 8, ranged = 3, augment = true },
        new() { melee = 4, elite = 1, prison = true, augment = true },
        new() { augment = true },
        new() { boss = true }
    };

    private readonly HashSet<Health> enemies = new();
    private readonly List<Health> availablePrisons = new();
    private readonly HashSet<Health> activePrisons = new();
    private readonly List<AllyDefinition> roster = new();
    private readonly HashSet<AllyDefinition> encountered = new();
    private GameObject[] gates;
    private Transform roomActors;
    private Health boss;
    private int roomIndex;
    private int prisonsSpawned;
    private bool awaitingAugment;
    private bool cleared;

    public event Action<int> AugmentRequested;

    private void Start()
    {
        GameObject player = party.Player.gameObject;
        if (player.TryGetComponent(out PlayerCombat combat))
        {
            if (!player.TryGetComponent(out AugmentManager augments))
                augments = player.AddComponent<AugmentManager>();

            augments.Connect(this, combat.Commands);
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
        game.gameObject.AddComponent<AllyRosterCards>().Initialize(game, party, roster, encountered, roomMaterial);
        BuildRooms();
        EnterRoom(0);
    }

    private void Update()
    {
        if (game.State != GameManager.RunState.Playing)
            return;

        if (!cleared && !awaitingAugment && enemies.Count == 0 && activePrisons.Count == 0)
            ResolveRoom();

        if (cleared && roomIndex + 1 < rooms.Length
            && party.Player.position.z > roomIndex * RoomSize + RoomSize * 0.5f + 1.5f)
        {
            gates[roomIndex].SetActive(true);
            EnterRoom(roomIndex + 1);
            Vector3 position = party.Player.position;
            position.y = 1f;
            party.RegroupAt(position);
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
            gates[roomIndex].SetActive(false);
    }

    private void EnterRoom(int index)
    {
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
        enemies.Clear();
        roomActors = new GameObject($"Room {index + 1} Actors").transform;
        roomActors.SetParent(transform, false);

        Room room = rooms[index];
        Vector3 center = Vector3.forward * (index * RoomSize);
        if (roomLightIntensity > 0f)
        {
            GameObject lamp = new("Room Light");
            lamp.transform.SetParent(roomActors, false);
            lamp.transform.position = center + Vector3.up * 3.15f;
            Light light = lamp.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = RoomSize * 0.75f;
            light.color = roomLightColor;
            light.intensity = roomLightIntensity;
        }
        if (room.boss)
        {
            boss = Spawn(eliteTemplate, center + new Vector3(0f, 1.35f, 3f));
            boss.name = "Dungeon Warden";
            boss.transform.localScale = Vector3.one * 1.35f;
            boss.Initialize(Team.Enemies, bossMaxHealth);
            if (boss.TryGetComponent(out EnemyController standardEnemy))
                standardEnemy.enabled = false;
            boss.gameObject.AddComponent<BossController>().Initialize(party.PlayerHealth, roomMaterial, groundLayers);
            ActivateEnemy(boss);
        }
        else
        {
            int count = room.melee + room.ranged + room.elite;
            int rows = Mathf.Max(1, Mathf.CeilToInt(count / 5f));
            for (int slot = 0; slot < count; slot++)
            {
                Health template = slot < room.melee ? meleeTemplate
                    : slot < room.melee + room.ranged ? rangedTemplate : eliteTemplate;
                float row = rows == 1 ? 0.5f : (slot / 5) / (float)(rows - 1);
                Vector3 position = center + new Vector3((slot % 5 - 2) * 2.35f, 1f, Mathf.Lerp(1.75f, 6f, row));
                ActivateEnemy(Spawn(template, position));
            }
        }

        int prisonCount = Mathf.Min((room.prison ? 1 : 0) + room.extraPrisons,
            Mathf.Min(availablePrisons.Count, MaxPrisonsPerRun - prisonsSpawned));
        for (int i = 0; i < prisonCount; i++)
        {
            int choice = UnityEngine.Random.Range(0, availablePrisons.Count);
            float x = i == 0 ? 5.8f : i == 1 ? -5.8f : 0f;
            Health prison = SpawnCell(availablePrisons[choice], center + new Vector3(x, 0f, -4.5f));
            if (availablePrisons[choice].TryGetComponent(out Prison rescue))
                encountered.Add(rescue.Ally);
            prisonsSpawned++;
            availablePrisons.RemoveAt(choice);
            activePrisons.Add(prison);
            prison.Died += OnPrisonBroken;
            prison.gameObject.SetActive(true);
        }
    }

    private Health SpawnCell(Health template, Vector3 entrance)
    {
        const float width = 3.5f;
        const float depth = 3.8f;
        const float wallThickness = 0.4f;
        int wallLayer = LayerMask.NameToLayer("Wall");
        float side = (width + wallThickness) * 0.5f;
        var sideWall = new Vector3(wallThickness, WallHeight, depth + wallThickness);
        float wallCenter = WallHeight * 0.5f;
        Block("Cell Left Wall", entrance + new Vector3(-side, wallCenter, depth * 0.5f), sideWall, wallLayer, wallColor);
        Block("Cell Right Wall", entrance + new Vector3(side, wallCenter, depth * 0.5f), sideWall, wallLayer, wallColor);
        Block("Cell Back Wall", entrance + new Vector3(0f, wallCenter, depth),
            new Vector3(width, WallHeight, wallThickness), wallLayer, wallColor);
        AddGateHeader("Cell Lintel", entrance, width, wallLayer);

        Health bars = Spawn(template, entrance + Vector3.up * (GateHeight * 0.5f));
        bars.name = template.name + " Grate";
        bars.transform.localScale = Vector3.one;
        if (wallLayer >= 0)
            bars.gameObject.layer = wallLayer;
        Vector3 gateSize = new(width, GateHeight, 0.24f);
        if (bars.TryGetComponent(out BoxCollider blocker))
            blocker.size = gateSize;
        if (cellGrate != null && AddFittedVisual(cellGrate, bars.transform, Vector3.zero, gateSize,
                floor: false, standUpright: true) && bars.TryGetComponent(out Renderer placeholder))
            placeholder.enabled = false;

        if (bars.TryGetComponent(out Prison prison))
        {
            prison.SetReleasePosition(entrance + new Vector3(0f, 1f, -0.7f));
            AllyDefinition ally = prison.Ally;
            if (ally.visualPrefab != null)
            {
                GameObject captive = Instantiate(ally.visualPrefab, bars.transform, false);
                captive.transform.SetLocalPositionAndRotation(new Vector3(0f, -GateHeight * 0.5f, depth * 0.6f),
                    Quaternion.Euler(0f, 180f, 0f));
                foreach (Collider collider in captive.GetComponentsInChildren<Collider>())
                    collider.enabled = false;
                CharacterLocomotion.Attach(captive, party.GetIdleClip(ally.visualPrefab), party.GetIdleClip(ally.visualPrefab));
            }
        }

        return bars;
    }

    private void AddGateHeader(string label, Vector3 threshold, float width, int wallLayer)
    {
        float headerHeight = WallHeight - GateHeight;
        Block(label, threshold + Vector3.up * (GateHeight + headerHeight * 0.5f),
            new Vector3(width, headerHeight, 0.5f), wallLayer, wallColor);
    }

    private Health Spawn(Health template, Vector3 position)
    {
        Health actor = Instantiate(template, position, Quaternion.identity, roomActors);
        actor.name = template.name;
        return actor;
    }

    private void ActivateEnemy(Health enemy)
    {
        enemies.Add(enemy);
        enemy.Died += OnEnemyDied;
        enemy.gameObject.SetActive(true);
    }

    private void OnEnemyDied(Health enemy)
    {
        enemy.Died -= OnEnemyDied;
        enemies.Remove(enemy);
    }

    private void OnPrisonBroken(Health brokenPrison)
    {
        brokenPrison.Died -= OnPrisonBroken;
        activePrisons.Remove(brokenPrison);
    }

    private void BuildRooms()
    {
        gates = new GameObject[rooms.Length - 1];
        int groundLayer = LayerMask.NameToLayer("Ground");
        int wallLayer = LayerMask.NameToLayer("Wall");
        Vector3 fullWall = new(RoomSize, WallHeight, 0.5f);
        Block("Entrance Wall", new Vector3(0f, WallHeight * 0.5f, -RoomSize * 0.5f),
            fullWall, wallLayer, wallColor);
        for (int index = 0; index < rooms.Length; index++)
        {
            float z = index * RoomSize;
            Block($"Room {index + 1} Floor", new Vector3(0f, -0.25f, z),
                new Vector3(RoomSize, 0.5f, RoomSize), groundLayer, floorColor);
            if (showCeiling && ceilingTile != null)
                Block($"Room {index + 1} Ceiling", new Vector3(0f, WallHeight + 0.15f, z),
                    new Vector3(RoomSize, 0.3f, RoomSize), wallLayer, wallColor, ceiling: true);
            Block("West Wall", new Vector3(-RoomSize * 0.5f, WallHeight * 0.5f, z),
                new Vector3(0.5f, WallHeight, RoomSize), wallLayer, wallColor);
            Block("East Wall", new Vector3(RoomSize * 0.5f, WallHeight * 0.5f, z),
                new Vector3(0.5f, WallHeight, RoomSize), wallLayer, wallColor);
            AddTorch(new Vector3(-RoomSize * 0.5f + 0.25f, 1.9f, z + 2.5f), 90f);
            AddTorch(new Vector3(RoomSize * 0.5f - 0.25f, 1.9f, z - 5.6f), -90f);

            float endZ = z + RoomSize * 0.5f;
            if (index == rooms.Length - 1)
            {
                Block("Vault Wall", new Vector3(0f, WallHeight * 0.5f, endZ), fullWall, wallLayer, wallColor);
                continue;
            }

            float segmentWidth = (RoomSize - DoorWidth) * 0.5f;
            float segmentCenter = (DoorWidth + segmentWidth) * 0.5f;
            Vector3 segment = new(segmentWidth, WallHeight, 0.5f);
            Block("Bulkhead Left", new Vector3(-segmentCenter, WallHeight * 0.5f, endZ), segment, wallLayer, wallColor);
            Block("Bulkhead Right", new Vector3(segmentCenter, WallHeight * 0.5f, endZ), segment, wallLayer, wallColor);
            AddGateHeader("Door Lintel", new Vector3(0f, 0f, endZ), DoorWidth, wallLayer);
            gates[index] = Block($"Gate {index + 1}", new Vector3(0f, GateHeight * 0.5f, endZ),
                new Vector3(DoorWidth, GateHeight, 0.5f), wallLayer, gateColor, gate: true);
        }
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
            bool sideways = !tiled && !gate && size.z > size.x;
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

    private static bool AddFittedVisual(GameObject prefab, Transform parent, Vector3 center, Vector3 size,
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
        if (gates == null)
            return;

        float left = Screen.width - 218f;
        GUI.Box(new Rect(left, 16f, 202f, 67f), $"ROOM {roomIndex + 1} / {rooms.Length}");
        string status = cleared ? "EXIT OPEN" : $"HOSTILES {enemies.Count}"
            + (activePrisons.Count > 0 ? $"   RESCUE {activePrisons.Count}" : "");
        if (boss != null)
            status = $"WARDEN  {boss.CurrentHealth:0}/{boss.MaxHealth:0} HP";
        GUI.Label(new Rect(left + 14f, 44f, 188f, 26f), status);
        if (game.State == GameManager.RunState.Playing)
            GUI.Label(new Rect(left + 14f, 86f, 188f, 24f), "TAB  Companions");
        if (boss != null)
        {
            Color previous = GUI.color;
            GUI.color = new Color(0.23f, 0.12f, 0.12f);
            GUI.DrawTexture(new Rect(left + 14f, 69f, 174f, 5f), Texture2D.whiteTexture);
            GUI.color = new Color(0.98f, 0.36f, 0.27f);
            GUI.DrawTexture(new Rect(left + 14f, 69f, 174f * Mathf.Clamp01(boss.CurrentHealth / boss.MaxHealth), 5f),
                Texture2D.whiteTexture);
            GUI.color = previous;
        }
    }
}
