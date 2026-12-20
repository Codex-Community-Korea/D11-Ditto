using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(PlayerCombat))]
public sealed class AugmentManager : MonoBehaviour
{
    private enum Augment
    {
        DoubleBlade, Cooldown, Strength, Endurance, Armor, LifeSteal,
        Berserk, LastRequest, HoldMyHand, TalentTheft, Together
    }

    private static readonly Rect CardFrameUv = new(0.15f, 0.02f, 0.70f, 0.96f);
    private static readonly string[] KoreanFontNames =
        { "Batang", "Malgun Gothic", "AppleMyungjo", "Apple SD Gothic Neo", "Noto Sans CJK KR", "Noto Serif KR" };
    private const float RevealDuration = 0.36f;
    private const float RevealStagger = 0.08f;
    private const float SelectionDuration = 0.65f;
    private static readonly (string Title, string Description)[] Cards =
    {
        ("이중 검기", "플레이어의 E 스킬이 두 개의 검기를 내뿜습니다."),
        ("능수능란", "모든 스킬 쿨타임이 70% 감소합니다."),
        ("근력 강화", "플레이어 및 동료의 공격력이 30% 증가합니다."),
        ("심폐지구력 강화", "플레이어 및 동료의 공격속도가 30% 증가합니다."),
        ("단단한 갑옷", "플레이어 및 동료의 체력이 30% 증가합니다."),
        ("드라큘라의 송곳니", "플레이어 및 동료가 입힌 피해의 30%를 회복합니다."),
        ("베르세르크", "돌격 명령 시 해당 동료의 공격력이 2초간 2배가 됩니다."),
        ("마지막 부탁", "사수 명령 시 해당 동료의 공격속도가 2초간 2배가 됩니다."),
        ("손을 잡아줘", "복귀 명령 시 플레이어와 동료의 체력이 30% 회복됩니다."),
        ("재능 훔치기", "대여 능력을 사용하면 이번 시전의 피해가 2배가 됩니다."),
        ("우리 모두 함께!", "핑 사용 시 플레이어와 모든 팀원의 공격력, 공격속도, 체력이 10초간 20% 증가합니다.")
    };

    [SerializeField] private DungeonManager dungeon;
    [SerializeField] private CommandController commands;
    private readonly List<Augment> remaining = new((Augment[])System.Enum.GetValues(typeof(Augment)));
    private readonly List<Augment> offered = new(3);
    private readonly HashSet<Augment> acquired = new();
    private PlayerCombat combat;
    private Health playerHealth;
    private PartyManager party;
    private BorrowedSkillController borrowedSkill;
    private Texture2D cardFrame;
    private Texture2D cardIcons;
    private Material dissolveMaterial;
    private readonly float[] hoverAmount = new float[3];
    private int hoveredCard = -1;
    private int selectedCard = -1;
    private float shownAt;
    private float selectedAt;
    private Font cardFont;
    private GUIStyle cardTitle;
    private GUIStyle cardText;
    private float togetherUntil;

    internal bool HasDoubleBlade => Has(Augment.DoubleBlade);
    internal float CooldownMultiplier => Has(Augment.Cooldown) ? 0.3f : 1f;
    internal float BorrowedDamageMultiplier => Has(Augment.TalentTheft) ? 2f : 1f;
    internal float LifeSteal => Has(Augment.LifeSteal) ? 0.3f : 0f;
    private float TogetherBonus => isActiveAndEnabled && Time.time < togetherUntil ? 0.2f : 0f;
    internal float AttackMultiplier => 1f + (Has(Augment.Strength) ? 0.3f : 0f) + TogetherBonus;
    internal float AttackFrequency => 1f + (Has(Augment.Endurance) ? 0.3f : 0f) + TogetherBonus;
    internal float MaxHealthMultiplier => 1f + (Has(Augment.Armor) ? 0.3f : 0f) + TogetherBonus;

    private void Awake()
    {
        combat = GetComponent<PlayerCombat>();
        playerHealth = GetComponent<Health>();
        borrowedSkill = GetComponent<BorrowedSkillController>();
        combat.SetAugments(this);
        playerHealth.SetAugments(this);
        cardFrame = Resources.Load<Texture2D>("AugmentCardFrame");
        cardIcons = Resources.Load<Texture2D>("AugmentIcons");
        Shader dissolve = Resources.Load<Shader>("AugmentDissolve");
        if (dissolve != null && dissolve.isSupported)
            dissolveMaterial = new Material(dissolve);
    }

    internal void Connect(DungeonManager owner, CommandController playerCommands, PartyManager squad)
    {
        if (dungeon != null)
            dungeon.AugmentRequested -= OfferReward;
        if (commands != null)
            commands.CommandSucceeded -= OnCommandSucceeded;

        dungeon = owner;
        party = squad;
        foreach (AllyController member in party.Members)
            member.Health.SetAugments(this);
        if (commands == null)
            commands = playerCommands;

        if (isActiveAndEnabled)
            Subscribe();
    }

    private void OnEnable()
    {
        Subscribe();
        RefreshPartyHealth();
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
        selectedCard = -1;
        hoveredCard = -1;
        togetherUntil = 0f;
        RefreshPartyHealth();
    }

    private void Update()
    {
        if (offered.Count > 0)
        {
            for (int i = 0; i < offered.Count; i++)
                hoverAmount[i] = Mathf.MoveTowards(hoverAmount[i], i == hoveredCard ? 1f : 0f, Time.unscaledDeltaTime * 8f);

            if (selectedCard >= 0 && Time.unscaledTime - selectedAt >= SelectionDuration)
                FinishSelection();
        }

        if (togetherUntil > 0f && Time.time >= togetherUntil)
        {
            togetherUntil = 0f;
            RefreshPartyHealth();
        }
    }

    private bool Has(Augment augment) => isActiveAndEnabled && acquired.Contains(augment);

    internal static float ScaleRemainingCooldown(float readyAt, float multiplier) =>
        readyAt > Time.time ? Time.time + (readyAt - Time.time) * multiplier : readyAt;

    private void RefreshPartyHealth()
    {
        if (playerHealth != null)
            playerHealth.RefreshMaxHealth();
        if (party != null)
            foreach (AllyController member in party.Members)
                member.Health.RefreshMaxHealth();
    }

    private void OfferReward(int _)
    {
        if (remaining.Count == 0)
        {
            dungeon.CompleteAugmentSelection();
            return;
        }

        shownAt = Time.unscaledTime;
        selectedCard = -1;
        hoveredCard = -1;
        System.Array.Clear(hoverAmount, 0, hoverAmount.Length);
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
        if (Has(Augment.Together))
        {
            togetherUntil = Time.time + 10f;
            RefreshPartyHealth();
        }

        bool heal = command == SquadCommand.Return && Has(Augment.HoldMyHand);
        bool charge = command == SquadCommand.Charge && Has(Augment.Berserk);
        bool defend = command == SquadCommand.Defend && Has(Augment.LastRequest);
        if (heal)
            playerHealth.Heal(playerHealth.MaxHealth * 0.3f);
        if (party == null || (!heal && !charge && !defend))
            return;

        foreach (AllyController member in party.Members)
        {
            Health health = member.Health;
            if (!health.IsAlive)
                continue;
            if (heal)
                health.Heal(health.MaxHealth * 0.3f);
            if (party.CommandTarget != null && party.CommandTarget != member)
                continue;
            if (charge)
                health.BoostCharge();
            if (defend)
                health.BoostDefend();
        }
    }

    private void OnGUI()
    {
        if (offered.Count == 0)
            return;

        float gap = Mathf.Max(16f, Screen.width * 0.015f);
        float width = (Screen.width * 0.94f - gap * (offered.Count - 1)) / offered.Count;
        if (width <= 0f)
            return;

        float height = Screen.height * 0.85f;
        float rowWidth = width * offered.Count + gap * (offered.Count - 1);
        float left = (Screen.width - rowWidth) * 0.5f;
        float top = (Screen.height - height) * 0.5f;
        if (cardText == null)
        {
            cardFont = CreateCardFont();
            cardText = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.UpperCenter,
                wordWrap = true,
                font = cardFont != null ? cardFont : GUI.skin.font,
                clipping = TextClipping.Clip
            };
            cardText.normal.textColor = new Color(0.91f, 0.86f, 0.74f);
            cardTitle = new GUIStyle(cardText) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Normal };
            cardTitle.normal.textColor = new Color(1f, 0.84f, 0.52f);
        }
        float textSize = Mathf.Min(width, height * 0.65f);
        cardText.fontSize = Mathf.Clamp(Mathf.RoundToInt(textSize * 0.055f), 10, 26);
        cardTitle.fontSize = Mathf.Clamp(Mathf.RoundToInt(textSize * 0.075f), 12, 34);

        Color previousBackground = GUI.color;
        GUI.color = new Color(0.03f, 0.025f, 0.035f, 0.82f);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = previousBackground;

        float now = Time.unscaledTime;
        bool canSelect = selectedCard < 0 && now - shownAt >= RevealDuration + (offered.Count - 1) * RevealStagger;
        hoveredCard = -1;
        for (int index = 0; index < offered.Count; index++)
        {
            Augment choice = offered[index];
            Rect slot = new(left + index * (width + gap), top, width, height);
            bool selected = index == selectedCard;
            float reveal = Mathf.Clamp01((now - shownAt - index * RevealStagger) / RevealDuration);
            float exit = Mathf.Clamp01((now - selectedAt) / SelectionDuration);
            float hover = Mathf.SmoothStep(0f, 1f, hoverAmount[index]);
            float pulse = selected ? Mathf.Sin(exit * Mathf.PI) : 0f;
            float scale = 1f + hover * 0.035f + pulse * 0.045f;
            Vector2 cardSize = slot.size * scale;
            Vector2 center = slot.center - Vector2.up * (hover * 12f + pulse * 8f);
            Rect card = new(center - cardSize * 0.5f, cardSize);
            if (canSelect
                && (slot.Contains(Event.current.mousePosition) || card.Contains(Event.current.mousePosition)))
                hoveredCard = index;

            float dissolve = selectedCard >= 0 && !selected
                ? Mathf.SmoothStep(-0.1f, 1.04f, exit)
                : Mathf.SmoothStep(1.04f, -0.1f, reveal);
            float textAlpha = selectedCard >= 0 && !selected
                ? 1f - Mathf.InverseLerp(0.05f, 0.45f, exit)
                : Mathf.InverseLerp(0.3f, 0.95f, reveal);
            float heat = reveal < 1f || (selectedCard >= 0 && !selected) ? 1f : 0f;
            float glow = selected ? 0.15f + pulse * 0.46f : hover * 0.12f;
            if (cardFrame != null)
            {
                if (selected)
                {
                    Vector2 haloSize = cardSize * (1.05f + pulse * 0.05f);
                    DrawCardTexture(new Rect(center - haloSize * 0.5f, haloSize), cardFrame, CardFrameUv,
                        -0.1f, 0f, 1f, 0.18f + pulse * 0.22f);
                }
                DrawCardTexture(card, cardFrame, CardFrameUv, dissolve, heat, glow, 1f);
            }
            else
            {
                Color previous = GUI.color;
                GUI.color *= new Color(1f, 1f, 1f, textAlpha);
                GUI.Box(card, GUIContent.none);
                GUI.color = previous;
            }

            int iconIndex = (int)choice;
            if (cardIcons != null)
            {
                float size = Mathf.Min(card.width * 0.52f, card.height * 0.29f);
                Rect icon = new(card.center.x - size * 0.5f, card.y + card.height * 0.15f, size, size);
                Rect uv = new((iconIndex % 4) * 0.25f, (2 - iconIndex / 4) / 3f, 0.25f, 1f / 3f);
                DrawCardTexture(icon, cardIcons, uv, dissolve, heat, glow * 0.5f, textAlpha);
            }
            var (title, description) = Cards[iconIndex];
            Color previousColor = GUI.color;
            GUI.color *= new Color(1f, 1f, 1f, textAlpha);
            GUI.Label(new Rect(card.x + card.width * 0.09f, card.y + card.height * 0.45f, card.width * 0.82f, card.height * 0.16f), title, cardTitle);
            GUI.Label(new Rect(card.x + card.width * 0.11f, card.y + card.height * 0.63f, card.width * 0.78f, card.height * 0.23f), description, cardText);
            GUI.color = previousColor;

            Rect hitArea = Rect.MinMaxRect(card.xMin, card.yMin, card.xMax, Mathf.Max(card.yMax, slot.yMax));
            if (canSelect && GUI.Button(hitArea, GUIContent.none, GUIStyle.none))
            {
                selectedCard = index;
                selectedAt = now;
                hoveredCard = -1;
                canSelect = false;
            }
        }
    }

    private static Font CreateCardFont()
    {
        const string sample = "증강이중검기능수능란근력심폐지구갑옷송곳니";
        foreach (string family in KoreanFontNames)
        {
            Font font = Font.CreateDynamicFontFromOSFont(family, 20);
            if (font == null)
                continue;

            font.RequestCharactersInTexture(sample, 20, FontStyle.Normal);
            bool hasKorean = true;
            foreach (char character in sample)
            {
                if (font.GetCharacterInfo(character, out _, 20, FontStyle.Normal))
                    continue;
                hasKorean = false;
                break;
            }
            if (hasKorean)
                return font;

            Destroy(font);
        }
        return Font.CreateDynamicFontFromOSFont(KoreanFontNames, 20);
    }

    private void DrawCardTexture(Rect rect, Texture2D texture, Rect uv, float dissolve, float heat, float glow, float opacity)
    {
        if (Event.current.type != EventType.Repaint)
            return;
        if (dissolveMaterial != null)
        {
            dissolveMaterial.SetVector("_Effect", new Vector4(dissolve, heat, glow, opacity));
            Graphics.DrawTexture(rect, texture, uv, 0, 0, 0, 0, Color.white, dissolveMaterial);
            return;
        }

        Color previous = GUI.color;
        GUI.color *= new Color(1f, 1f, 1f, opacity * (1f - Mathf.Clamp01(dissolve)));
        GUI.DrawTextureWithTexCoords(rect, texture, uv, true);
        GUI.color = previous;
    }

    private void FinishSelection()
    {
        Augment choice = offered[selectedCard];
        acquired.Add(choice);
        remaining.Remove(choice);
        offered.Clear();
        selectedCard = -1;
        if (choice == Augment.Armor)
            RefreshPartyHealth();
        if (choice == Augment.Cooldown)
        {
            combat.ReduceActiveCooldowns(CooldownMultiplier);
            if (borrowedSkill != null)
                borrowedSkill.ReduceActiveCooldowns(CooldownMultiplier);
        }
        dungeon.CompleteAugmentSelection();
    }

    private void OnDestroy()
    {
        if (cardFont != null)
            Destroy(cardFont);
        if (dissolveMaterial != null)
            Destroy(dissolveMaterial);
    }
}
