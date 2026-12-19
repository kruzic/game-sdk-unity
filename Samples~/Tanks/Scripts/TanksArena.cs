using UnityEngine;

namespace Kruzic.Samples.Tanks
{
    public static class TanksArena
    {
        public const float HalfSize = 30f;

        // Four corners, each tank facing the middle
        public static Pose SpawnPoint(int index)
        {
            var corner = index % 4;
            var p = new Vector3(corner % 2 == 0 ? -22f : 22f, 0f, corner < 2 ? -22f : 22f);
            return new Pose(p, Quaternion.LookRotation(-p));
        }
    }
}
