using System;
using System.Diagnostics;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using EntityCreateHandle = EntityAsyncManager.EntityCreateHandle;

namespace BloodMoonPerf
{
    internal static class QueuePatches
    {
        public static bool DrainActive;
        public static bool NoSyncActive;
        public static bool P3Active;

        private const int QueueHighLimit = 512;
        private const double QueueHighSeconds = 5.0;

        private static bool _inUpdate;
        private static bool _queueClearing;
        private static bool _queueCleared;
        private static EntityCreateHandle[] _snapshot = new EntityCreateHandle[64];
        private static double _queueHighSince = -1.0;
        private static int _stopsWhileHigh;
        private static int _queueExceptions;

        public static int Install(Harmony harmony, Config cfg)
        {
            DrainActive = cfg.DrainReady;
            NoSyncActive = cfg.NoSyncLoad;
            P3Active = cfg.CompletionBudgetEnabled && cfg.DrainReady;
            Counters.P3RuntimeDisabled = false;
            _inUpdate = false;
            _queueClearing = false;
            _queueCleared = false;
            _queueHighSince = -1.0;
            _stopsWhileHigh = 0;
            _queueExceptions = 0;

            int patches = 0;
            if (DrainActive)
            {
                MethodInfo update = AccessTools.Method(typeof(EntityAsyncManager), "Update");
                MethodInfo complete = AccessTools.Method(typeof(EntityAsyncManager), "CompletePendingCreateTasks");
                if (update == null || complete == null)
                {
                    DrainActive = false;
                    P3Active = false;
                    Log.Error("[BMP] DrainReady off: EntityAsyncManager.Update/CompletePendingCreateTasks no encontrado");
                }
                else
                {
                    try
                    {
                        harmony.Patch(update,
                            prefix: BloodMoonPerfMod.PatchMethod(typeof(QueuePatches), "UpdatePrefix"));
                        harmony.Patch(complete,
                            prefix: BloodMoonPerfMod.PatchMethod(typeof(QueuePatches), "CompletePrefix"),
                            postfix: BloodMoonPerfMod.PatchMethod(typeof(QueuePatches), "CompletePostfix"),
                            finalizer: BloodMoonPerfMod.PatchMethod(typeof(QueuePatches), "CompleteFinalizer"));
                        patches += 4;
                        Log.Out("[BMP] DrainReady on (Q1+Q5) patches=4");
                    }
                    catch (Exception e)
                    {
                        DrainActive = false;
                        P3Active = false;
                        Log.Error("[BMP] DrainReady off: " + e.Message);
                    }
                }
            }
            else
            {
                Log.Out("[BMP] DrainReady off");
            }

            if (cfg.NoSyncLoad)
            {
                MethodInfo ensure = AccessTools.Method(typeof(EntityAsyncManager), "EnsureEntity");
                if (ensure == null)
                {
                    NoSyncActive = false;
                    Log.Error("[BMP] NoSyncLoad off: EntityAsyncManager.EnsureEntity no encontrado");
                }
                else
                {
                    try
                    {
                        harmony.Patch(ensure,
                            prefix: BloodMoonPerfMod.PatchMethod(typeof(QueuePatches), "EnsurePrefix"));
                        patches += 1;
                        Log.Out("[BMP] NoSyncLoad on (Q2, experimental) patches=1");
                    }
                    catch (Exception e)
                    {
                        NoSyncActive = false;
                        Log.Error("[BMP] NoSyncLoad off: " + e.Message);
                    }
                }
            }
            else
            {
                Log.Out("[BMP] NoSyncLoad off");
            }

            if (cfg.CompletionBudgetEnabled)
            {
                if (P3Active)
                {
                    Log.Out("[BMP] CompletionBudget on budget_ms=" +
                        cfg.BudgetMilliseconds.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
                }
                else
                {
                    Log.Out("[BMP] CompletionBudget off");
                }
            }
            else
            {
                Log.Out("[BMP] CompletionBudget off");
            }

            return patches;
        }

        public static int InstallDiagnostics(Harmony harmony)
        {
            MethodInfo gm = AccessTools.Method(typeof(GameManager), "gmUpdate");
            if (gm == null)
            {
                Log.Error("[BMP] Diagnostics off: GameManager.gmUpdate no encontrado");
                Diagnostics.Shutdown();
                return 0;
            }

            int patches = 0;
            try
            {
                harmony.Patch(gm, postfix: BloodMoonPerfMod.PatchMethod(typeof(QueuePatches), "GmUpdatePostfix"));
                patches += 1;
            }
            catch (Exception e)
            {
                Log.Error("[BMP] Diagnostics off: Q7 " + e.Message);
                Diagnostics.Shutdown();
                return 0;
            }

            MethodInfo wait = AccessTools.Method(typeof(EntityAsyncManager.EntityCreateHandle), "WaitForComplete");
            if (wait != null)
            {
                try
                {
                    harmony.Patch(wait,
                        prefix: BloodMoonPerfMod.PatchMethod(typeof(QueuePatches), "WaitPrefix"),
                        postfix: BloodMoonPerfMod.PatchMethod(typeof(QueuePatches), "WaitPostfix"));
                    patches += 2;
                }
                catch (Exception e)
                {
                    Log.Error("[BMP] Diagnostics Q6 off: " + e.Message);
                }
            }
            else
            {
                Log.Error("[BMP] Diagnostics Q6 off: EntityCreateHandle.WaitForComplete no encontrado");
            }

            Log.Out("[BMP] Diagnostics on (Q6+Q7) patches=" + patches);
            return patches;
        }

        private static bool UpdatePrefix(EntityAsyncManager __instance)
        {
            if (!DrainActive || !BloodMoonPerfMod.IsPureClient()) return true;
            if (_inUpdate)
            {
                Counters.ReentrantSkips++;
                return false;
            }

            _inUpdate = true;
            _queueCleared = false;
            int n = 0;
            int i = 0;
            bool budgetStopped = false;
            try
            {
                n = __instance.requestQueue.Count;
                if (n == 0)
                {
                    CheckP3FailClosed(__instance, false);
                    return false;
                }

                EnsureCapacity(n);
                __instance.requestQueue.CopyTo(_snapshot, 0);
                for (int k = 0; k < n; k++) __instance.requestQueue.Dequeue();

                long started = Stopwatch.GetTimestamp();
                for (i = 0; i < n; i++)
                {
                    if (_queueClearing || _queueCleared) break;

                    EntityCreateHandle handle = _snapshot[i];
                    if (handle == null) continue;
                    if (handle.IsCompleted) continue;

                    if (P3Active && ElapsedMs(started) >= Config.Current.BudgetMilliseconds)
                    {
                        Counters.BudgetStopsInterval++;
                        budgetStopped = true;
                        break;
                    }

                    long t0 = Stopwatch.GetTimestamp();
                    bool completed;
                    try
                    {
                        completed = handle.TryComplete();
                    }
                    catch
                    {
                        Counters.ExceptionsTotal++;
                        _queueExceptions++;
                        if (_queueExceptions >= 3)
                        {
                            DrainActive = false;
                            if (P3Active)
                            {
                                P3Active = false;
                                Counters.P3RuntimeDisabled = true;
                            }
                            Log.Error("[BMP] DrainReady off: 3 excepciones en la cola");
                        }
                        if (!_queueClearing && !_queueCleared)
                        {
                            for (int j = i; j < n; j++) __instance.requestQueue.Enqueue(_snapshot[j]);
                        }
                        throw;
                    }

                    Counters.RecordCompletion(ElapsedMs(t0));
                    if (completed)
                    {
                        Counters.CompletedInterval++;
                        Counters.CompletedTotal++;
                    }
                    else
                    {
                        Counters.SkippedInterval++;
                        Counters.SkippedTotal++;
                        __instance.requestQueue.Enqueue(handle);
                    }
                }

                if (!_queueClearing && !_queueCleared)
                {
                    for (int j = i; j < n; j++) __instance.requestQueue.Enqueue(_snapshot[j]);
                }

                CheckP3FailClosed(__instance, budgetStopped);
                return false;
            }
            finally
            {
                if (n > 0) Array.Clear(_snapshot, 0, n);
                _inUpdate = false;
            }
        }

        private static bool EnsurePrefix(EntityAsyncManager __instance, int _entityId)
        {
            if (!NoSyncActive || !BloodMoonPerfMod.IsPureClient()) return true;

            EntityCreateHandle handle;
            if (!__instance.requestIdMap.TryGetValue(_entityId, out handle)) return false;

            if (handle.IsCompleted)
            {
                __instance.requestIdMap.Remove(_entityId);
                return false;
            }

            try
            {
                if (handle.TryComplete())
                {
                    __instance.requestIdMap.Remove(_entityId);
                }
                else
                {
                    Counters.PendingNull++;
                }
            }
            catch
            {
                Counters.ExceptionsTotal++;
                throw;
            }
            return false;
        }

        private static bool CompletePrefix()
        {
            _queueClearing = true;
            _queueCleared = true;
            return true;
        }

        private static void CompletePostfix()
        {
            _queueClearing = false;
        }

        private static void CompleteFinalizer()
        {
            _queueClearing = false;
        }

        private static void WaitPrefix(out long __state)
        {
            __state = Stopwatch.GetTimestamp();
            Counters.SyncLoadsInterval++;
            Counters.SyncLoadsTotal++;
        }

        private static void WaitPostfix(long __state)
        {
            Counters.SyncLoadMsInterval += ElapsedMs(__state);
        }

        private static void GmUpdatePostfix()
        {
            Diagnostics.Sample();
        }

        private static void EnsureCapacity(int n)
        {
            if (_snapshot.Length >= n) return;
            int size = _snapshot.Length;
            while (size < n) size *= 2;
            _snapshot = new EntityCreateHandle[size];
        }

        private static double ElapsedMs(long start)
        {
            return (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
        }

        private static void CheckP3FailClosed(EntityAsyncManager manager, bool budgetStopped)
        {
            if (!P3Active) return;
            if (manager.requestQueue.Count > QueueHighLimit)
            {
                double now = Time.realtimeSinceStartup;
                if (_queueHighSince < 0.0) _queueHighSince = now;
                if (budgetStopped) _stopsWhileHigh++;
                if (_stopsWhileHigh > 0 && now - _queueHighSince >= QueueHighSeconds)
                {
                    P3Active = false;
                    Counters.P3RuntimeDisabled = true;
                    _queueHighSince = -1.0;
                    _stopsWhileHigh = 0;
                    Log.Error("[BMP] P3 off: queue_depth>512 durante 5s con budget stops");
                }
            }
            else
            {
                _queueHighSince = -1.0;
                _stopsWhileHigh = 0;
            }
        }
    }
}
