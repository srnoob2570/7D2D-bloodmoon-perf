using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using HarmonyLib;

namespace BloodMoonPerf
{
    public class BloodMoonPerfMod : IModApi
    {
        public const string Version = "0.9.0-beta.1";
        public const string GameSerial = "V.3.40.10";
        private const string ExpectedSha = "749676b925e515bf79734715ecc76e68cb9fe52092fe4e154e67612a2b7de8e2";
        private const string HarmonyId = "com.srnoob.bloodmoonperf";

        private static Harmony _harmony;
        private static bool _dedicated;
        private static bool _initialized;
        private static bool _shutdown;

        public void InitMod(Mod _modInstance)
        {
            try
            {
                _dedicated = GameManager.IsDedicatedServer;
                string serial = SafeSerial();
                Log.Out("[BMP] init version=" + Version + " game=" + serial + " dedicated=" + _dedicated);

                if (serial != GameSerial)
                {
                    Log.Error("[BMP] version no soportada: " + serial + " (esperado " + GameSerial + "); mod inerte");
                    return;
                }
                if (!CheckAssemblyHash()) return;

                Config config;
                string path = _modInstance != null ? _modInstance.Path : null;
                if (!Config.TryLoad(path, out config))
                {
                    Log.Error("[BMP] config invalida; mod inerte");
                    return;
                }
                Config.Current = config;
                Log.Out("[BMP] config: drain=" + config.DrainReady +
                    " nosync=" + config.NoSyncLoad +
                    " budget=" + config.CompletionBudgetEnabled +
                    " budget_ms=" + config.BudgetMilliseconds.ToString("0.###", CultureInfo.InvariantCulture) +
                    " visual=" + config.VisualLevel +
                    " test=" + config.AllowTestMode +
                    " diag=" + config.DiagnosticsEnabled +
                    " interval=" + config.IntervalSeconds.ToString("0.###", CultureInfo.InvariantCulture));

                if (_dedicated)
                {
                    Log.Out("[BMP] rol=dedicado");
                    if (config.BagsEnabled)
                    {
                        if (!CheckHarmony())
                        {
                            Diagnostics.Shutdown();
                            return;
                        }
                        _harmony = new Harmony(HarmonyId);
                        Log.Out("[BMP] parches bolsas=" + BagPatches.Install(_harmony, config));
                    }
                    ModEvents.GameShutdown.RegisterHandler(OnGameShutdown);
                    _initialized = true;
                    return;
                }

                bool diagnostics = false;
                if (config.DiagnosticsEnabled)
                {
                    diagnostics = Diagnostics.Initialize(path, config.IntervalSeconds);
                }

                bool anyPatch = config.DrainReady || config.NoSyncLoad || config.VisualLevel > 0 || diagnostics || config.BagsEnabled;
                if (anyPatch)
                {
                    if (!CheckHarmony())
                    {
                        Diagnostics.Shutdown();
                        return;
                    }
                    _harmony = new Harmony(HarmonyId);
                    int queuePatches = QueuePatches.Install(_harmony, config);
                    int visualPatches = VisualPatches.Install(_harmony, config);
                    int diagnosticPatches = diagnostics ? QueuePatches.InstallDiagnostics(_harmony) : 0;
                    int bagPatches = BagPatches.Install(_harmony, config);
                    Log.Out("[BMP] parches cola=" + queuePatches +
                        " visuales=" + visualPatches +
                        " diagnostico=" + diagnosticPatches +
                        (config.BagsEnabled ? " bolsas=" + bagPatches : ""));
                }
                else
                {
                    Log.Out("[BMP] todas las features off; sin parches");
                }

                ModEvents.GameStarting.RegisterHandler(OnGameStarting);
                ModEvents.WorldShuttingDown.RegisterHandler(OnWorldShuttingDown);
                ModEvents.GameShutdown.RegisterHandler(OnGameShutdown);
                _initialized = true;
            }
            catch (Exception e)
            {
                Log.Error("[BMP] InitMod fallo: " + e);
                Diagnostics.Shutdown();
                Unpatch();
            }
        }

        public static bool IsPureClient()
        {
            GameManager gm = GameManager.Instance;
            if (gm == null) return false;
            World world = gm.World;
            if (world == null) return false;
            try { return world.IsRemote(); }
            catch { return false; }
        }

        public void OnGameStarting(ref ModEvents.SGameStartingData data)
        {
            if (!_initialized) return;
            Log.Out("[BMP] GameStarting AsServer=" + data.AsServer);
        }

        public void OnWorldShuttingDown(ref ModEvents.SWorldShuttingDownData data)
        {
            if (!_initialized) return;
            Diagnostics.Flush();
        }

        public void OnGameShutdown(ref ModEvents.SGameShutdownData data)
        {
            if (_shutdown) return;
            _shutdown = true;
            Diagnostics.Shutdown();
            Log.Out("[BMP] shutdown completed=" + Counters.CompletedTotal +
                " skipped=" + Counters.SkippedTotal +
                " exceptions=" + Counters.ExceptionsTotal +
                " pending_null=" + Counters.PendingNull +
                " visual_errors=" + Counters.VisualErrors +
                " bolsas=" + Counters.BagsCollected);
            Unpatch();
        }

        internal static HarmonyMethod PatchMethod(Type owner, string name)
        {
            MethodInfo method = owner.GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic);
            if (method == null) throw new MissingMethodException(owner.Name + "." + name);
            return new HarmonyMethod(method);
        }

        private static void Unpatch()
        {
            if (_harmony == null) return;
            try { _harmony.UnpatchSelf(); }
            catch (Exception e) { Log.Warning("[BMP] unpatch fallo: " + e.Message); }
            _harmony = null;
        }

        private static string SafeSerial()
        {
            try { return Constants.cVersionInformation.SerializableString; }
            catch { return "?"; }
        }

        private static bool CheckAssemblyHash()
        {
            string location = null;
            try { location = typeof(GameManager).Assembly.Location; }
            catch { }
            if (string.IsNullOrEmpty(location) || !File.Exists(location))
            {
                Log.Error("[BMP] Assembly-CSharp sin Location; mod inerte");
                return false;
            }
            try
            {
                using (FileStream stream = File.OpenRead(location))
                using (SHA256 sha = SHA256.Create())
                {
                    byte[] hash = sha.ComputeHash(stream);
                    string actual = BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
                    if (!string.Equals(actual, ExpectedSha, StringComparison.Ordinal))
                    {
                        Log.Error("[BMP] hash no coincide: " + actual + " (esperado " + ExpectedSha + "); mod inerte");
                        return false;
                    }
                }
                return true;
            }
            catch (Exception e)
            {
                Log.Error("[BMP] hash fallo: " + e.Message + "; mod inerte");
                return false;
            }
        }

        private static bool CheckHarmony()
        {
            Version version = typeof(Harmony).Assembly.GetName().Version;
            if (version == null || version.Major != 2 || version.Minor != 13)
            {
                Log.Error("[BMP] Harmony incompatible: " + version + " (esperado 2.13.x); mod inerte");
                return false;
            }
            return true;
        }
    }
}
