using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using CasualtiesUnescaped.Coop;
using EFT;
using EFT.Communications;
using Fika.Core.Main.Players;
using Fika.Core.Main.Utils;
using Fika.Core.Modding;
using Fika.Core.Modding.Events;
using Fika.Core.Networking;
using Fika.Core.Networking.LiteNetLib;
using HarmonyLib;

namespace CasualtiesUnescaped.Fika
{
    [BepInPlugin(PluginGuid, "Casualties Unescaped Fika Sync", "1.0.0")]
    [BepInDependency("com.harmonyzt.casualtiesunescaped")]
    [BepInDependency("com.fika.core")]
    public sealed class CuFikaPlugin : BasePlugin, ICuNetwork
    {
        internal const string PluginGuid = "com.harmonyzt.casualtiesunescaped.fika";

        private IFikaNetworkManager _manager;
        private HashSet<string> _filter;
        private bool _filterRead;

        internal static ManualLogSource LogSource { get; private set; }

        public bool IsHost => FikaBackendUtils.IsServer;

        public bool IsHeadless => FikaBackendUtils.IsHeadless;

        public int PeerCount => _manager is FikaServer server && server.NetServer != null ? server.NetServer.ConnectedPeersCount : 0;

        public override void Load()
        {
            LogSource = Log;
            FikaEventDispatcher.SubscribeEvent<FikaNetworkManagerCreatedEvent>(OnCreated);
            FikaEventDispatcher.SubscribeEvent<FikaNetworkManagerDestroyedEvent>(OnDestroyed);
            FikaEventDispatcher.SubscribeEvent<GameWorldStartedEvent>(OnWorldStarted);
            FikaEventDispatcher.SubscribeEvent<FikaGameEndedEvent>(OnGameEnded);

            var harmony = new Harmony(PluginGuid);
            Install(harmony, typeof(ObservedShotPatch));
            bool stop = Install(harmony, typeof(RaidStopPatch));
            bool extract = Install(harmony, typeof(ExtractPatch));
            bool bleedOut = Install(harmony, typeof(BleedOutPatch));
            CuCoop.RaidHooksReady = stop && extract && bleedOut;
            if (!CuCoop.RaidHooksReady)
            {
                Log.LogWarning("Casualties Unescaped: the end of a Fika raid or life cannot be watched, so deadly damage kills at once.");
            }
        }

        private bool Install(Harmony harmony, Type patch)
        {
            try
            {
                harmony.CreateClassProcessor(patch).Patch();
                return true;
            }
            catch (Exception exception)
            {
                Log.LogError($"Casualties Unescaped: could not install {patch.Name}, is this another version of Fika? {exception}");
                return false;
            }
        }

        private void OnCreated(FikaNetworkManagerCreatedEvent created)
        {
            _manager = created.Manager;
            _manager.RegisterPacket<CuPacket, NetPeer>(OnPacket);
            CuCoop.Connect(this);
        }

        private void OnDestroyed(FikaNetworkManagerDestroyedEvent destroyed)
        {
            CuCoop.Disconnect();
            _manager = null;
        }

        private void OnWorldStarted(GameWorldStartedEvent started)
        {
            CuCoop.ResetRaid();
        }

        private void OnGameEnded(FikaGameEndedEvent ended)
        {
            CuCoop.ResetRaid();
        }

        private static void OnPacket(CuPacket packet, NetPeer peer)
        {
            CuCoop.Receive(packet.Data, peer);
        }

        public int IdOf(Player player)
        {
            FikaPlayer fika = AsFika(player);
            return fika == null ? -1 : fika.NetId;
        }

        public Player Find(int id)
        {
            var handler = _manager?.CoopHandler;
            return handler != null && handler.Players != null && handler.Players.TryGetValue(id, out FikaPlayer player) && player != null
                ? player
                : null;
        }

        public bool IsDowned(Player player)
        {
            FikaPlayer fika = AsFika(player);
            return fika != null && fika.Downed;
        }

        private static FikaPlayer AsFika(Player player)
        {
            return player == null ? null : player as FikaPlayer ?? player.TryCast<FikaPlayer>();
        }

        public bool IsConnected(object peer)
        {
            return peer is NetPeer known && known.ConnectionState == ConnectionState.Connected;
        }

        public void Send(object peer, byte[] message, bool reliable)
        {
            if (_manager == null)
            {
                return;
            }

            var packet = new CuPacket { Data = message };
            DeliveryMethod method = reliable ? DeliveryMethod.ReliableOrdered : DeliveryMethod.Unreliable;
            if (!IsHost)
            {
                // Not a broadcast: the host passes it on itself, only to those who know what it is.
                _manager.SendData(ref packet, method);
            }
            else if (peer is NetPeer to)
            {
                _manager.SendDataToPeer(ref packet, method, to);
            }
        }

        /// <summary>
        /// Fika only sends effects that Tarkov itself has a network class for. Effects Manager Framework gives ours one too,
        /// but Fika's list is made from the game's classes alone, so the names are added to it.
        /// </summary>
        public bool ShareEffects(string[] names, bool share)
        {
            if (!_filterRead)
            {
                _filterRead = true;
                try
                {
                    _filter = typeof(ObservedEffectSync).GetField("_networkEffects", BindingFlags.Static | BindingFlags.NonPublic)
                        ?.GetValue(null) as HashSet<string>;
                }
                catch (Exception exception)
                {
                    Log.LogError($"Casualties Unescaped: reading Fika's list of effects failed: {exception}");
                }
            }

            if (_filter == null)
            {
                return false;
            }

            foreach (string name in names)
            {
                if (share)
                {
                    _filter.Add(name);
                }
                else
                {
                    _filter.Remove(name);
                }
            }

            return true;
        }

        public void Warn(string text)
        {
            try
            {
                NotificationManager.DisplayWarningNotification(text, ENotificationDurationType.Long);
            }
            catch (Exception exception)
            {
                Log.LogWarning($"Casualties Unescaped: could not show a notification: {exception.Message}");
            }
        }
    }
}
