using System;
using System.Globalization;
using System.IO;
using System.Xml.Linq;

namespace BloodMoonBags
{
    /// <summary>
    /// Configuracion del mod de bolsas. Al ser un mod dedicado, instalarlo ya
    /// activa la funcion; se configuran el radio, el filtro de Luna de Sangre
    /// y la limpieza inmediata de cadaveres en BM.
    /// </summary>
    internal sealed class BagsConfig
    {
        public readonly float Radius;
        public readonly bool BloodMoonOnly;
        public readonly bool DespawnCorpsesOnBloodMoon;
        public readonly bool DisableIzyGloves;

        public static BagsConfig Current;

        private BagsConfig(float radius, bool bloodMoonOnly, bool despawnCorpsesOnBloodMoon, bool disableIzyGloves)
        {
            Radius = radius;
            BloodMoonOnly = bloodMoonOnly;
            DespawnCorpsesOnBloodMoon = despawnCorpsesOnBloodMoon;
            DisableIzyGloves = disableIzyGloves;
        }

        public static bool TryLoad(string modPath, out BagsConfig config)
        {
            config = null;
            if (string.IsNullOrEmpty(modPath))
            {
                Log.Error("[BMB] config: mod path vacio");
                return false;
            }

            string path = Path.Combine(modPath, "config.xml");
            if (!File.Exists(path))
            {
                config = new BagsConfig(50f, true, true, true);
                Log.Warning("[BMB] config.xml no encontrado; defaults");
                return true;
            }

            XDocument doc;
            try
            {
                doc = XDocument.Load(path);
            }
            catch (Exception e)
            {
                Log.Error("[BMB] config.xml ilegible: " + e.Message);
                return false;
            }

            XElement root = doc.Root;
            if (root == null || root.Name.LocalName != "BloodMoonBags")
            {
                Log.Error("[BMB] config.xml: raiz distinta de BloodMoonBags");
                return false;
            }

            bool ok = true;
            float radius = FloatAttr(root, "Radius", 50f, 1f, 100f, 50f, ref ok);
            bool bloodMoonOnly = BoolAttr(root, "BloodMoonOnly", true, ref ok);
            bool despawnCorpses = BoolAttr(root, "DespawnCorpsesOnBloodMoon", true, ref ok);
            bool disableIzyGloves = BoolAttr(root, "DisableIzyGloves", true, ref ok);
            WarnUnknown(root, "Radius", "BloodMoonOnly", "DespawnCorpsesOnBloodMoon", "DisableIzyGloves");

            if (!ok)
            {
                Log.Error("[BMB] config.xml invalido; mod inerte");
                return false;
            }

            config = new BagsConfig(radius, bloodMoonOnly, despawnCorpses, disableIzyGloves);
            return true;
        }

        private static void WarnUnknown(XElement element, params string[] known)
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
                    Log.Warning("[BMB] config: atributo desconocido " + a.Name.LocalName + "; ignorado");
                }
            }
            foreach (XElement child in element.Elements())
            {
                Log.Warning("[BMB] config: elemento desconocido <" + child.Name.LocalName + ">; ignorado");
            }
        }

        private static bool BoolAttr(XElement element, string name, bool fallback, ref bool ok)
        {
            XAttribute a = element.Attribute(name);
            if (a == null) return fallback;
            string value = a.Value.Trim();
            if (string.Equals(value, "true", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(value, "false", StringComparison.OrdinalIgnoreCase)) return false;
            Log.Error("[BMB] config: " + name + " no es bool: " + value);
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
                Log.Error("[BMB] config: " + name + " no es numero: " + a.Value);
                ok = false;
                return fallback;
            }
            if (float.IsNaN(value) || float.IsInfinity(value) || value < min || value > max)
            {
                Log.Warning("[BMB] config: " + name + " fuera de rango; usando " +
                    clamped.ToString(CultureInfo.InvariantCulture));
                return clamped;
            }
            return value;
        }
    }
}
