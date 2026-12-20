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
    private const float WallHeight = 1f;

    [SerializeField] private GameManager game;
    [SerializeField] private PartyManager party;
    [SerializeField] private Health meleeTemplate;
    [SerializeField] private Health rangedTemplate;
    [SerializeField] private Health eliteTemplate;
    [SerializeField] private Health[] prisonTemplates;
    [SerializeField] private Material roomMaterial;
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
        new() { melee = 5, prison = true, augment = true },
        new() { melee = 4, ranged = 3, prison = true, extraPrisons = 1, augment = true },
        new() { melee = 8, ranged = 3, prison = true, augment = true },
        new() { melee = 4, elite = 1, prison = true, extraPrisons = 1, augment = true },
        new() { prison = true, augment = true },
        new() { boss = true }
    };

    private readonly HashSet<Health> enemies = new();
    private readonly List<Health> availablePrisons = new();
    private readonly HashSet<Health> activePrisons = new();
    private GameObject[] gates;
    private Transform roomActors;
    private Health boss;
    private int roomIndex;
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
                if (template != null && !availablePrisons.Contains(template))
                    availablePrisons.Add(template);
            }
        }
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
            lamp.transform.position = center + Vector3.up * 5f;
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

        int prisonCount = Mathf.Min((room.prison ? 1 : 0) + room.extraPrisons, availablePrisons.Count);
        for (int i = 0; i < prisonCount; i++)
        {
            int choice = UnityEngine.Random.Range(0, availablePrisons.Count);
            float x = (i - (prisonCount - 1) * 0.5f) * 2.5f;
            Health prison = Spawn(availablePrisons[choice], center + new Vector3(x, 1f, -2f));
            availablePrisons.RemoveAt(choice);
            activePrisons.Add(prison);
            prison.Died += OnPrisonBroken;
            prison.gameObject.SetActive(true);
        }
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
            Block("West Wall", new Vector3(-RoomSize * 0.5f, WallHeight * 0.5f, z),
                new Vector3(0.5f, WallHeight, RoomSize), wallLayer, wallColor);
            Block("East Wall", new Vector3(RoomSize * 0.5f, WallHeight * 0.5f, z),
                new Vector3(0.5f, WallHeight, RoomSize), wallLayer, wallColor);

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
            gates[index] = Block($"Gate {index + 1}", new Vector3(0f, WallHeight * 0.5f, endZ),
                new Vector3(DoorWidth, WallHeight, 0.5f), wallLayer, gateColor);
        }
    }

    private GameObject Block(string label, Vector3 position, Vector3 size, int layer, Color color)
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
        return block;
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
