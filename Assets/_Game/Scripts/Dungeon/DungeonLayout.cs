using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public sealed partial class DungeonManager
{
    private const float GridSpacing = 26f;
    private const float CorridorWidth = 5.2f;
    private const float WallThickness = 0.5f;
    private const float HalfRoom = RoomSize * 0.5f;
    private static readonly Vector2Int[] GridDirections =
        { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left };
    private static readonly Vector2Int[] StartExits =
        { Vector2Int.up, Vector2Int.right, Vector2Int.left };
    private static Vector2Int? previousRandomExit;

    [SerializeField] private int layoutSeed;
    [SerializeField] private DungeonDecorPalette decorations;

    private Vector3[] roomCenters;
    private Vector3[] entrances;
    private Vector3[] exits;
    private int groundLayer;
    private int wallLayer;

    private void BuildRooms()
    {
        var random = new System.Random(layoutSeed == 0 ? Guid.NewGuid().GetHashCode() : layoutSeed);
        var choices = new List<Vector2Int>(StartExits);
        if (layoutSeed == 0 && previousRandomExit.HasValue)
            choices.Remove(previousRandomExit.Value);
        Vector2Int firstExit = choices[random.Next(choices.Count)];
        Vector2Int[] path = CreatePath(rooms.Length, firstExit, random);
        if (layoutSeed == 0 && path.Length > 1)
            previousRandomExit = firstExit;
        var occupied = new HashSet<Vector2Int>(path);
        roomCenters = new Vector3[path.Length];
        entrances = new Vector3[path.Length];
        exits = new Vector3[path.Length];
        gates = new GameObject[path.Length - 1];
        groundLayer = LayerMask.NameToLayer("Ground");
        wallLayer = LayerMask.NameToLayer("Wall");
        if (decorations == null)
            decorations = Resources.Load<DungeonDecorPalette>("DungeonDecorPalette");
        SetDungeonLighting();

        for (int i = 0; i < path.Length; i++)
        {
            roomCenters[i] = WorldDirection(path[i]) * GridSpacing;
            if (i > 0)
                entrances[i] = WorldDirection(path[i - 1] - path[i]);
            if (i + 1 < path.Length)
                exits[i] = WorldDirection(path[i + 1] - path[i]);
        }

        for (int i = 0; i < path.Length; i++)
            BuildChamber(i, path[i], occupied, random);

        Bounds extent = new(roomCenters[0], Vector3.zero);
        foreach (Vector3 center in roomCenters)
            extent.Encapsulate(center);
        DungeonDepthBackdrop.Create(transform, extent.center - Vector3.up * 4.5f,
            new Vector2(extent.size.x + 108f, extent.size.z + 108f), DungeonDepthBackdrop.DepthTint, 0.9f);
        if (party.Player.TryGetComponent(out PlayerController controller) && controller.GameplayCamera != null)
            controller.GameplayCamera.backgroundColor = DungeonDepthBackdrop.DepthTint;
    }

    private static Vector2Int[] CreatePath(int count, Vector2Int firstExit, System.Random random)
    {
        var path = new Vector2Int[count];
        var visited = new HashSet<Vector2Int>();
        var candidates = new List<Vector2Int>(4);
        int requiredTurns = Mathf.Min(3, count - 2);
        for (int attempt = 0; attempt < 40; attempt++)
        {
            visited.Clear();
            visited.Add(Vector2Int.zero);
            Vector2Int previous = Vector2Int.zero;
            int turns = 0;
            int index = 1;
            for (; index < count; index++)
            {
                candidates.Clear();
                foreach (Vector2Int direction in GridDirections)
                {
                    if ((index == 1 && direction != firstExit)
                        || visited.Contains(path[index - 1] + direction))
                        continue;
                    candidates.Add(direction);
                    if (direction != previous && index > 1)
                        candidates.Add(direction);
                }
                if (candidates.Count == 0)
                    break;

                Vector2Int step = candidates[random.Next(candidates.Count)];
                if (index > 1 && step != previous)
                    turns++;
                previous = step;
                path[index] = path[index - 1] + step;
                visited.Add(path[index]);
            }
            if (index == count && turns >= requiredTurns)
                return path;
        }

        Vector2Int turn = new(-firstExit.y, firstExit.x);
        if (random.Next(2) == 0)
            turn = -turn;
        for (int index = 1; index < count; index++)
            path[index] = path[index - 1] + (index % 2 == 1 ? firstExit : turn);
        return path;
    }

    private static Vector3 WorldDirection(Vector2Int cell) => new(cell.x, 0f, cell.y);
    private Vector3 RoomForward(int index) => index > 0 ? -entrances[index] : Vector3.forward;

    private bool HasEnteredRoom(int index, Vector3 position)
    {
        Vector3 relative = position - roomCenters[index];
        return Mathf.Abs(relative.x) < HalfRoom && Mathf.Abs(relative.z) < HalfRoom
            && Vector3.Dot(relative, entrances[index]) < HalfRoom - 1.65f;
    }

    private Vector3 PrisonWall(int index, int wallIndex)
    {
        for (int i = 0; i < GridDirections.Length; i++)
        {
            Vector3 side = WorldDirection(GridDirections[(i + index + 2) % GridDirections.Length]);
            if (side != entrances[index] && side != exits[index] && wallIndex-- == 0)
                return side;
        }
        return Vector3.back;
    }

    private void BuildChamber(int index, Vector2Int cell, HashSet<Vector2Int> occupied, System.Random random)
    {
        Vector3 center = roomCenters[index];
        Block($"Room {index + 1} Floor", center - Vector3.up * 0.25f,
            new Vector3(RoomSize, 0.5f, RoomSize), groundLayer, floorColor);
        if (showCeiling && ceilingTile != null)
            Block($"Room {index + 1} Ceiling", center + Vector3.up * (WallHeight + 0.15f),
                new Vector3(RoomSize, 0.3f, RoomSize), wallLayer, wallColor, ceiling: true);

        var branchOptions = new List<Vector3>(3);
        int prisonSlots = Mathf.Min(MaxPrisonsPerRun, (rooms[index].prison ? 1 : 0) + rooms[index].extraPrisons);
        foreach (Vector2Int direction in GridDirections)
        {
            Vector3 side = WorldDirection(direction);
            if (side != entrances[index] && side != exits[index] && !occupied.Contains(cell + direction)
                && (prisonSlots == 0 || side != PrisonWall(index, 0))
                && (prisonSlots < 3 || side != PrisonWall(index, 1)))
                branchOptions.Add(side);
        }
        Vector3 branch = !rooms[index].boss && branchOptions.Count > 0 && (index % 2 == 0 || random.NextDouble() < 0.6)
            ? branchOptions[random.Next(branchOptions.Count)] : Vector3.zero;
        foreach (Vector2Int direction in GridDirections)
        {
            Vector3 side = WorldDirection(direction);
            Vector3 threshold = center + side * HalfRoom;
            bool connects = side == entrances[index] || side == exits[index];
            if (connects || side == branch)
            {
                BuildPortal(threshold, side);
                if (side == exits[index])
                {
                    gates[index] = Block($"Gate {index + 1}", threshold + Vector3.up * (GateHeight * 0.5f),
                        AxisSize(new Vector3(DoorWidth, GateHeight, WallThickness), side), wallLayer, gateColor, gate: true);
                    if (index == 0)
                    {
                        Vector3 flank = Vector3.Cross(Vector3.up, side) * (DoorWidth * 0.5f + 0.45f);
                        AddTorch(threshold + flank - side * 0.32f + Vector3.up * 2.05f,
                            Quaternion.LookRotation(-side).eulerAngles.y);
                    }
                    BuildPassage(threshold, side, GridSpacing - RoomSize, false, random);
                }
                else if (side == branch)
                    BuildPassage(threshold, side, 4.5f + (float)random.NextDouble() * 1.5f, true, random);
                continue;
            }

            Block("Chamber Wall", threshold + Vector3.up * (WallHeight * 0.5f),
                AxisSize(new Vector3(RoomSize + WallThickness, WallHeight, WallThickness), side), wallLayer, wallColor);
            if (prisonSlots > 0 && (side == PrisonWall(index, 0) || (prisonSlots >= 3 && side == PrisonWall(index, 1))))
                continue;

            Vector3 tangent = Vector3.Cross(Vector3.up, side);
            float corner = random.Next(2) == 0 ? -4.8f : 4.8f;
            AddTorch(threshold - side * 0.32f + tangent * corner + Vector3.up * 2.05f,
                Quaternion.LookRotation(-side).eulerAngles.y);
            DecorateWall(threshold - side * 0.65f - tangent * corner, side, rooms[index].boss, random);
        }
    }

    private void BuildPortal(Vector3 threshold, Vector3 side)
    {
        Vector3 lateral = Vector3.Cross(Vector3.up, side);
        float wingWidth = (RoomSize - DoorWidth) * 0.5f + WallThickness * 0.5f;
        Vector3 offset = lateral * ((DoorWidth + wingWidth) * 0.5f);
        Vector3 halfHeight = Vector3.up * (WallHeight * 0.5f);
        Vector3 wing = AxisSize(new Vector3(wingWidth, WallHeight, WallThickness), side);
        Block("Portal Left", threshold - offset + halfHeight, wing, wallLayer, wallColor);
        Block("Portal Right", threshold + offset + halfHeight, wing, wallLayer, wallColor);
        AddGateHeader("Vaulted Lintel", threshold, DoorWidth, wallLayer, side);
        if (decorations != null)
            PlaceDecor(decorations.portal, threshold - side * 0.18f, -side, new Vector3(DoorWidth + 1.25f, WallHeight, 0.65f));
    }

    private void BuildPassage(Vector3 start, Vector3 forward, float length, bool deadEnd, System.Random random)
    {
        Vector3 center = start + forward * (length * 0.5f);
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        Vector3 walls = AxisSize(new Vector3(WallThickness, WallHeight, length + WallThickness), forward);
        Vector3 wallCenter = center + Vector3.up * (WallHeight * 0.5f);
        float edge = CorridorWidth * 0.5f;
        Block("Passage Floor", center - Vector3.up * 0.25f,
            AxisSize(new Vector3(CorridorWidth, 0.5f, length), forward), groundLayer, floorColor);
        Block("Passage Wall", wallCenter - right * edge, walls, wallLayer, wallColor);
        Block("Passage Wall", wallCenter + right * edge, walls, wallLayer, wallColor);
        if (showCeiling && ceilingTile != null)
            Block("Passage Vault", center + Vector3.up * (WallHeight + 0.15f),
                AxisSize(new Vector3(CorridorWidth, 0.3f, length), forward), wallLayer, wallColor, ceiling: true);

        AddTorch(center - right * (edge - 0.32f) + Vector3.up * 2.05f,
            Quaternion.LookRotation(right).eulerAngles.y);
        if (!deadEnd)
        {
            if (decorations != null)
            {
                PlaceDecor(decorations.column, center + right * (edge - 0.4f), -right, new Vector3(0.65f, WallHeight, 0.55f));
                PlaceDecor(decorations.rubble, center + forward * 2f + right * (edge - 0.62f), forward,
                    new Vector3(0.8f, 0.09f, 1.4f));
            }
            return;
        }

        Vector3 end = start + forward * length;
        Block("Alcove Back", end + Vector3.up * (WallHeight * 0.5f),
            AxisSize(new Vector3(CorridorWidth + WallThickness, WallHeight, WallThickness), forward), wallLayer, wallColor);
        DecorateWall(end - forward * 0.85f, forward, false, random);
    }

    private void DecorateWall(Vector3 anchor, Vector3 towardWall, bool bossRoom, System.Random random)
    {
        if (decorations == null)
            return;

        Vector3 inward = -towardWall;
        Vector3 side = Vector3.Cross(Vector3.up, inward);
        PlaceDecor(decorations.column, anchor + side * 1.25f, inward, new Vector3(0.65f, WallHeight, 0.55f));
        PlaceDecor(decorations.rubble, anchor + inward * 0.9f, inward, new Vector3(1.3f, 0.12f, 1.1f));
        if (bossRoom || random.Next(4) == 0)
        {
            PlaceDecor(decorations.banner, anchor + Vector3.up * 1.12f - inward * 0.36f, inward, new Vector3(1f, 2.15f, 0.15f));
            PlaceDecor(decorations.chest, anchor, inward, new Vector3(1.15f, 0.63f, 0.72f));
            PlaceDecor(decorations.chestLid, anchor + Vector3.up * 0.58f, inward, new Vector3(1.2f, 0.24f, 0.76f));
        }
        else if (random.Next(2) == 0)
        {
            PlaceDecor(decorations.table, anchor, inward, new Vector3(1.4f, 0.78f, 0.72f));
            PlaceDecor(decorations.chair, anchor + side * 0.88f + inward * 0.38f, -inward, new Vector3(0.5f, 0.63f, 0.52f));
            PlaceDecor(decorations.book, anchor + Vector3.up * 0.78f - side * 0.32f, inward, new Vector3(0.32f, 0.12f, 0.25f));
            PlaceDecor(random.Next(2) == 0 ? decorations.redPotion : decorations.bluePotion,
                anchor + Vector3.up * 0.78f + side * 0.32f, inward, new Vector3(0.18f, 0.28f, 0.18f));
        }
        else
        {
            PlaceDecor(decorations.shelf, anchor - side * 0.4f, inward, new Vector3(1.12f, 1.75f, 0.48f));
            PlaceDecor(decorations.barrel, anchor + side * 0.58f, inward, new Vector3(0.64f, 0.86f, 0.64f));
            PlaceDecor(random.Next(2) == 0 ? decorations.pot : decorations.cauldron,
                anchor + side * 1.12f + inward * 0.45f, inward, new Vector3(0.55f, 0.56f, 0.55f));
            PlaceDecor(random.Next(2) == 0 ? decorations.chain : decorations.chainPair,
                anchor + Vector3.up * 1.15f + side * 0.55f, inward, new Vector3(0.35f, 1.65f, 0.2f));
        }
    }

    private void PlaceDecor(GameObject prefab, Vector3 ground, Vector3 facing, Vector3 size)
    {
        if (prefab == null)
            return;

        Transform anchor = new GameObject(prefab.name + " Placement").transform;
        anchor.SetParent(transform, false);
        anchor.SetPositionAndRotation(ground, Quaternion.LookRotation(facing));
        if (!AddFittedVisual(prefab, anchor, Vector3.up * (size.y * 0.5f), size, floor: false))
            Destroy(anchor.gameObject);
    }

    private static Vector3 AxisSize(Vector3 size, Vector3 facing) =>
        Mathf.Abs(facing.x) > 0.5f ? new Vector3(size.z, size.y, size.x) : size;

    private void SetDungeonLighting()
    {
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.16f, 0.145f, 0.19f);
        foreach (Light light in FindObjectsByType<Light>(FindObjectsSortMode.None))
        {
            if (light.gameObject.scene == gameObject.scene && light.type == LightType.Directional)
                light.intensity *= 0.12f;
        }
    }
}
