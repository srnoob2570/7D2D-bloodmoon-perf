using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using HarmonyLib;

namespace BloodMoonBags
{
    public class BloodMoonBagsMod : IModApi
    {
        public const string Version = "1.3.0";
        public const string GameSerial = "V.3.40.10";
        private const string ExpectedSha = "749676b925e515bf79734715ecc76e68cb9fe52092fe4e154e67612a2b7de8e2";
        private const string HarmonyId = "com.srnoob.bloodmoonbags";

        private static Harmony _harmony;
        private static bool _shutdown;

        public void InitMod(Mod _modInstance)
        {
            try
            {
                string serial = SafeSerial();
                Log.Out("[BMB] init version=" + Version + " game=" + serial);
                if (serial != GameSerial)
                {
                    Log.Error("[BMB] version no soportada: " + serial + " (esperado " + GameSerial + "); mod inerte");
                    return;
                }
                if (!CheckAssemblyHash()) return;

                BagsConfig config;
                string path = _modInstance != null ? _modInstance.Path : null;
                if (!BagsConfig.TryLoad(path, out config))
                {
                    Log.Error("[BMB] config invalida; mod inerte");
                    return;
                }
                BagsConfig.Current = config;
                GearsMigration.RunIfNeeded(config);

                if (!CheckHarmony()) return;
                _harmony = new Harmony(HarmonyId);
                int patches = BagPatches.Install(_harmony, config);
                if (patches == 0)
                {
                    Unpatch();
                    return;
                }

                ModEvents.GameShutdown.RegisterHandler(OnGameShutdown);
            }
            catch (Exception e)
            {
                Log.Error("[BMB] InitMod fallo: " + e);
                Unpatch();
            }
        }

        public void OnGameShutdown(ref ModEvents.SGameShutdownData data)
        {
            if (_shutdown) return;
            _shutdown = true;
            Log.Out("[BMB] shutdown bolsas=" + BagPatches.Collected + " cadaveres_bm=" + BagPatches.CorpsesDespawned);
            Unpatch();
        }

        private static void Unpatch()
        {
            if (_harmony == null) return;
            try { _harmony.UnpatchSelf(); }
            catch (Exception e) { Log.Warning("[BMB] unpatch fallo: " + e.Message); }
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
                Log.Error("[BMB] Assembly-CSharp sin Location; mod inerte");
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
                        Log.Error("[BMB] hash no coincide: " + actual + " (esperado " + ExpectedSha + "); mod inerte");
                        return false;
                    }
                }
                return true;
            }
            catch (Exception e)
            {
                Log.Error("[BMB] hash fallo: " + e.Message + "; mod inerte");
                return false;
            }
        }

        private static bool CheckHarmony()
        {
            Version version = typeof(Harmony).Assembly.GetName().Version;
            if (version == null || version.Major != 2 || version.Minor != 13)
            {
                Log.Error("[BMB] Harmony incompatible: " + version + " (esperado 2.13.x); mod inerte");
                return false;
            }
            return true;
        }
    }
}
