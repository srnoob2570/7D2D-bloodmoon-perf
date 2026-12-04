using System.Collections.Generic;

namespace BloodMoonBags
{
    /// <summary>
    /// Definicion unica de las 9 variantes zPack: mapea clase de entidad bolsa,
    /// item apilable y lista de loot sin depender de parametros enviados por el cliente.
    /// </summary>
    internal sealed class BagDef
    {
        public readonly byte Index;
        public readonly string EntityClassName;
        public readonly string ItemName;
        public readonly string LootListName;

        public BagDef(byte index, string entityClassName, string itemName, string lootListName)
        {
            Index = index;
            EntityClassName = entityClassName;
            ItemName = itemName;
            LootListName = lootListName;
        }
    }

    internal static class BagCatalog
    {
        public static readonly BagDef[] All = new BagDef[]
        {
            new BagDef(0, "EntityLootContainerRegular", "bmpBagReg", "zPackReg"),
            new BagDef(1, "EntityLootContainerNurse", "bmpBagNurse", "zPackNurse"),
            new BagDef(2, "EntityLootContainerLab", "bmpBagLab", "zPackLab"),
            new BagDef(3, "EntityLootContainerUtility", "bmpBagUtility", "zPackUtility"),
            new BagDef(4, "EntityLootContainerSoldier", "bmpBagSoldier", "zPackSoldier"),
            new BagDef(5, "EntityLootContainerThug", "bmpBagThug", "zPackThug"),
            new BagDef(6, "EntityLootContainerStrong", "bmpBagStrong", "zPackStrong"),
            new BagDef(7, "EntityLootContainerBoss", "bmpBagBoss", "zPackBoss"),
            new BagDef(8, "EntityLootContainerPlague", "bmpBagPlague", "zPackPlague")
        };

        private static readonly Dictionary<string, BagDef> ByEntityClass;
        private static readonly Dictionary<string, BagDef> ByItemName;

        static BagCatalog()
        {
            ByEntityClass = new Dictionary<string, BagDef>(All.Length);
            ByItemName = new Dictionary<string, BagDef>(All.Length);
            for (int i = 0; i < All.Length; i++)
            {
                BagDef def = All[i];
                ByEntityClass[def.EntityClassName] = def;
                ByItemName[def.ItemName] = def;
            }
        }

        public static bool TryGetByEntityClass(string entityClassName, out BagDef def)
        {
            if (string.IsNullOrEmpty(entityClassName))
            {
                def = null;
                return false;
            }
            return ByEntityClass.TryGetValue(entityClassName, out def);
        }

        public static bool TryGetByItemName(string itemName, out BagDef def)
        {
            if (string.IsNullOrEmpty(itemName))
            {
                def = null;
                return false;
            }
            return ByItemName.TryGetValue(itemName, out def);
        }

        public static bool TryGetByIndex(byte index, out BagDef def)
        {
            if (index >= All.Length)
            {
                def = null;
                return false;
            }
            def = All[index];
            return true;
        }
    }
}
