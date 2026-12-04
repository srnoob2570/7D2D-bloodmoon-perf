using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace BloodMoonBags
{
    /// <summary>
    /// Sustituye la bolsa zPack por un item apilable que se guarda en el cofre
    /// recolector mas cercano y traslada la generacion del loot al servidor cuando
    /// un jugador abre la bolsa.
    /// </summary>
    internal static class BagPatches
    {
        public const string ChestName = "bmpBagCollectorChest";

        private const int ChestUnresolved = -2;
        private const int ChestMissing = -1;

        public static long Collected;
        public static long CorpsesDespawned;

        private static bool _active;
        private static int _chestBlockId = ChestUnresolved;
        private static bool _missingChestLogged;
        private static bool _missingItemLogged;
        private static bool _firstCollectedLogged;

        public static int Install(Harmony harmony, BagsConfig cfg)
        {
            _active = false;
            _chestBlockId = ChestUnresolved;
            _missingChestLogged = false;
            _missingItemLogged = false;
            _firstCollectedLogged = false;

            MethodInfo drop = AccessTools.Method(typeof(Entity), "DropBagServer");
            if (drop == null)
            {
                Log.Error("[BMB] bolsas off: Entity.DropBagServer no encontrado");
                return 0;
            }
            MethodInfo open = AccessTools.Method(typeof(ItemActionOpenLootBundle), "ExecuteInstantAction",
                new Type[] { typeof(EntityAlive), typeof(ItemStack), typeof(bool), typeof(XUiC_ItemStack) });
            if (open == null)
            {
                Log.Error("[BMB] bolsas off: ItemActionOpenLootBundle.ExecuteInstantAction no encontrado");
                return 0;
            }

            try
            {
                MethodInfo dropPrefix = typeof(BagPatches).GetMethod("DropBagPrefix",
                    BindingFlags.Static | BindingFlags.NonPublic);
                if (dropPrefix == null) throw new MissingMethodException("BagPatches.DropBagPrefix");
                harmony.Patch(drop, prefix: new HarmonyMethod(dropPrefix));

                MethodInfo openPrefix = typeof(BagPatches).GetMethod("OpenBagPrefix",
                    BindingFlags.Static | BindingFlags.NonPublic);
                if (openPrefix == null) throw new MissingMethodException("BagPatches.OpenBagPrefix");
                harmony.Patch(open, prefix: new HarmonyMethod(openPrefix));

                int patchCount = 2;
                if (cfg.DespawnCorpsesOnBloodMoon)
                {
                    MethodInfo death = AccessTools.Method(typeof(EntityAlive), "OnEntityDeath");
                    MethodInfo deathPostfix = typeof(BagPatches).GetMethod("OnEntityDeathPostfix",
                        BindingFlags.Static | BindingFlags.NonPublic);
                    if (death == null || deathPostfix == null)
                    {
                        Log.Warning("[BMB] despawn_bm off: EntityAlive.OnEntityDeath no encontrado");
                    }
                    else
                    {
                        harmony.Patch(death, postfix: new HarmonyMethod(deathPostfix));
                        patchCount++;
                    }
                }

                _active = true;
                Log.Out("[BMB] bolsas on radio=" + cfg.Radius.ToString("0.#", CultureInfo.InvariantCulture) +
                    " solo_bm=" + cfg.BloodMoonOnly + " loot=servidor despawn_bm=" + cfg.DespawnCorpsesOnBloodMoon);
                return patchCount;
            }
            catch (Exception e)
            {
                Log.Error("[BMB] bolsas off: " + e.Message);
                return 0;
            }
        }

        private static bool DropBagPrefix(Entity __instance)
        {
            if (!_active) return true;
            EntityAlive alive = __instance as EntityAlive;
            if (alive == null) return true;

            World world = __instance.world;
            if (world == null) return true;
            ConnectionManager connection = SingletonMonoBehaviour<ConnectionManager>.Instance;
            if (connection == null || !connection.IsServer) return true;

            BagsConfig cfg = BagsConfig.Current;
            if (cfg == null) return true;
            if (cfg.BloodMoonOnly && !IsBloodMoonActive(world))
            {
                return true;
            }

            // Misma condicion que la rama zPack vanilla: probabilidad ya tirada.
            if (__instance.lootDropProb == 0f) return true;

            EntityClass entityClass = EntityClass.GetEntityClass(__instance.entityClass);
            if (entityClass == null || entityClass.lootDrops == null || entityClass.lootDrops.Count == 0) return true;

            // Si alguna variante no tiene item, se deja la rama vanilla intacta.
            string[] candidates = new string[entityClass.lootDrops.Count];
            for (int i = 0; i < candidates.Length; i++)
            {
                string className = EntityClass.GetEntityClassName(entityClass.lootDrops[i].entityClass);
                BagDef def;
                if (!BagCatalog.TryGetByEntityClass(className, out def))
                {
                    return true;
                }
                candidates[i] = def.ItemName;
            }

            int chestId = ResolveChestBlock();
            if (chestId == ChestMissing) return true;

            Vector3 pos = __instance.GetPosition();
            TEFeatureStorage storage = FindChest(world, pos, chestId);
            if (storage == null) return true;

            string itemName = candidates.Length == 1
                ? candidates[0]
                : candidates[PickIndex(entityClass.lootDrops, __instance.rand)];

            ItemValue item = ItemClass.GetItem(itemName);
            if (item.type == 0)
            {
                if (!_missingItemLogged)
                {
                    _missingItemLogged = true;
                    Log.Error("[BMB] bolsas: falta el item " + itemName + "; se usa la bolsa vanilla");
                }
                return true;
            }

            // FindChest garantiza un slot vacio, asi que AddItem no puede fallar aqui.
            if (storage.ItemGrid.AddItem(new ItemStack(item, 1)) < 0) return true;

            storage.Parent.SetModified();
            storage.Parent.NotifyListeners();
            Collected++;
            if (!_firstCollectedLogged)
            {
                _firstCollectedLogged = true;
                Log.Out("[BMB] bolsas: primera bolsa recogida en " + storage.Parent.ToWorldPos());
            }
            return false;
        }

        private static bool OpenBagPrefix(ItemActionOpenLootBundle __instance, EntityAlive ent,
            ItemStack stack, bool isHeldItem, XUiC_ItemStack stackController, ref bool __result)
        {
            if (!_active || ent == null || stack == null || stack.itemValue == null) return true;
            ItemClass itemClass = stack.itemValue.ItemClass;
            if (itemClass == null) return true;

            BagDef def;
            if (!BagCatalog.TryGetByItemName(itemClass.Name, out def)) return true;

            EntityPlayer player = ent as EntityPlayer;
            if (player == null) return true;

            EntityPlayerLocal precheckPlayer = player as EntityPlayerLocal;
            if (precheckPlayer != null && !BagLootService.HasFreeBackpackSlot(precheckPlayer))
            {
                // ItemActionEntryUse decrementa el slot antes de ExecuteInstantAction; se restaura si fue abierto por UI.
                if (!isHeldItem && stackController != null && __instance.Consume)
                {
                    RestoreConsumedStack(stackController, stack);
                }
                GameManager.ShowTooltip(precheckPlayer, Localization.Get("xuiInventoryFullForPickup"), string.Empty, "ui_denied");
                __result = true;
                return false;
            }

            ent.MinEventContext.ItemValue = stack.itemValue;
            ent.MinEventContext.ItemValue.FireEvent(MinEventTypes.onSelfPrimaryActionStart, ent.MinEventContext);
            ent.FireEvent(MinEventTypes.onSelfPrimaryActionStart, false);
            if (__instance.soundStart != null)
            {
                ent.PlayOneShot(__instance.soundStart);
            }

            if (__instance.Consume)
            {
                if (isHeldItem)
                {
                    ent.inventory.DecHoldingItem(1);
                }
                else
                {
                    stack.count--;
                }
            }

            ent.MinEventContext.ItemValue = stack.itemValue;
            ent.MinEventContext.ItemValue.FireEvent(MinEventTypes.onSelfPrimaryActionEnd, ent.MinEventContext);
            ent.FireEvent(MinEventTypes.onSelfPrimaryActionEnd, false);

            ConnectionManager connection = SingletonMonoBehaviour<ConnectionManager>.Instance;
            if (connection != null && connection.IsServer)
            {
                ItemStack[] loot = BagLootService.RollLootForPlayer(player, def);
                EntityPlayerLocal localPlayer = player as EntityPlayerLocal;
                if (localPlayer != null)
                {
                    BagLootService.DeliverLootToLocalPlayer(localPlayer, loot);
                }
            }
            else if (connection != null)
            {
                connection.SendToServer(
                    NetPackageManager.GetPackage<NetPackageOpenBagRequest>().Setup(def.Index));
            }

            __result = true;
            return false;
        }

        private static bool IsBloodMoonActive(World world)
        {
            if (world == null) return false;
            AIDirector director = world.aiDirector;
            return director != null && director.BloodMoonComponent != null && director.BloodMoonComponent.BloodMoonActive;
        }

        /// <summary>
        /// Tras otorgar kill/eventos/bolsas en OnEntityDeath, desintegra y marca
        /// para descarga inmediata a enemigos muertos durante la Blood Moon.
        /// </summary>
        private static void OnEntityDeathPostfix(EntityAlive __instance)
        {
            if (!_active || __instance == null || __instance.isEntityRemote) return;
            if (!(__instance is EntityEnemy)) return;

            BagsConfig cfg = BagsConfig.Current;
            if (cfg == null || !cfg.DespawnCorpsesOnBloodMoon) return;

            ConnectionManager connection = SingletonMonoBehaviour<ConnectionManager>.Instance;
            if (connection == null || !connection.IsServer) return;

            if (!IsBloodMoonActive(__instance.world)) return;

            __instance.Disintegrate();
            __instance.MarkToUnload();
            CorpsesDespawned++;
        }

        /// <summary>
        /// Misma eleccion que EntityClass.LootDropPick, pero devolviendo el indice
        /// para poder mapearlo. Los pesos ya vienen normalizados (suman 1). Con un
        /// solo drop no consume RNG.
        /// </summary>
        private static int PickIndex(List<EntityClass.LootDrop> drops, GameRandom rand)
        {
            if (drops.Count == 1) return 0;
            int index = 0;
            float roll = rand.RandomFloat;
            float acc = 0f;
            for (int i = 0; i < drops.Count; i++)
            {
                acc += drops[i].weight;
                if (roll <= acc)
                {
                    index = i;
                    break;
                }
            }
            return index;
        }

        private static int ResolveChestBlock()
        {
            if (_chestBlockId != ChestUnresolved) return _chestBlockId;
            Block block = Block.GetBlockByName(ChestName, true);
            if (block == null)
            {
                _chestBlockId = ChestMissing;
                if (!_missingChestLogged)
                {
                    _missingChestLogged = true;
                    Log.Error("[BMB] bolsas: bloque " + ChestName + " no cargado; se usan bolsas vanilla");
                }
                return _chestBlockId;
            }
            _chestBlockId = block.blockID;
            return _chestBlockId;
        }

        /// <summary>
        /// Cofre cargado mas cercano con hueco. Solo recorre chunks cargados para
        /// no forzar cargas con GetChunkSync durante una muerte.
        /// </summary>
        private static TEFeatureStorage FindChest(World world, Vector3 pos, int chestId)
        {
            ChunkCluster cluster = world.ChunkCache;
            if (cluster == null || cluster.chunks == null) return null;

            float radius = BagsConfig.Current.Radius;
            float radiusSq = radius * radius;
            int minX = World.toChunkXZ(Utils.Fastfloor(pos.x - radius));
            int maxX = World.toChunkXZ(Utils.Fastfloor(pos.x + radius));
            int minZ = World.toChunkXZ(Utils.Fastfloor(pos.z - radius));
            int maxZ = World.toChunkXZ(Utils.Fastfloor(pos.z + radius));

            float bestSq = radiusSq;
            TEFeatureStorage best = null;
            for (int cx = minX; cx <= maxX; cx++)
            {
                for (int cz = minZ; cz <= maxZ; cz++)
                {
                    Chunk chunk;
                    if (!cluster.chunks.dict.TryGetValue(WorldChunkCache.MakeChunkKey(cx, cz), out chunk) || chunk == null) continue;
                    List<TileEntity> tiles = chunk.GetTileEntities().list;
                    for (int i = 0; i < tiles.Count; i++)
                    {
                        TileEntityComposite te = tiles[i] as TileEntityComposite;
                        if (te == null || te.blockValue.type != chestId) continue;
                        float distSq = (te.ToWorldCenterPos() - pos).sqrMagnitude;
                        if (distSq >= bestSq) continue;
                        TEFeatureStorage storage = te.GetFeature<TEFeatureStorage>();
                        if (storage == null || storage.ItemGrid == null) continue;
                        if (!HasEmptySlot(storage.ItemGrid)) continue;
                        bestSq = distSq;
                        best = storage;
                    }
                }
            }
            return best;
        }

        /// <summary>
        /// Un slot vacio basta: despues de elegir la variante, AddItem siempre
        /// encuentra sitio. Si el cofre esta lleno, la bolsa cae como vanilla.
        /// </summary>
        private static void RestoreConsumedStack(XUiC_ItemStack stackController, ItemStack consumed)
        {
            if (stackController == null || consumed == null || consumed.itemValue == null) return;
            ItemStack current = stackController.ItemStack;
            if (current == null || current.IsEmpty())
            {
                stackController.ItemStack = new ItemStack(consumed.itemValue.Clone(), 1);
            }
            else if (current.itemValue.type == consumed.itemValue.type)
            {
                ItemStack restored = current.Clone();
                restored.count += 1;
                stackController.ItemStack = restored;
            }
        }

        private static bool HasEmptySlot(ItemStackGrid grid)
        {
            ItemStack[] items = grid.items;
            for (int i = 0; i < items.Length; i++)
            {
                if (items[i].IsEmpty()) return true;
            }
            return false;
        }
    }
}
