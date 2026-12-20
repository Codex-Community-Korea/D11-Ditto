using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(PlayerCombat))]
public sealed class AugmentManager : MonoBehaviour
{
    private enum Augment { ExtraShot, ExtremePower, Comradeship, SwiftSquad, AllOut, Commander }

    private static readonly string[] Cards =
    {
        "PLAYER\nExtra Shot\nTwo extra shots at ±12°, each dealing half damage",
        "PLAYER\nExtreme Power\nPlayer and borrowed skill damage +20%",
        "ALLY\nComradeship\nAlly basic attack damage +25%",
        "ALLY\nSwift Squad\nAlly basic attack frequency +25%",
        "COMMAND\nAll-Out Assault\nCharge deals 25 damage in a 4 m radius",
        "COMMAND\nBattlefield Commander\nAlly basic attack frequency +30% for 3 s after a command"
    };

    [SerializeField] private DungeonManager dungeon;
    [SerializeField] private CommandController commands;
    [SerializeField] private Material effectMaterial;
    [SerializeField, Min(0f)] private float extraShotAngle = 12f;
    [SerializeField, Min(0f)] private float extraShotDamageMultiplier = 0.5f;
    [SerializeField, Min(0f)] private float playerDamageBonus = 0.2f;
    [SerializeField, Min(0f)] private float allyDamageBonus = 0.25f;
    [SerializeField, Min(0f)] private float allyFrequencyBonus = 0.25f;
    [SerializeField, Min(0f)] private float chargeDamage = 25f;
    [SerializeField, Min(0f)] private float chargeRadius = 4f;
    [SerializeField, Min(0f)] private float commandFrequencyBonus = 0.3f;
    [SerializeField, Min(0f)] private float commandBonusDuration = 3f;

    private readonly List<Augment> remaining = new()
    {
        Augment.ExtraShot, Augment.ExtremePower, Augment.Comradeship,
        Augment.SwiftSquad, Augment.AllOut, Augment.Commander
    };
    private readonly List<Augment> offered = new(3);
    private readonly HashSet<Augment> acquired = new();
    private PlayerCombat combat;
    private float commandBonusUntil;
    private int rewardRoom;

    public bool HasExtraShot => isActiveAndEnabled && acquired.Contains(Augment.ExtraShot);
    public float ExtraShotAngle => extraShotAngle;
    public float ExtraShotDamageMultiplier => extraShotDamageMultiplier;
    public float PlayerDamageMultiplier => 1f + Bonus(Augment.ExtremePower, playerDamageBonus);
    public float AllyDamageMultiplier => 1f + Bonus(Augment.Comradeship, allyDamageBonus);
    public float AllyAttackFrequency => 1f + Bonus(Augment.SwiftSquad, allyFrequencyBonus)
        + (Time.time < commandBonusUntil ? Bonus(Augment.Commander, commandFrequencyBonus) : 0f);

    private void Awake()
    {
        combat = GetComponent<PlayerCombat>();
        combat.SetAugments(this);
    }

    internal void Connect(DungeonManager owner, CommandController playerCommands)
    {
        if (dungeon != null)
            dungeon.AugmentRequested -= OfferReward;
        if (commands != null)
            commands.CommandSucceeded -= OnCommandSucceeded;

        dungeon = owner;
        if (commands == null)
            commands = playerCommands;

        if (isActiveAndEnabled)
            Subscribe();
    }

    private void OnEnable()
    {
        Subscribe();
    }

    private void Subscribe()
    {
        if (dungeon != null)
            dungeon.AugmentRequested += OfferReward;
        if (commands != null)
            commands.CommandSucceeded += OnCommandSucceeded;
    }

    private void OnDisable()
    {
        if (dungeon != null)
        {
            dungeon.AugmentRequested -= OfferReward;
            if (offered.Count > 0)
                dungeon.CompleteAugmentSelection();
        }

        if (commands != null)
            commands.CommandSucceeded -= OnCommandSucceeded;

        offered.Clear();
    }

    private float Bonus(Augment augment, float value)
    {
        return isActiveAndEnabled && acquired.Contains(augment) ? value : 0f;
    }

    private void OfferReward(int room)
    {
        if (remaining.Count == 0)
        {
            dungeon.CompleteAugmentSelection();
            return;
        }

        rewardRoom = room;
        offered.Clear();
        List<Augment> pool = new(remaining);
        while (offered.Count < 3 && pool.Count > 0)
        {
            int index = Random.Range(0, pool.Count);
            offered.Add(pool[index]);
            pool.RemoveAt(index);
        }
    }

    private void OnCommandSucceeded(SquadCommand command, Vector3 location)
    {
        if (acquired.Contains(Augment.Commander))
            commandBonusUntil = Time.time + commandBonusDuration;

        if (command == SquadCommand.Charge && acquired.Contains(Augment.AllOut))
        {
            combat.ApplyAreaDamage(location, chargeRadius, chargeDamage, false);
            AreaIndicator.Show(location, chargeRadius, 0.3f, effectMaterial, new Color(1f, 0.58f, 0.27f));
        }
    }

    private void OnGUI()
    {
        if (offered.Count == 0)
            return;

        float width = Mathf.Min(460f, Screen.width - 24f);
        float height = 42f + offered.Count * 69f;
        Rect panel = new((Screen.width - width) * 0.5f, (Screen.height - height) * 0.5f, width, height);
        GUI.Box(panel, $"Room {rewardRoom} · Choose an augment");

        for (int index = 0; index < offered.Count; index++)
        {
            Augment choice = offered[index];
            Rect card = new(panel.x + 12f, panel.y + 31f + index * 69f, width - 24f, 62f);
            if (!GUI.Button(card, Cards[(int)choice]))
                continue;

            acquired.Add(choice);
            remaining.Remove(choice);
            offered.Clear();
            dungeon.CompleteAugmentSelection();
            break;
        }
    }
}
