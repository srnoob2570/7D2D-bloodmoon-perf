using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace BloodMoonPerf
{
    internal static class Counters
    {
        public static long CompletedInterval;
        public static long CompletedTotal;
        public static long SkippedInterval;
        public static long SkippedTotal;
        public static long BudgetStopsInterval;
        public static long SyncLoadsInterval;
        public static long SyncLoadsTotal;
        public static double SyncLoadMsInterval;
        public static long ExceptionsTotal;
        public static long PendingNull;
        public static long ReentrantSkips;
        public static long RagdollsSkippedInterval;
        public static long AnimUpdatesSkippedInterval;
        public static long LateUpdatesSkippedInterval;
        public static long TestAnimatorsDisabled;
        public static long VisualErrors;
        public static long BagsCollected;
        public static bool P3RuntimeDisabled;

        public static double CompleteMaxMsInterval = -1.0;

        private const int CompletionCapacity = 1024;
        private static readonly double[] CompletionTimes = new double[CompletionCapacity];
        private static int _completionCount;
        private static int _completionIndex;

        public static void RecordCompletion(double ms)
        {
            if (CompleteMaxMsInterval < 0.0 || ms > CompleteMaxMsInterval)
            {
                CompleteMaxMsInterval = ms;
            }
            if (_completionCount < CompletionCapacity)
            {
                CompletionTimes[_completionCount++] = ms;
            }
            else
            {
                CompletionTimes[_completionIndex] = ms;
                _completionIndex = (_completionIndex + 1) % CompletionCapacity;
            }
        }

        public static int CopyCompletionTimes(double[] destination)
        {
            int n = _completionCount;
            Array.Copy(CompletionTimes, destination, n);
            return n;
        }

        public static void ResetInterval()
        {
            CompletedInterval = 0;
            SkippedInterval = 0;
            BudgetStopsInterval = 0;
            SyncLoadsInterval = 0;
            SyncLoadMsInterval = 0.0;
            RagdollsSkippedInterval = 0;
            AnimUpdatesSkippedInterval = 0;
            LateUpdatesSkippedInterval = 0;
            CompleteMaxMsInterval = -1.0;
        }
    }

    internal static class Diagnostics
    {
        private static readonly string[] Header =
        {
            "timestamp_utc", "frame", "mod_version", "game_version", "dedicated", "world_remote",
            "p0_drain", "p0_nosync", "p3_enabled", "p3_partial", "p3_budget_ms", "p4_enabled",
            "p5_level", "p5_test", "queue_depth", "map_depth", "completed_interval", "completed_total",
            "skipped_interval", "budget_stops_interval", "sync_loads_interval", "sync_load_total",
            "sync_load_ms_interval", "complete_p50_ms", "complete_p99_ms", "complete_max_ms",
            "exceptions_total", "pending_null", "reentrant_skips", "p3_disabled",
            "ragdolls_skipped_interval", "anim_updates_skipped_interval", "late_updates_skipped_interval",
            "test_animators_disabled", "visual_errors"
        };

        private static readonly StringBuilder Row = new StringBuilder(768);
        private static readonly double[] SortBuffer = new double[1024];
        private static StreamWriter _writer;
        private static float _interval = 1.0f;
        private static float _nextSample;
        private static int _rowsSinceFlush;
        private static bool _errorLogged;

        public static bool Initialize(string modPath, float intervalSeconds)
        {
            if (_writer != null) return true;
            try
            {
                string dir = Path.Combine(modPath, "diagnostics");
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, "BloodMoonPerf-" +
                    DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".csv");
                _writer = new StreamWriter(path, false, new UTF8Encoding(false));
                _writer.WriteLine(string.Join(",", Header));
                _writer.Flush();
                _interval = intervalSeconds;
                _nextSample = 0f;
                _rowsSinceFlush = 0;
                _errorLogged = false;
                Log.Out("[BMP] diagnostics CSV " + path);
                return true;
            }
            catch (Exception e)
            {
                Log.Warning("[BMP] diagnostics off: no se pudo crear CSV (" + e.Message + ")");
                Close();
                return false;
            }
        }

        public static void Sample()
        {
            if (_writer == null || Config.Current == null) return;
            float now = Time.realtimeSinceStartup;
            if (now < _nextSample) return;
            _nextSample = now + _interval;

            try
            {
                GameManager gm = GameManager.Instance;
                World world = gm != null ? gm.World : null;
                EntityAsyncManager manager = world != null ? world.entityAsyncManager : null;
                int queueDepth = manager != null ? manager.requestQueue.Count : 0;
                int mapDepth = manager != null ? manager.requestIdMap.Count : 0;
                bool remote = world != null && IsRemote(world);
                bool p3 = QueuePatches.P3Active;
                int visualLevel = Config.Current.VisualLevel;

                double p50 = -1.0;
                double p99 = -1.0;
                if (QueuePatches.DrainActive)
                {
                    int n = Counters.CopyCompletionTimes(SortBuffer);
                    if (n > 0)
                    {
                        Array.Sort(SortBuffer, 0, n);
                        p50 = SortBuffer[(n - 1) / 2];
                        int idx = (int)Math.Ceiling((n - 1) * 0.99);
                        if (idx >= n) idx = n - 1;
                        p99 = SortBuffer[idx];
                    }
                }

                Row.Length = 0;
                Row.Append(DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                AddInt(Row, Time.frameCount);
                Row.Append(',').Append(BloodMoonPerfMod.Version);
                Row.Append(',').Append(BloodMoonPerfMod.GameSerial);
                AddBool(Row, GameManager.IsDedicatedServer);
                AddBool(Row, remote);
                AddBool(Row, Config.Current.DrainReady);
                AddBool(Row, Config.Current.NoSyncLoad);
                AddBool(Row, p3);
                AddBool(Row, p3 && !QueuePatches.NoSyncActive);
                AddDouble(Row, Config.Current.BudgetMilliseconds);
                AddBool(Row, false);
                AddInt(Row, visualLevel);
                AddBool(Row, visualLevel == 4);
                AddInt(Row, queueDepth);
                AddInt(Row, mapDepth);
                AddLong(Row, Counters.CompletedInterval);
                AddLong(Row, Counters.CompletedTotal);
                AddLong(Row, Counters.SkippedInterval);
                AddLong(Row, Counters.BudgetStopsInterval);
                AddLong(Row, Counters.SyncLoadsInterval);
                AddLong(Row, Counters.SyncLoadsTotal);
                AddDouble(Row, Counters.SyncLoadMsInterval);
                AddDouble(Row, p50);
                AddDouble(Row, p99);
                AddDouble(Row, Counters.CompleteMaxMsInterval);
                AddLong(Row, Counters.ExceptionsTotal);
                AddLong(Row, Counters.PendingNull);
                AddLong(Row, Counters.ReentrantSkips);
                AddBool(Row, Counters.P3RuntimeDisabled);
                AddLong(Row, Counters.RagdollsSkippedInterval);
                AddLong(Row, Counters.AnimUpdatesSkippedInterval);
                AddLong(Row, Counters.LateUpdatesSkippedInterval);
                AddLong(Row, Counters.TestAnimatorsDisabled);
                AddLong(Row, Counters.VisualErrors);

                _writer.WriteLine(Row.ToString());
                Counters.ResetInterval();

                _rowsSinceFlush++;
                if (_rowsSinceFlush >= 10)
                {
                    _rowsSinceFlush = 0;
                    _writer.Flush();
                }
            }
            catch (Exception e)
            {
                if (!_errorLogged)
                {
                    _errorLogged = true;
                    Log.Warning("[BMP] diagnostics off: " + e.Message);
                }
                Close();
            }
        }

        public static void Flush()
        {
            if (_writer == null) return;
            try { _writer.Flush(); }
            catch (Exception e)
            {
                if (!_errorLogged)
                {
                    _errorLogged = true;
                    Log.Warning("[BMP] diagnostics flush fallo: " + e.Message);
                }
                Close();
            }
        }

        public static void Shutdown()
        {
            Flush();
            Close();
        }

        private static void Close()
        {
            if (_writer == null) return;
            try { _writer.Dispose(); }
            catch { }
            _writer = null;
        }

        private static bool IsRemote(World world)
        {
            try { return world.IsRemote(); }
            catch { return false; }
        }

        private static void AddInt(StringBuilder sb, int value)
        {
            sb.Append(',').Append(value.ToString(CultureInfo.InvariantCulture));
        }

        private static void AddLong(StringBuilder sb, long value)
        {
            sb.Append(',').Append(value.ToString(CultureInfo.InvariantCulture));
        }

        private static void AddDouble(StringBuilder sb, double value)
        {
            sb.Append(',').Append(value.ToString("0.###", CultureInfo.InvariantCulture));
        }

        private static void AddBool(StringBuilder sb, bool value)
        {
            sb.Append(',').Append(value ? "true" : "false");
        }
    }
}
