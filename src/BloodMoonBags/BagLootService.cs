using System;
using System.Collections.Generic;
using UnityEngine;

namespace BloodMoonBags
{
    /// <summary>
    /// Generacion autoritativa en servidor del loot de bolsas zPack y entrega en
    /// el cliente que las abre, respetando LootStage, buffs, perks, equipo,
    /// grupo y abundancia del servidor.
    /// </summary>
    internal static class BagLootService
    {
        public static ItemStack[] RollLootForPlayer(EntityPlayer player, BagDef def)
        {
            if (player == null || def == null) return Array.Empty<ItemStack>();
            ConnectionManager connection = SingletonMonoBehaviour<ConnectionManager>.Instance;
            if (connection == null || !connection.IsServer) return Array.Empty<ItemStack>();

            LootContainer lootContainer = LootContainer.GetLootContainer(def.LootListName);
            if (lootContainer == null)
            {
                Log.Error("[BMB] loot container no encontrado: " + def.LootListName);
                return Array.Empty<ItemStack>();
            }

            if (player.isEntityRemote)
            {
                connection.SendPackage(
                    NetPackageManager.GetPackage<NetPackageMinEventFire>().Setup(
                        player.entityId, -1, MinEventTypes.onSelfOpenLootContainer, BlockValue.Air),
                    false, player.entityId);
            }
            // Se dispara tambien en servidor para efectos server-only (ej. SetOverrideLoot).
            player.FireEvent(MinEventTypes.onSelfOpenLootContainer, false);
            lootContainer.ExecuteBuffActions(player.entityId, player);

            int slotCount = lootContainer.size.x * lootContainer.size.y;
            if (slotCount <= 0) slotCount = 18;

            int lootStage = lootContainer.useUnmodifiedLootstage
                ? player.unModifiedGameStage
                : player.GetHighestPartyLootStage(0f, 0f);

            FastTags<TagGroup.Global> entityTags = FastTags<TagGroup.Global>.none;
            EntityClass bagClass = EntityClass.GetEntityClass(def.EntityClassName.GetHashCode());
            if (bagClass != null)
            {
                entityTags = bagClass.Tags;
            }

            GameRandom rand = GameManager.Instance != null && GameManager.Instance.lootManager != null
                ? GameManager.Instance.lootManager.Random
                : player.rand;

            IList<ItemStack> spawned = lootContainer.Spawn(
                rand,
                slotCount,
                lootStage,
                0f,
                player,
                entityTags,
                lootContainer.UniqueItems,
                lootContainer.IgnoreLootProb,
                false);

            player.FireEvent(MinEventTypes.onSelfLootContainer, false);

            if (spawned == null || spawned.Count == 0) return Array.Empty<ItemStack>();
            ItemStack[] result = new ItemStack[spawned.Count];
            for (int i = 0; i < spawned.Count; i++)
            {
                result[i] = spawned[i].Clone();
            }
            return result;
        }

        public static bool HasFreeBackpackSlot(EntityPlayerLocal player)
        {
            if (player == null) return true;
            LocalPlayerUI ui = LocalPlayerUI.GetUIForPlayer(player);
            XUiM_PlayerInventory playerInventory = ui != null && ui.xui != null ? ui.xui.PlayerInventory : null;
            if (playerInventory == null || playerInventory.backpack == null) return true;
            return playerInventory.backpack.SlotCount - playerInventory.backpack.GetUsedSlotCount() > 0;
        }

        public static void DeliverLootToLocalPlayer(EntityPlayerLocal player, ItemStack[] items)
        {
            if (player == null || items == null || items.Length == 0) return;
            LocalPlayerUI ui = LocalPlayerUI.GetUIForPlayer(player);
            XUiM_PlayerInventory playerInventory = ui != null && ui.xui != null ? ui.xui.PlayerInventory : null;
            List<ItemStack> overflow = null;

            for (int i = 0; i < items.Length; i++)
            {
                if (items[i] == null || items[i].IsEmpty()) continue;
                ItemStack itemStack = items[i].Clone();
                if (itemStack.itemValue.HasQuality)
                {
                    itemStack.itemValue.MaxDurabilityModifier = 1f;
                }
                if (playerInventory == null || !playerInventory.AddItem(itemStack))
                {
                    if (!itemStack.IsEmpty() && itemStack.count > 0)
                    {
                        if (overflow == null) overflow = new List<ItemStack>();
                        overflow.Add(itemStack);
                    }
                }
            }

            if (overflow != null && overflow.Count > 0 && player.world != null && player.world.gameManager != null)
            {
                // Agrupa el sobrante en un unico contenedor DroppedLootContainer para
                // evitar explosion fisica de EntityItem sueltos y el limite de 50 por chunk.
                player.world.gameManager.DropContentInLootContainerServer(
                    player.entityId,
                    "DroppedLootContainer",
                    player.GetDropPosition(),
                    overflow.ToArray(),
                    true);
                GameManager.ShowTooltip(player, Localization.Get("xuiInventoryFullForPickup"), string.Empty, "ui_denied");
            }
        }
    }
}
