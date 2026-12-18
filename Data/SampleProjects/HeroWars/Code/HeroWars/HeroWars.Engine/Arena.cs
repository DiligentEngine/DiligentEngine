using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Diligent.Core;
using Diligent.Scenes;

/// Arena: what the shooters share in one scene. The original game left its collisions to Bullet
/// physics (trigger boxes on every ship and shot); here they are overlap checks of the same boxes,
/// in code, which needs the enemies of a scene to be findable: each EnemyShip enrols here when it
/// starts and a laser looks through them. Keyed by the scene, so a scene that is gone takes its
/// list with it, and an entity destroyed under a list is dropped the next time it is read.
///
/// The play field is the original's: an orthographic camera 4.5 units high on a 4:3 screen, so x
/// runs from -3 to 3 and y from -2.25 to 2.25, with the borders the player is kept inside.
internal static class Arena
{
    /// The original's border colliders' inner edges, less the player's half size (0.25 by 0.2).
    public const float PlayerMinX = -2.73f;
    public const float PlayerMaxX = 2.76f;
    public const float PlayerMinY = -2.05f;
    public const float PlayerMaxY = 2.05f;

    /// The collision boxes' half sizes, from the original prefabs' collider shapes.
    public static readonly Float2 PlayerHalf = new Float2(0.25f, 0.2f);
    public static readonly Float2 EnemyHalf = new Float2(0.25f, 0.25f);
    public static readonly Float2 LaserHalf = new Float2(0.05f, 0.275f);
    public static readonly Float2 EnemyBulletHalf = new Float2(0.05f, 0.25f);
    public static readonly Float2 HealthUpHalf = new Float2(0.1f, 0.1f);

    private static readonly ConditionalWeakTable<Scene, List<EntityHandle>> s_enemies = new();

    public static void AddEnemy(Scene scene, EntityHandle enemy) =>
        s_enemies.GetOrCreateValue(scene).Add(enemy);

    public static void RemoveEnemy(Scene scene, EntityHandle enemy)
    {
        if (s_enemies.TryGetValue(scene, out List<EntityHandle>? list))
        {
            _ = list.Remove(enemy);
        }
    }

    /// The first enemy of `scene` whose box overlaps the box at `at`, or an unassigned handle.
    public static EntityHandle FindEnemy(Scene scene, Float3 at, Float2 half)
    {
        if (!s_enemies.TryGetValue(scene, out List<EntityHandle>? list))
        {
            return EntityHandle.Invalid;
        }

        for (int i = list.Count - 1; i >= 0; i--)
        {
            EntityHandle enemy = list[i];
            if (!scene.IsValid(enemy))
            {
                list.RemoveAt(i);
                continue;
            }

            if (Overlaps(scene.GetWorldPosition(enemy), EnemyHalf, at, half))
            {
                return enemy;
            }
        }

        return EntityHandle.Invalid;
    }

    /// The scene's player when the box at `at` overlaps it, else an unassigned handle.
    public static EntityHandle TouchesPlayer(Scene scene, Float3 at, Float2 half)
    {
        EntityHandle player = scene.FindEntityByName("Player");
        if (!player.IsAssigned || !scene.IsValid(player))
        {
            return EntityHandle.Invalid;
        }

        return Overlaps(scene.GetWorldPosition(player), PlayerHalf, at, half)
            ? player
            : EntityHandle.Invalid;
    }

    public static bool Overlaps(Float3 a, Float2 aHalf, Float3 b, Float2 bHalf) =>
        (System.MathF.Abs(a.X - b.X) <= (aHalf.X + bHalf.X))
        && (System.MathF.Abs(a.Y - b.Y) <= (aHalf.Y + bHalf.Y));
}
