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
        public readonly bool DiagnosticsEnabled;
        public readonly float IntervalSeconds;
        public readonly bool BagsEnabled;
        public readonly float BagsRadius;
        public readonly bool BagsBloodMoonOnly;

        public static Config Current;

        private Config(bool drainReady, bool noSyncLoad, bool budgetEnabled, float budgetMs,
            int visualLevel, bool allowTestMode, bool diagnostics, float interval,
            bool bagsEnabled, float bagsRadius, bool bagsBloodMoonOnly)
        {
            DrainReady = drainReady;
            NoSyncLoad = noSyncLoad;
            CompletionBudgetEnabled = budgetEnabled;
            BudgetMilliseconds = budgetMs;
            VisualLevel = visualLevel;
            AllowTestMode = allowTestMode;
            DiagnosticsEnabled = diagnostics;
            IntervalSeconds = interval;
            BagsEnabled = bagsEnabled;
            BagsRadius = bagsRadius;
            BagsBloodMoonOnly = bagsBloodMoonOnly;
        }

        public static Config Defaults()
        {
            return new Config(false, false, false, 2.0f, 0, false, false, 1.0f,
                false, 50f, true);
        }

        public static bool TryLoad(string modPath, out Config config)
        {
            config = null;
            if (string.IsNullOrEmpty(modPath))
            {
                Log.Error("[BMP] config: mod path vacio");
                return false;
            }

            string path = Path.Combine(modPath, "config.xml");
            if (!File.Exists(path))
            {
                config = Defaults();
                Log.Warning("[BMP] config.xml no encontrado; defaults (todo off)");
                return true;
            }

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
            WarnUnknown(root, "BloodMoonPerf", "Queue", "CompletionBudget", "Fairness", "Visual", "Diagnostics", "Bags");

            XElement queue = Section(root, "Queue");
            bool drain = false;
            bool noSync = false;
            if (queue != null)
            {
                WarnUnknown(queue, "Queue", "DrainReady", "NoSyncLoad");
                drain = BoolAttr(queue, "DrainReady", false, ref ok);
                noSync = BoolAttr(queue, "NoSyncLoad", false, ref ok);
            }

            XElement budget = Section(root, "CompletionBudget");
            bool budgetEnabled = false;
            float budgetMs = 2.0f;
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
            int level = 0;
            bool allowTest = false;
            if (visual != null)
            {
                WarnUnknown(visual, "Visual", "Level", "AllowTestMode");
                level = IntAttr(visual, "Level", 0, 0, 4, 0, ref ok);
                allowTest = BoolAttr(visual, "AllowTestMode", false, ref ok);
            }

            XElement diagnostics = Section(root, "Diagnostics");
            bool diagnosticsEnabled = false;
            float interval = 1.0f;
            if (diagnostics != null)
            {
                WarnUnknown(diagnostics, "Diagnostics", "Enabled", "IntervalSeconds");
                diagnosticsEnabled = BoolAttr(diagnostics, "Enabled", false, ref ok);
                interval = FloatAttr(diagnostics, "IntervalSeconds", 1.0f, 0.5f, 60.0f, 1.0f, ref ok);
            }

            XElement bags = Section(root, "Bags");
            bool bagsEnabled = false;
            float bagsRadius = 50f;
            bool bagsBloodMoonOnly = true;
            if (bags != null)
            {
                WarnUnknown(bags, "Bags", "Enabled", "Radius", "BloodMoonOnly");
                bagsEnabled = BoolAttr(bags, "Enabled", false, ref ok);
                bagsRadius = FloatAttr(bags, "Radius", 50f, 1f, 100f, 50f, ref ok);
                bagsBloodMoonOnly = BoolAttr(bags, "BloodMoonOnly", true, ref ok);
            }

            if (!ok)
            {
                Log.Error("[BMP] config.xml invalido; mod inerte");
                return false;
            }

            if (budgetEnabled && !drain)
            {
                budgetEnabled = false;
                Log.Warning("[BMP] CompletionBudget sin Queue.DrainReady; P3 off");
            }
            if (fairnessEnabled)
            {
                Log.Warning("[BMP] Fairness/P4 no incluido en 0.9.0-beta.1; off");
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
                allowTest, diagnosticsEnabled, interval,
                bagsEnabled, bagsRadius, bagsBloodMoonOnly);
            return true;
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
    }
}
