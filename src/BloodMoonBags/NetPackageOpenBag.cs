using System;
using UnityEngine.Scripting;

namespace BloodMoonBags
{
    /// <summary>
    /// Peticion cliente->servidor para abrir una bolsa zPack por indice fijo.
    /// El servidor resuelve la lista de loot y genera los items con su RNG y tablas.
    /// </summary>
    [Preserve]
    public class NetPackageOpenBagRequest : NetPackage
    {
        private byte _bagIndex;

        public override NetPackageDirection PackageDirection => NetPackageDirection.ToServer;

        public NetPackageOpenBagRequest Setup(byte bagIndex)
        {
            _bagIndex = bagIndex;
            return this;
        }

        public override void read(PooledBinaryReader _reader)
        {
            _bagIndex = _reader.ReadByte();
        }

        public override void write(PooledBinaryWriter _writer)
        {
            base.write(_writer);
            _writer.Write(_bagIndex);
        }

        public override void ProcessPackage(World _world, GameManager _callbacks)
        {
            if (_world == null) return;
            ConnectionManager connection = SingletonMonoBehaviour<ConnectionManager>.Instance;
            if (connection == null || !connection.IsServer || Sender == null) return;

            BagDef def;
            if (!BagCatalog.TryGetByIndex(_bagIndex, out def))
            {
                Log.Warning("[BMB] peticion invalida de " + Sender.playerName + ": bagIndex=" + _bagIndex);
                return;
            }

            EntityPlayer player = _world.GetEntity(Sender.entityId) as EntityPlayer;
            if (player == null || player.IsDead())
            {
                Log.Warning("[BMB] jugador no valido o muerto en NetPackageOpenBagRequest: id=" + Sender.entityId);
                return;
            }

            ItemStack[] loot = BagLootService.RollLootForPlayer(player, def);
            connection.SendPackage(
                NetPackageManager.GetPackage<NetPackageOpenBagResponse>().Setup(loot),
                false, Sender.entityId);
        }
    }

    /// <summary>
    /// Respuesta servidor->cliente con los ItemStack ya generados en el servidor.
    /// </summary>
    [Preserve]
    public class NetPackageOpenBagResponse : NetPackage
    {
        private ItemStack[] _items;

        public override NetPackageDirection PackageDirection => NetPackageDirection.ToClient;

        public NetPackageOpenBagResponse Setup(ItemStack[] items)
        {
            _items = items ?? Array.Empty<ItemStack>();
            return this;
        }

        public override void read(PooledBinaryReader _reader)
        {
            _items = GameUtils.ReadItemStack(_reader);
        }

        public override void write(PooledBinaryWriter _writer)
        {
            base.write(_writer);
            ItemStack[] items = _items ?? Array.Empty<ItemStack>();
            _writer.Write((ushort)items.Length);
            for (int i = 0; i < items.Length; i++)
            {
                items[i].Write(_writer);
            }
        }

        public override void ProcessPackage(World _world, GameManager _callbacks)
        {
            if (_world == null || _items == null || _items.Length == 0) return;
            LocalPlayerUI ui = LocalPlayerUI.GetUIForPrimaryPlayer();
            EntityPlayerLocal localPlayer = ui != null ? ui.entityPlayer : _world.GetPrimaryPlayer();
            if (localPlayer == null) return;
            BagLootService.DeliverLootToLocalPlayer(localPlayer, _items);
        }
    }
}
