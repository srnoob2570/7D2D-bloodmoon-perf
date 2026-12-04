using System;
using UnityEngine;

namespace BloodMoonPerf
{
    internal static class Visibility
    {
        private static readonly Plane[] Planes = new Plane[6];
        private static int _cachedFrame = -1;
        private static bool _cachedValid;
        private static Vector3 _cachedCamPos;

        public static bool IsCameraVisible(Entity entity)
        {
            try
            {
                if (entity == null) return true;
                if (!EnsureFrameCache()) return true;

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

        public static bool TryGetCameraDistanceSq(Entity entity, out float distSq)
        {
            distSq = 0f;
            try
            {
                if (entity == null) return false;
                if (!EnsureFrameCache()) return false;
                Vector3 delta = entity.position - _cachedCamPos;
                distSq = delta.sqrMagnitude;
                return true;
            }
            catch (Exception e)
            {
                VisualPatches.OnError(e);
                return false;
            }
        }

        private static bool EnsureFrameCache()
        {
            int frame = Time.frameCount;
            if (_cachedFrame == frame) return _cachedValid;

            _cachedFrame = frame;
            _cachedValid = false;

            GameManager gm = GameManager.Instance;
            World world = gm != null ? gm.World : null;
            EntityPlayerLocal player = world != null ? world.GetPrimaryPlayer() : null;
            Camera cam = player != null ? player.playerCamera : null;
            if (cam == null) return false;

            GeometryUtility.CalculateFrustumPlanes(cam, Planes);
            _cachedCamPos = cam.transform.position;
            _cachedValid = true;
            return true;
        }
    }
}
