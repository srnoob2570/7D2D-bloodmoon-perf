using System;
using System.Globalization;
using System.IO;
using System.Xml.Linq;

namespace BloodMoonPerf
{
    internal sealed class Config
    {
        public readonly bool DrainReady;
        public readonly bool NoSyncLoad;
        public readonly bool CompletionBudgetEnabled;
        public readonly float BudgetMilliseconds;
        public readonly int VisualLevel;
        public readonly bool AllowTestMode;
        public readonly float LodDistanceMeters;
        public readonly int LodIntervalFrames;
        public readonly bool DiagnosticsEnabled;
        public readonly float IntervalSeconds;
        public readonly bool LoadedFromGears;

        public static Config Current;

        private Config(bool drainReady, bool noSyncLoad, bool budgetEnabled, float budgetMs,
            int visualLevel, bool allowTestMode, float lodDistanceMeters, int lodIntervalFrames,
            bool diagnostics, float interval, bool loadedFromGears)
        {
            DrainReady = drainReady;
            NoSyncLoad = noSyncLoad;
            CompletionBudgetEnabled = budgetEnabled;
            BudgetMilliseconds = budgetMs;
            VisualLevel = visualLevel;
            AllowTestMode = allowTestMode;
            LodDistanceMeters = lodDistanceMeters;
            LodIntervalFrames = lodIntervalFrames;
            DiagnosticsEnabled = diagnostics;
            IntervalSeconds = interval;
            LoadedFromGears = loadedFromGears;
        }

        public static Config Defaults()
        {
            return new Config(false, false, false, 2.0f, 0, false, 0f, 2, true, 1.0f, false);
        }

        public static bool TryLoad(string modPath, out Config config)
        {
            config = null;
            if (string.IsNullOrEmpty(modPath))
            {
                Log.Error("[BMP] config: mod path vacio");
                return false;
            }

            bool drain = false;
            bool noSync = false;
            bool budgetEnabled = false;
            float budgetMs = 2.0f;
            int level = 0;
            bool allowTest = false;
            float lodDistance = 0f;
            int lodInterval = 2;
            bool diagnosticsEnabled = true;
            float interval = 1.0f;

            string path = Path.Combine(modPath, "config.xml");
            if (!File.Exists(path))
            {
                Log.Warning("[BMP] config.xml no encontrado; defaults (parches off, diagnostics on)");
            }
            else
            {
                XDocument doc;
                try
                {
                    doc = XDocument.Load(path);
                }
                catch (Exception e)
                {
                    Log.Error("[BMP] config.xml ilegible: " + e.Message);
                    return false;
                }

                XElement root = doc.Root;
                if (root == null || root.Name.LocalName != "BloodMoonPerf")
                {
                    Log.Error("[BMP] config.xml: raiz distinta de BloodMoonPerf");
                    return false;
                }

                bool ok = true;
                WarnUnknown(root, "BloodMoonPerf", "Queue", "CompletionBudget", "Fairness", "Visual", "Diagnostics");

                XElement queue = Section(root, "Queue");
                if (queue != null)
                {
                    WarnUnknown(queue, "Queue", "DrainReady", "NoSyncLoad");
                    drain = BoolAttr(queue, "DrainReady", false, ref ok);
                    noSync = BoolAttr(queue, "NoSyncLoad", false, ref ok);
                }

                XElement budget = Section(root, "CompletionBudget");
                if (budget != null)
                {
                    WarnUnknown(budget, "CompletionBudget", "Enabled", "BudgetMilliseconds");
                    budgetEnabled = BoolAttr(budget, "Enabled", false, ref ok);
                    budgetMs = FloatAttr(budget, "BudgetMilliseconds", 2.0f, 0.5f, 5.0f, 2.0f, ref ok);
                }

                XElement fairness = Section(root, "Fairness");
                bool fairnessEnabled = false;
                if (fairness != null)
                {
                    WarnUnknown(fairness, "Fairness", "Enabled");
                    fairnessEnabled = BoolAttr(fairness, "Enabled", false, ref ok);
                }

                XElement visual = Section(root, "Visual");
                if (visual != null)
                {
                    WarnUnknown(visual, "Visual", "Level", "AllowTestMode", "LodDistanceMeters", "LodIntervalFrames");
                    level = IntAttr(visual, "Level", 0, 0, 4, 0, ref ok);
                    allowTest = BoolAttr(visual, "AllowTestMode", false, ref ok);
                    lodDistance = FloatAttr(visual, "LodDistanceMeters", 0f, 0f, 100f, 0f, ref ok);
                    lodInterval = IntAttr(visual, "LodIntervalFrames", 2, 2, 6, 2, ref ok);
                }

                XElement diagnostics = Section(root, "Diagnostics");
                if (diagnostics != null)
                {
                    WarnUnknown(diagnostics, "Diagnostics", "Enabled", "IntervalSeconds");
                    diagnosticsEnabled = BoolAttr(diagnostics, "Enabled", true, ref ok);
                    interval = FloatAttr(diagnostics, "IntervalSeconds", 1.0f, 0.5f, 60.0f, 1.0f, ref ok);
                }

                if (!ok)
                {
                    Log.Error("[BMP] config.xml invalido; mod inerte");
                    return false;
                }

                if (fairnessEnabled)
                {
                    Log.Warning("[BMP] Fairness/P4 no incluido en 0.9.0-beta.1; off");
                }
            }

            bool fromGears = ApplyGearsOverrides(ref drain, ref noSync, ref budgetEnabled, ref budgetMs,
                ref level, ref allowTest, ref lodDistance, ref lodInterval, ref diagnosticsEnabled, ref interval);

            if (budgetEnabled && !drain)
            {
                budgetEnabled = false;
                Log.Warning("[BMP] CompletionBudget sin Queue.DrainReady; P3 off");
            }
            if (level == 4 && !allowTest)
            {
                level = 0;
                Log.Error("[BMP] Visual.Level=4 requiere AllowTestMode=true; level 0");
            }
            if (noSync && !drain)
            {
                Log.Warning("[BMP] NoSyncLoad sin DrainReady: experimental, GetEntity puede devolver null");
            }

            config = new Config(drain, noSync, budgetEnabled, budgetMs, level,
                allowTest, lodDistance, lodInterval, diagnosticsEnabled, interval, fromGears);
            return true;
        }

        /// <summary>
        /// Actualiza los ajustes seguros en caliente (sin cambiar parches instalados)
        /// desde Gears/ModSettings.xml antes de entrar en partida.
        /// </summary>
        public static void RefreshLiveFromGears()
        {
            Config cur = Current;
            if (cur == null) return;
            XElement mod = TryLoadGearsMod();
            if (mod == null) return;

            float budgetMs = GearsFloat(mod, "Queue", "CompletionBudget", "BudgetMilliseconds", cur.BudgetMilliseconds, 0.5f, 5.0f, 2.0f);
            float lodDistance = GearsFloat(mod, "Visual", "Visual", "LodDistanceMeters", cur.LodDistanceMeters, 0f, 100f, 0f);
            int lodInterval = GearsInt(mod, "Visual", "Visual", "LodIntervalFrames", cur.LodIntervalFrames, 2, 6, 2);

            if (Math.Abs(budgetMs - cur.BudgetMilliseconds) > 0.0001f ||
                Math.Abs(lodDistance - cur.LodDistanceMeters) > 0.0001f ||
                lodInterval != cur.LodIntervalFrames)
            {
                Current = new Config(cur.DrainReady, cur.NoSyncLoad, cur.CompletionBudgetEnabled, budgetMs,
                    cur.VisualLevel, cur.AllowTestMode, lodDistance, lodInterval,
                    cur.DiagnosticsEnabled, cur.IntervalSeconds, true);
                Log.Out("[BMP] Gears live: budget_ms=" + budgetMs.ToString("0.###", CultureInfo.InvariantCulture) +
                    " lod_m=" + lodDistance.ToString("0.###", CultureInfo.InvariantCulture) +
                    " lod_n=" + lodInterval);
            }
        }

        private static XElement Section(XElement root, string name)
        {
            XElement first = null;
            int count = 0;
            foreach (XElement e in root.Elements())
            {
                if (e.Name.LocalName == name)
                {
                    count++;
                    if (first == null) first = e;
                }
            }
            if (count > 1)
            {
                Log.Warning("[BMP] config: elemento duplicado <" + name + ">; se usa el primero");
            }
            return first;
        }

        private static void WarnUnknown(XElement element, string context, params string[] known)
        {
            foreach (XAttribute a in element.Attributes())
            {
                bool found = false;
                for (int i = 0; i < known.Length; i++)
                {
                    if (known[i] == a.Name.LocalName) { found = true; break; }
                }
                if (!found)
                {
                    Log.Warning("[BMP] config: atributo desconocido " + context + "." + a.Name.LocalName + "; ignorado");
                }
            }
            foreach (XElement child in element.Elements())
            {
                bool found = false;
                for (int i = 0; i < known.Length; i++)
                {
                    if (known[i] == child.Name.LocalName) { found = true; break; }
                }
                if (!found)
                {
                    Log.Warning("[BMP] config: elemento desconocido <" + child.Name.LocalName + ">; ignorado");
                }
            }
        }

        private static bool BoolAttr(XElement element, string name, bool fallback, ref bool ok)
        {
            XAttribute a = element.Attribute(name);
            if (a == null) return fallback;
            string value = a.Value.Trim();
            if (string.Equals(value, "true", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(value, "false", StringComparison.OrdinalIgnoreCase)) return false;
            Log.Error("[BMP] config: " + element.Name.LocalName + "." + name + " no es bool: " + value);
            ok = false;
            return fallback;
        }

        private static float FloatAttr(XElement element, string name, float fallback,
            float min, float max, float clamped, ref bool ok)
        {
            XAttribute a = element.Attribute(name);
            if (a == null) return fallback;
            float value;
            if (!float.TryParse(a.Value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value))
            {
                Log.Error("[BMP] config: " + element.Name.LocalName + "." + name + " no es numero: " + a.Value);
                ok = false;
                return fallback;
            }
            if (float.IsNaN(value) || float.IsInfinity(value) || value < min || value > max)
            {
                Log.Warning("[BMP] config: " + element.Name.LocalName + "." + name + " fuera de rango; usando " + clamped.ToString(CultureInfo.InvariantCulture));
                return clamped;
            }
            return value;
        }

        private static int IntAttr(XElement element, string name, int fallback,
            int min, int max, int clamped, ref bool ok)
        {
            XAttribute a = element.Attribute(name);
            if (a == null) return fallback;
            int value;
            if (!int.TryParse(a.Value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
            {
                Log.Error("[BMP] config: " + element.Name.LocalName + "." + name + " no es entero: " + a.Value);
                ok = false;
                return fallback;
            }
            if (value < min || value > max)
            {
                Log.Warning("[BMP] config: " + element.Name.LocalName + "." + name + " fuera de rango; usando " + clamped);
                return clamped;
            }
            return value;
        }

        private static bool ApplyGearsOverrides(ref bool drain, ref bool noSync, ref bool budgetEnabled,
            ref float budgetMs, ref int level, ref bool allowTest, ref float lodDistance, ref int lodInterval,
            ref bool diagnosticsEnabled, ref float interval)
        {
            XElement mod = TryLoadGearsMod();
            if (mod == null) return false;

            drain = GearsBool(mod, "Queue", "Queue", "DrainReady", drain);
            noSync = GearsBool(mod, "Queue", "Queue", "NoSyncLoad", noSync);
            budgetEnabled = GearsBool(mod, "Queue", "CompletionBudget", "Enabled", budgetEnabled);
            budgetMs = GearsFloat(mod, "Queue", "CompletionBudget", "BudgetMilliseconds", budgetMs, 0.5f, 5.0f, 2.0f);

            level = GearsInt(mod, "Visual", "Visual", "Level", level, 0, 4, 0);
            allowTest = GearsBool(mod, "Visual", "Visual", "AllowTestMode", allowTest);
            lodDistance = GearsFloat(mod, "Visual", "Visual", "LodDistanceMeters", lodDistance, 0f, 100f, 0f);
            lodInterval = GearsInt(mod, "Visual", "Visual", "LodIntervalFrames", lodInterval, 2, 6, 2);

            diagnosticsEnabled = GearsBool(mod, "Diagnostics", "Diagnostics", "Enabled", diagnosticsEnabled);
            interval = GearsFloat(mod, "Diagnostics", "Diagnostics", "IntervalSeconds", interval, 0.5f, 60.0f, 1.0f);
            return true;
        }

        private static XElement TryLoadGearsMod()
        {
            try
            {
                if (!ModManager.ModLoaded("Gears")) return null;
                string userDir = GameIO.GetDeviceLocalUserGameDataDir();
                if (string.IsNullOrEmpty(userDir)) return null;
                string path = GameIO.GetNormalizedPath(Path.Combine(userDir, "Gears", "ModSettings.xml"));
                if (!File.Exists(path)) return null;

                XDocument doc = XDocument.Load(path);
                XElement root = doc.Root;
                if (root == null || root.Name.LocalName != "ModSettings") return null;
                return FindByName(root, "Mod", "BloodMoonPerf");
            }
            catch (Exception e)
            {
                Log.Warning("[BMP] Gears ModSettings.xml ignorado: " + e.Message);
                return null;
            }
        }

        private static string GetGearsValue(XElement mod, string tabName, string catName, string settingName)
        {
            XElement tab = FindByName(mod, "Tab", tabName);
            if (tab == null) return null;
            XElement cat = FindByName(tab, "Category", catName);
            if (cat == null) return null;
            XElement setting = FindByName(cat, "Setting", settingName);
            if (setting == null) return null;
            XAttribute val = setting.Attribute("value");
            return val != null ? val.Value.Trim() : null;
        }

        private static XElement FindByName(XElement parent, string elementName, string nameAttr)
        {
            foreach (XElement child in parent.Elements(elementName))
            {
                XAttribute attr = child.Attribute("name");
                if (attr != null && string.Equals(attr.Value, nameAttr, StringComparison.Ordinal))
                {
                    return child;
                }
            }
            return null;
        }

        private static bool GearsBool(XElement mod, string tab, string cat, string name, bool fallback)
        {
            string v = GetGearsValue(mod, tab, cat, name);
            if (v == null) return fallback;
            if (string.Equals(v, "true", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(v, "On", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(v, "false", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(v, "Off", StringComparison.OrdinalIgnoreCase)) return false;
            Log.Warning("[BMP] Gears " + name + " no es bool: " + v);
            return fallback;
        }

        private static float GearsFloat(XElement mod, string tab, string cat, string name, float fallback,
            float min, float max, float clamped)
        {
            string v = GetGearsValue(mod, tab, cat, name);
            if (v == null) return fallback;
            float parsed;
            if (!float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed))
            {
                Log.Warning("[BMP] Gears " + name + " no es numero: " + v);
                return fallback;
            }
            if (float.IsNaN(parsed) || float.IsInfinity(parsed) || parsed < min || parsed > max) return clamped;
            return parsed;
        }

        private static int GearsInt(XElement mod, string tab, string cat, string name, int fallback,
            int min, int max, int clamped)
        {
            string v = GetGearsValue(mod, tab, cat, name);
            if (v == null) return fallback;
            int parsed;
            if (!int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
            {
                Log.Warning("[BMP] Gears " + name + " no es entero: " + v);
                return fallback;
            }
            if (parsed < min || parsed > max) return clamped;
            return parsed;
        }
    }
}
