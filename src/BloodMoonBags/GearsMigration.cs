using System;
using System.IO;
using System.Text;
using System.Xml.Linq;

namespace BloodMoonBags
{
    /// <summary>
    /// Migracion unica al arrancar: desactiva Enable_IZY_Gloves en Gears/ModSettings.xml
    /// antes de GameAwake para que servidor y clientes compartan el cambio sin pasos manuales.
    /// </summary>
    internal static class GearsMigration
    {
        private const string GearsModName = "Gears";
        private const string CombatSandboxModName = "Combat_Sandbox_FLTR";
        private const string MarkerFileName = ".bmb_izy_gloves_migrated";

        public static void RunIfNeeded(BagsConfig cfg)
        {
            if (cfg == null || !cfg.DisableIzyGloves) return;
            if (!ModManager.ModLoaded(GearsModName) || !ModManager.ModLoaded(CombatSandboxModName)) return;

            string userDataDir;
            try
            {
                userDataDir = GameIO.GetDeviceLocalUserGameDataDir();
            }
            catch (Exception e)
            {
                Log.Warning("[BMB] migracion Gears omitida: " + e.Message);
                return;
            }
            if (string.IsNullOrEmpty(userDataDir)) return;

            string gearsDir = GameIO.GetNormalizedPath(Path.Combine(userDataDir, "Gears"));
            string markerPath = Path.Combine(gearsDir, MarkerFileName);
            if (File.Exists(markerPath)) return;

            string settingsPath = GameIO.GetNormalizedPath(Path.Combine(gearsDir, "ModSettings.xml"));
            try
            {
                Directory.CreateDirectory(gearsDir);

                XDocument doc;
                XElement root;
                if (File.Exists(settingsPath))
                {
                    doc = XDocument.Load(settingsPath);
                    root = doc.Root;
                    if (root == null || root.Name.LocalName != "ModSettings")
                    {
                        Log.Warning("[BMB] migracion Gears omitida: raiz distinta de ModSettings");
                        return;
                    }
                }
                else
                {
                    root = new XElement("ModSettings");
                    doc = new XDocument(root);
                }

                XElement mod = FindOrCreate(root, "Mod", CombatSandboxModName);
                XElement tab = FindOrCreate(mod, "Tab", "WeaponPackSettings");
                XElement category = FindOrCreate(tab, "Category", "GlovesCategory");
                XElement setting = FindOrCreate(category, "Setting", "Enable_IZY_Gloves");

                XAttribute valueAttr = setting.Attribute("value");
                bool alreadyOff = valueAttr != null &&
                    string.Equals(valueAttr.Value.Trim(), "Off", StringComparison.OrdinalIgnoreCase);

                if (!alreadyOff)
                {
                    setting.SetAttributeValue("value", "Off");
                    string tempPath = settingsPath + ".tmp";
                    try
                    {
                        using (StreamWriter writer = new StreamWriter(tempPath, false, new UTF8Encoding(false)))
                        {
                            doc.Save(writer);
                        }
                        if (File.Exists(settingsPath))
                        {
                            File.Replace(tempPath, settingsPath, null);
                        }
                        else
                        {
                            File.Move(tempPath, settingsPath);
                        }
                    }
                    finally
                    {
                        if (File.Exists(tempPath))
                        {
                            try { File.Delete(tempPath); }
                            catch { }
                        }
                    }
                    Log.Out("[BMB] migracion Gears: Combat_Sandbox_FLTR.Enable_IZY_Gloves=Off");
                }

                File.WriteAllText(markerPath, "1\n", new UTF8Encoding(false));
            }
            catch (Exception e)
            {
                Log.Warning("[BMB] migracion Gears omitida: " + e.Message);
            }
        }

        private static XElement FindOrCreate(XElement parent, string elementName, string nameValue)
        {
            foreach (XElement child in parent.Elements(elementName))
            {
                XAttribute attr = child.Attribute("name");
                if (attr != null && string.Equals(attr.Value, nameValue, StringComparison.Ordinal))
                {
                    return child;
                }
            }
            XElement created = new XElement(elementName, new XAttribute("name", nameValue));
            parent.Add(created);
            return created;
        }
    }
}
