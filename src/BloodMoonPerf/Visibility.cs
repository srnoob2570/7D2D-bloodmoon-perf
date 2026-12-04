using System;
using UnityEngine;

namespace BloodMoonPerf
{
    internal static class Visibility
    {
        private static readonly Plane[] Planes = new Plane[6];
        public static bool IsCameraVisible(Entity entity)
        {
            try
            {
                if (entity == null) return true;
                GameManager gm = GameManager.Instance;
                if (gm == null) return true;
                World world = gm.World;
                if (world == null) return true;
                EntityPlayerLocal player = world.GetPrimaryPlayer();
                if (player == null || player.playerCamera == null) return true;

                GeometryUtility.CalculateFrustumPlanes(player.playerCamera, Planes);
                Vector3 center = entity.position + Vector3.up * 1.0f;
                Bounds bounds = new Bounds(center, new Vector3(6f, 6f, 6f));
                return GeometryUtility.TestPlanesAABB(Planes, bounds);
            }
            catch (Exception e)
            {
                VisualPatches.OnError(e);
                return true;
            }
        }
    }
}
