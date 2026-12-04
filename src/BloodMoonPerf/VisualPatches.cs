using System;
using System.Globalization;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace BloodMoonPerf
{
    internal static class VisualPatches
    {
        public static int ActiveLevel;
        private static bool _runtimeDisabled;
        private static bool _errorLogged;

        public static int Install(Harmony harmony, Config cfg)
        {
            ActiveLevel = cfg.VisualLevel;
            _runtimeDisabled = false;
            _errorLogged = false;

            if (ActiveLevel == 0)
            {
                Log.Out("[BMP] Visual off level=0");
                return 0;
            }

            MethodInfo q8 = null;
            MethodInfo q9 = null;
            MethodInfo q10 = null;
            MethodInfo q11 = null;
            MethodInfo q12 = null;

            if (ActiveLevel == 1)
            {
                q8 = AccessTools.Method(typeof(EModelBase), "StartRagdoll", new Type[] { typeof(float) });
            }
            else
            {
                q9 = AccessTools.Method(typeof(AvatarZombieController), "Update");
                if (ActiveLevel == 2 || ActiveLevel == 3)
                {
                    q10 = AccessTools.Method(typeof(AvatarZombieController), "ResetAnimations");
                }
                if (ActiveLevel == 3)
                {
                    q11 = AccessTools.Method(typeof(EModelBase), "LateUpdate");
                }
                if (ActiveLevel == 4)
                {
                    q12 = AccessTools.Method(typeof(AvatarZombieController), "LateUpdate");
                }
            }

            if ((ActiveLevel == 1 && q8 == null) ||
                (ActiveLevel >= 2 && q9 == null) ||
                ((ActiveLevel == 2 || ActiveLevel == 3) && q10 == null) ||
                (ActiveLevel == 3 && q11 == null) ||
                (ActiveLevel == 4 && q12 == null))
            {
                ActiveLevel = 0;
                Log.Error("[BMP] Visual off: metodo requerido no encontrado para level " + cfg.VisualLevel);
                return 0;
            }

            int patches = 0;
            if (q8 != null && !Patch(harmony, q8, "RagdollPrefix", null, ref patches)) return patches;
            if (q9 != null && !Patch(harmony, q9, "ZombieUpdatePrefix", null, ref patches)) return patches;
            if (q10 != null && !Patch(harmony, q10, null, "ResetAnimationsPostfix", ref patches)) return patches;
            if (q11 != null && !Patch(harmony, q11, "ModelLatePrefix", null, ref patches)) return patches;
            if (q12 != null && !Patch(harmony, q12, "ZombieLatePrefix", null, ref patches)) return patches;

            Log.Out("[BMP] Visual on level=" + ActiveLevel +
                " lod_m=" + cfg.LodDistanceMeters.ToString("0.#", CultureInfo.InvariantCulture) +
                " lod_n=" + cfg.LodIntervalFrames +
                " patches=" + patches);
            return patches;
        }

        public static void DisableRuntime(string reason)
        {
            if (ActiveLevel == 0) return;
            ActiveLevel = 0;
            _runtimeDisabled = true;
            Log.Error("[BMP] Visual off: " + reason);
        }

        private static bool Active
        {
            get { return ActiveLevel > 0 && !_runtimeDisabled; }
        }

        private static bool RagdollPrefix(EModelBase __instance, ref bool __result)
        {
            if (!Active || __instance == null) return true;
            try
            {
                Entity entity = __instance.entity;
                if (!(entity is EntityZombie)) return true;
                if (!BloodMoonPerfMod.IsPureClient()) return true;
                if (!entity.isEntityRemote || !entity.IsDead()) return true;
                if (Visibility.IsCameraVisible(entity)) return true;
                __result = false;
                Counters.RagdollsSkippedInterval++;
                return false;
            }
            catch (Exception e)
            {
                return OnError(e);
            }
        }

        private static bool ZombieUpdatePrefix(AvatarZombieController __instance)
        {
            if (!Active || __instance == null) return true;
            try
            {
                EntityAlive entity = __instance.entity;
                if (entity == null) return true;

                if (ActiveLevel == 4)
                {
                    if (Config.Current == null || !Config.Current.AllowTestMode) return true;
                    if (!BloodMoonPerfMod.IsPureClient() || !entity.isEntityRemote) return true;
                    Animator anim = __instance.anim;
                    if (anim == null) return true;
                    if (anim.enabled)
                    {
                        anim.enabled = false;
                        Counters.TestAnimatorsDisabled++;
                    }
                    Counters.AnimUpdatesSkippedInterval++;
                    return false;
                }

                if (ActiveLevel != 2 && ActiveLevel != 3) return true;
                bool remoteClient = BloodMoonPerfMod.IsPureClient() && entity.isEntityRemote;
                if (!Visibility.IsCameraVisible(entity))
                {
                    if (!remoteClient) return true;
                    Counters.AnimUpdatesSkippedInterval++;
                    return false;
                }

                // En cámara: si LodDistanceMeters > 0, reduce frecuencia en zombis lejanos
                // (remotos en L2/L3 y también locales en L3) sin saltar muertes, ragdoll ni hits.
                if ((remoteClient || ActiveLevel == 3) && !__instance.IsAnimationHitRunning() && ShouldSkipLod(entity))
                {
                    Counters.AnimUpdatesSkippedInterval++;
                    return false;
                }
                return true;
            }
            catch (Exception e)
            {
                return OnError(e);
            }
        }

        private static void ResetAnimationsPostfix(AvatarZombieController __instance)
        {
            if (!Active || __instance == null) return;
            try
            {
                if (ActiveLevel != 2 && ActiveLevel != 3) return;
                EntityAlive entity = __instance.entity;
                if (entity == null || !entity.isEntityRemote) return;
                if (!BloodMoonPerfMod.IsPureClient()) return;
                Animator anim = __instance.anim;
                if (anim != null) anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            }
            catch (Exception e)
            {
                OnError(e);
            }
        }

        private static bool ModelLatePrefix(EModelBase __instance)
        {
            if (!Active || __instance == null) return true;
            try
            {
                Entity entity = __instance.entity;
                if (!(entity is EntityZombie)) return true;
                if (entity.isEntityRemote) return true;
                if (__instance.IsRagdollActive || __instance.ragdollIsBlending) return true;
                if (!Visibility.IsCameraVisible(entity) || ShouldSkipLod(entity as EntityAlive))
                {
                    Counters.LateUpdatesSkippedInterval++;
                    return false;
                }
                return true;
            }
            catch (Exception e)
            {
                return OnError(e);
            }
        }

        private static bool ZombieLatePrefix(AvatarZombieController __instance)
        {
            if (!Active || __instance == null) return true;
            try
            {
                EntityAlive entity = __instance.entity;
                if (entity == null || !entity.isEntityRemote) return true;
                if (!BloodMoonPerfMod.IsPureClient()) return true;
                Counters.LateUpdatesSkippedInterval++;
                return false;
            }
            catch (Exception e)
            {
                return OnError(e);
            }
        }

        private static bool ShouldSkipLod(EntityAlive entity)
        {
            Config cfg = Config.Current;
            if (cfg == null || cfg.LodDistanceMeters <= 0f || cfg.LodIntervalFrames <= 1) return false;
            if (entity == null || entity.IsDead()) return false;
            if (entity.emodel != null && (entity.emodel.IsRagdollActive || entity.emodel.ragdollIsBlending)) return false;

            float distSq;
            if (!Visibility.TryGetCameraDistanceSq(entity, out distSq)) return false;
            float threshold = cfg.LodDistanceMeters * cfg.LodDistanceMeters;
            if (distSq < threshold) return false;

            return ((Time.frameCount + entity.entityId) & 0x7fffffff) % cfg.LodIntervalFrames != 0;
        }

        public static bool OnError(Exception e)
        {
            Counters.ExceptionsTotal++;
            Counters.VisualErrors++;
            if (!_errorLogged)
            {
                _errorLogged = true;
                Log.Error("[BMP] visual error: " + e.Message);
            }
            if (Counters.VisualErrors >= 10) DisableRuntime("10 visual errors");
            return true;
        }

        private static bool Patch(Harmony harmony, MethodInfo original, string prefix, string postfix, ref int count)
        {
            try
            {
                if (prefix != null)
                {
                    harmony.Patch(original, prefix: BloodMoonPerfMod.PatchMethod(typeof(VisualPatches), prefix));
                }
                else
                {
                    harmony.Patch(original, postfix: BloodMoonPerfMod.PatchMethod(typeof(VisualPatches), postfix));
                }
                count++;
                return true;
            }
            catch (Exception e)
            {
                ActiveLevel = 0;
                Log.Error("[BMP] Visual off: patch fallo (" + e.Message + ")");
                return false;
            }
        }
    }
}
