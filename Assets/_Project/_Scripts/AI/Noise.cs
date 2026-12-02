using UnityEngine;

// Sounds the player makes (footsteps, shots) reaching the enemies: each one within range hears where it came from
// (EnemyBrain.Hear). Radius in meters for an enemy with normal hearing; walls cut it down (EnemyData).
// sameRoomOnly: only enemies in the room the noise was made in hear it (shots: the next rooms don't all come running)
public static class Noise
{
    public static void Emit(Vector3 position, float radius, bool sameRoomOnly = false)
    {
        if (radius <= 0f)
        {
            return;
        }
        var all = EnemyBrain.All;
        for (int i = all.Count - 1; i >= 0; i--)
        {
            all[i].Hear(position, radius, sameRoomOnly);
        }
        var bosses = BossBrain.All;
        for (int i = bosses.Count - 1; i >= 0; i--)
        {
            bosses[i].Hear(position, radius, sameRoomOnly);
        }
    }
}
