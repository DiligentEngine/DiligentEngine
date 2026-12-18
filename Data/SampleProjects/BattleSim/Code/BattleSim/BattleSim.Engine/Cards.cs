using System;

/// Who a skill hits (the original's SkillTarget; only the two the cards use are played).
public enum SkillTarget
{
    SingleEnemy,
    AllEnemies,
}

/// A skill (the original's Skill): its name, its description, who it hits, and its modifier, the
/// attack's multiplier. The icon id is the original's frame in its skill sheet, kept for the
/// record: the buttons here show the skill's name.
public sealed record Skill(string Name, string Description, SkillTarget Target, float Modifier,
    int IconId);

/// A fighter's card (the original's Card and its five subclasses in Cards/): base stats and four
/// skills, with the original's numbers, names and modifiers.
public sealed record Card(string Name, int Hp, int Attack, int Defense, int Speed, Skill[] Skills)
{
    private const string CrushText = "Deals a heavy blow to the target.";

    private static Skill Crush(int icon) =>
        new Skill("Crush", CrushText, SkillTarget.SingleEnemy, 2.0f, icon);

    public static readonly Card Julius = new Card("Julius", 150, 50, 50, 50,
        [Crush(3), Crush(7), Crush(8), Crush(9)]);

    public static readonly Card Thor = new Card("Thor", 140, 55, 55, 55,
    [
        new Skill("Ragnarok", "Attacks all enemies with brimstone and fire.",
            SkillTarget.AllEnemies, 3.0f, 6),
        Crush(13), Crush(14), Crush(15),
    ]);

    public static readonly Card Slime = new Card("Slime", 100, 35, 35, 35,
    [
        new Skill("Lick", "Licks the enemy.", SkillTarget.SingleEnemy, 1.5f, 4),
        Crush(10), Crush(11), Crush(12),
    ]);

    public static readonly Card Golem = new Card("Golem", 120, 45, 50, 25,
    [
        new Skill("Rock edge", "Hits the enemy with rocks.", SkillTarget.SingleEnemy, 1.3f, 5),
        Crush(16), Crush(17), Crush(18),
    ]);

    public static readonly Card Bat = new Card("Bat", 100, 40, 25, 40,
    [
        new Skill("Bite", "Bites the enemy to inflict damage.", SkillTarget.SingleEnemy, 1.1f, 2),
        Crush(19), Crush(20), Crush(21),
    ]);

    /// A card by its name (a Fighter's `card` property); Slime for a name it does not know.
    public static Card Named(string name) => name switch
    {
        "Julius" => Julius,
        "Thor" => Thor,
        "Golem" => Golem,
        "Bat" => Bat,
        _ => Slime,
    };
}

/// The original's BattleGlobals.
public static class BattleGlobals
{
    public const int MinDamage = 5;
    public const int MaxDamage = 200;
    public const int MaxHp = 300;

    /// What a hit of `damage` takes from a target of `defense` (the original's GetDamageReceived).
    public static int DamageReceived(int damage, int defense) =>
        Math.Clamp(damage - defense, MinDamage, MaxDamage);

    /// What `attack` with a skill of `modifier` deals before the target's defense. The original
    /// dealt the bare attack whatever the skill; here the skill's modifier counts.
    public static int DamageDealt(int attack, float modifier) =>
        (int)MathF.Round(attack * modifier, MidpointRounding.AwayFromZero);
}
