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

        private struct CachedBagItem
        {
            public bool Resolved;
            public int ItemType;
            public int MaxCount;
        }

        private sealed class LootDropEntry
        {
            public readonly BagDef[] Defs;
            public readonly List<EntityClass.LootDrop> Drops;

            public LootDropEntry(BagDef[] defs, List<EntityClass.LootDrop> drops)
            {
                Defs = defs;
                Drops = drops;
            }
        }

        private static bool _active;
        private static int _chestBlockId = ChestUnresolved;
        private static bool _missingChestLogged;
        private static bool _missingItemLogged;
        private static bool _firstCollectedLogged;
        private static World _cachedWorld;
        private static NameIdMapping _cachedBlockMap;
        private static NameIdMapping _cachedItemMap;
        private static readonly Dictionary<int, LootDropEntry> _lootDropCache = new Dictionary<int, LootDropEntry>();
        private static readonly CachedBagItem[] _bagItems = new CachedBagItem[BagCatalog.All.Length];

        public static void ResetRuntimeCaches()
        {
            _chestBlockId = ChestUnresolved;
            _missingChestLogged = false;
            _missingItemLogged = false;
            _cachedWorld = null;
            _cachedBlockMap = null;
            _cachedItemMap = null;
            _lootDropCache.Clear();
            Array.Clear(_bagItems, 0, _bagItems.Length);
        }

        public static int Install(Harmony harmony, BagsConfig cfg)
        {
            _active = false;
            _firstCollectedLogged = false;
            ResetRuntimeCaches();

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
            if (!_active || !(__instance is EntityAlive)) return true;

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

            EnsureWorldCaches(world);

            LootDropEntry dropEntry = ResolveLootDrops(__instance.entityClass);
            if (dropEntry == null) return true;

            int chestId = ResolveChestBlock();
            if (chestId == ChestMissing) return true;

            BagDef chosen = dropEntry.Defs.Length == 1
                ? dropEntry.Defs[0]
                : dropEntry.Defs[PickIndex(dropEntry.Drops, __instance.rand)];

            int itemType;
            int maxCount;
            if (!TryResolveBagItem(chosen, out itemType, out maxCount)) return true;

            Vector3 pos = __instance.GetPosition();
            int targetSlot;
            TEFeatureStorage storage = FindChest(world, pos, chestId, itemType, maxCount, out targetSlot);
            if (storage == null || targetSlot < 0) return true;

            ItemStack[] items = storage.ItemGrid.items;
            if (!items[targetSlot].IsEmpty())
            {
                items[targetSlot].count += 1;
            }
            else
            {
                items[targetSlot].Set(new ItemValue(itemType), 1);
            }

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

        private static void EnsureWorldCaches(World world)
        {
            if (ReferenceEquals(_cachedWorld, world)
                && ReferenceEquals(_cachedBlockMap, Block.nameIdMapping)
                && ReferenceEquals(_cachedItemMap, ItemClass.nameIdMapping))
            {
                return;
            }
            ResetRuntimeCaches();
            _cachedWorld = world;
            _cachedBlockMap = Block.nameIdMapping;
            _cachedItemMap = ItemClass.nameIdMapping;
        }

        private static LootDropEntry ResolveLootDrops(int entityClassId)
        {
            LootDropEntry cached;
            if (_lootDropCache.TryGetValue(entityClassId, out cached))
            {
                return cached;
            }

            EntityClass entityClass = EntityClass.GetEntityClass(entityClassId);
            if (entityClass == null || entityClass.lootDrops == null || entityClass.lootDrops.Count == 0)
            {
                _lootDropCache[entityClassId] = null;
                return null;
            }

            // Si alguna variante no tiene item, se deja la rama vanilla intacta.
            BagDef[] defs = new BagDef[entityClass.lootDrops.Count];
            for (int i = 0; i < defs.Length; i++)
            {
                string className = EntityClass.GetEntityClassName(entityClass.lootDrops[i].entityClass);
                BagDef def;
                if (!BagCatalog.TryGetByEntityClass(className, out def))
                {
                    _lootDropCache[entityClassId] = null;
                    return null;
                }
                defs[i] = def;
            }

            cached = new LootDropEntry(defs, entityClass.lootDrops);
            _lootDropCache[entityClassId] = cached;
            return cached;
        }

        private static bool TryResolveBagItem(BagDef def, out int itemType, out int maxCount)
        {
            CachedBagItem cached = _bagItems[def.Index];
            if (!cached.Resolved)
            {
                ItemClass itemClass = ItemClass.GetItemClass(def.ItemName);
                if (itemClass == null || itemClass.Id == 0)
                {
                    cached = new CachedBagItem { Resolved = true, ItemType = 0, MaxCount = 0 };
                    if (!_missingItemLogged)
                    {
                        _missingItemLogged = true;
                        Log.Error("[BMB] bolsas: falta el item " + def.ItemName + "; se usa la bolsa vanilla");
                    }
                }
                else
                {
                    cached = new CachedBagItem
                    {
                        Resolved = true,
                        ItemType = itemClass.Id,
                        MaxCount = Math.Max(1, itemClass.MaxCount)
                    };
                }
                _bagItems[def.Index] = cached;
            }

            itemType = cached.ItemType;
            maxCount = cached.MaxCount;
            return itemType != 0;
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
        /// Cofre cargado mas cercano con hueco o pila compatible. Recorre chunks en
        /// anillos desde pos usando GetChunkSync (bloqueo de lectura, sin carga desde
        /// disco) para podar por distancia y omitir cofres bloqueados o en descarga.
        /// </summary>
        private static TEFeatureStorage FindChest(World world, Vector3 pos, int chestId,
            int itemType, int maxCount, out int targetSlot)
        {
            targetSlot = -1;
            ChunkCluster cluster = world.ChunkCache;
            if (cluster == null || cluster.chunks == null) return null;

            float radius = BagsConfig.Current.Radius;
            float bestSq = radius * radius;
            int minX = World.toChunkXZ(Utils.Fastfloor(pos.x - radius));
            int maxX = World.toChunkXZ(Utils.Fastfloor(pos.x + radius));
            int minZ = World.toChunkXZ(Utils.Fastfloor(pos.z - radius));
            int maxZ = World.toChunkXZ(Utils.Fastfloor(pos.z + radius));
            int centerX = World.toChunkXZ(Utils.Fastfloor(pos.x));
            int centerZ = World.toChunkXZ(Utils.Fastfloor(pos.z));
            int maxRing = Math.Max(
                Math.Max(centerX - minX, maxX - centerX),
                Math.Max(centerZ - minZ, maxZ - centerZ));

            LockManager lockManager = LockManager.Instance;
            TEFeatureStorage best = null;

            if (centerX >= minX && centerX <= maxX && centerZ >= minZ && centerZ <= maxZ)
            {
                CheckChunk(cluster, lockManager, centerX, centerZ, pos, chestId, itemType, maxCount,
                    ref bestSq, ref best, ref targetSlot);
            }

            for (int ring = 1; ring <= maxRing; ring++)
            {
                float minRingDx = Math.Min(pos.x - (centerX - ring + 1) * 16f, (centerX + ring) * 16f - pos.x);
                float minRingDz = Math.Min(pos.z - (centerZ - ring + 1) * 16f, (centerZ + ring) * 16f - pos.z);
                float minRingDist = Math.Max(0f, Math.Min(minRingDx, minRingDz));
                if (minRingDist * minRingDist >= bestSq) break;

                int xStart = Math.Max(minX, centerX - ring);
                int xEnd = Math.Min(maxX, centerX + ring);
                int zTop = centerZ - ring;
                int zBottom = centerZ + ring;
                if (zTop >= minZ && zTop <= maxZ)
                {
                    for (int cx = xStart; cx <= xEnd; cx++)
                    {
                        CheckChunk(cluster, lockManager, cx, zTop, pos, chestId, itemType, maxCount,
                            ref bestSq, ref best, ref targetSlot);
                    }
                }
                if (zBottom >= minZ && zBottom <= maxZ)
                {
                    for (int cx = xStart; cx <= xEnd; cx++)
                    {
                        CheckChunk(cluster, lockManager, cx, zBottom, pos, chestId, itemType, maxCount,
                            ref bestSq, ref best, ref targetSlot);
                    }
                }

                int zStart = Math.Max(minZ, centerZ - ring + 1);
                int zEnd = Math.Min(maxZ, centerZ + ring - 1);
                int xLeft = centerX - ring;
                int xRight = centerX + ring;
                if (xLeft >= minX && xLeft <= maxX)
                {
                    for (int cz = zStart; cz <= zEnd; cz++)
                    {
                        CheckChunk(cluster, lockManager, xLeft, cz, pos, chestId, itemType, maxCount,
                            ref bestSq, ref best, ref targetSlot);
                    }
                }
                if (xRight >= minX && xRight <= maxX)
                {
                    for (int cz = zStart; cz <= zEnd; cz++)
                    {
                        CheckChunk(cluster, lockManager, xRight, cz, pos, chestId, itemType, maxCount,
                            ref bestSq, ref best, ref targetSlot);
                    }
                }
            }
            return best;
        }

        private static void CheckChunk(ChunkCluster cluster, LockManager lockManager, int cx, int cz,
            Vector3 pos, int chestId, int itemType, int maxCount,
            ref float bestSq, ref TEFeatureStorage best, ref int bestSlot)
        {
            float minChunkX = cx * 16f;
            float maxChunkX = minChunkX + 16f;
            float dx = pos.x < minChunkX ? minChunkX - pos.x : (pos.x > maxChunkX ? pos.x - maxChunkX : 0f);
            float minChunkZ = cz * 16f;
            float maxChunkZ = minChunkZ + 16f;
            float dz = pos.z < minChunkZ ? minChunkZ - pos.z : (pos.z > maxChunkZ ? pos.z - maxChunkZ : 0f);
            if (dx * dx + dz * dz >= bestSq) return;

            Chunk chunk = cluster.GetChunkSync(cx, cz);
            if (chunk == null || chunk.InProgressUnloading) return;

            List<TileEntity> tiles = chunk.GetTileEntities().list;
            for (int i = 0; i < tiles.Count; i++)
            {
                TileEntityComposite te = tiles[i] as TileEntityComposite;
                if (te == null || te.IsRemoving || te.GetChunk() == null || te.blockValue.type != chestId) continue;
                float distSq = (te.ToWorldCenterPos() - pos).sqrMagnitude;
                if (distSq >= bestSq) continue;
                TEFeatureStorage storage = te.GetFeature<TEFeatureStorage>();
                if (storage == null || storage.ItemGrid == null) continue;
                if (te.IsUserAccessing() || (lockManager != null && lockManager.IsLockedServer(storage, 0))) continue;
                int slot = FindTargetSlot(storage.ItemGrid, itemType, maxCount);
                if (slot < 0) continue;
                bestSq = distSq;
                best = storage;
                bestSlot = slot;
            }
        }

        private static int FindTargetSlot(ItemStackGrid grid, int itemType, int maxCount)
        {
            ItemStack[] items = grid.items;
            int firstEmpty = -1;
            for (int i = 0; i < items.Length; i++)
            {
                ItemStack slot = items[i];
                if (slot.itemValue != null && slot.itemValue.type == itemType && slot.count < maxCount)
                {
                    return i;
                }
                if (firstEmpty < 0 && slot.IsEmpty())
                {
                    firstEmpty = i;
                }
            }
            return firstEmpty;
        }

        /// <summary>
        /// Restaura una unidad al slot de UI cuando el precheck rechaza la apertura.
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
    }
}
