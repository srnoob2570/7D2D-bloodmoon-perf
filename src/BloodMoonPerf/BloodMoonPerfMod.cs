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
        private static readonly string[] KnownShas = new string[]
        {
            "749676b925e515bf79734715ecc76e68cb9fe52092fe4e154e67612a2b7de8e2", // Cliente Linux V.3.40.10
            "cb54022ccc862aa673e0ee55dafe67d842b364c80df6916958d171e959656c58"  // Cliente Windows V.3.40.10
        };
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
                LogAssemblyHash();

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
                    " lod_m=" + config.LodDistanceMeters.ToString("0.###", CultureInfo.InvariantCulture) +
                    " lod_n=" + config.LodIntervalFrames +
                    " diag=" + config.DiagnosticsEnabled +
                    " interval=" + config.IntervalSeconds.ToString("0.###", CultureInfo.InvariantCulture) +
                    " gears=" + config.LoadedFromGears);

                if (_dedicated)
                {
                    Log.Out("[BMP] rol=dedicado");
                    ModEvents.GameShutdown.RegisterHandler(OnGameShutdown);
                    _initialized = true;
                    return;
                }

                bool diagnostics = false;
                if (config.DiagnosticsEnabled)
                {
                    diagnostics = Diagnostics.Initialize(path, config.IntervalSeconds);
                }

                bool anyPatch = config.DrainReady || config.NoSyncLoad || config.VisualLevel > 0 || diagnostics;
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
                    Log.Out("[BMP] parches cola=" + queuePatches +
                        " visuales=" + visualPatches +
                        " diagnostico=" + diagnosticPatches);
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
            Config.RefreshLiveFromGears();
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
                " visual_errors=" + Counters.VisualErrors);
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

        private static void LogAssemblyHash()
        {
            string location = null;
            try { location = typeof(GameManager).Assembly.Location; }
            catch { }
            if (string.IsNullOrEmpty(location) || !File.Exists(location))
            {
                Log.Warning("[BMP] Assembly-CSharp sin Location; se omite comprobacion de hash");
                return;
            }
            try
            {
                using (FileStream stream = File.OpenRead(location))
                using (SHA256 sha = SHA256.Create())
                {
                    byte[] hash = sha.ComputeHash(stream);
                    string actual = BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
                    if (IsKnownSha(actual))
                    {
                        Log.Out("[BMP] Assembly-CSharp sha256=" + actual);
                    }
                    else
                    {
                        // Dedicados y otras compilaciones tienen su propio Assembly-CSharp.dll para la misma build;
                        // la compatibilidad se valida por GameSerial y firmas de metodos.
                        Log.Warning("[BMP] Assembly-CSharp sha256=" + actual + " (otra plataforma/dedicado); continuando por version " + GameSerial);
                    }
                }
            }
            catch (Exception e)
            {
                Log.Warning("[BMP] hash no verificable: " + e.Message + "; continuando");
            }
        }

        private static bool IsKnownSha(string actual)
        {
            for (int i = 0; i < KnownShas.Length; i++)
            {
                if (string.Equals(actual, KnownShas[i], StringComparison.Ordinal)) return true;
            }
            return false;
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
