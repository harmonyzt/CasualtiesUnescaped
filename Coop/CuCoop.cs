using System;
using System.Collections.Generic;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using EFT;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using UnityEngine;

namespace CasualtiesUnescaped.Coop
{
    /// <summary>
    /// Keeps what this mod does to a body the same for everyone in a Fika raid
    /// </summary>
    public static class CuCoop
    {
        internal const string FikaGuid = "com.fika.core";

        private const float HelloSeconds = 3f;
        private const int MostHellos = 10;
        private const float SilentPeerSeconds = 45f;
        private const int MostPuddles = 60;

        private sealed class Link
        {
            internal object Peer;
            internal bool SameEffects;
        }

        private static readonly List<Link> Links = new List<Link>();
        private static readonly Dictionary<int, CuRemoteBody> Bodies = new Dictionary<int, CuRemoteBody>();
        private static readonly CuLocalBody Local = new CuLocalBody();

        // Host only: what someone who joins later has to be told.
        private static readonly Dictionary<int, CuMessage> LastPose = new Dictionary<int, CuMessage>();
        private static readonly HashSet<int> Silent = new HashSet<int>();
        private static readonly List<CuMessage> Puddles = new List<CuMessage>();

        private static ICuNetwork _network;
        private static bool _fikaKnown;
        private static bool _fikaLoaded;
        private static bool _linked;
        private static bool _refused;
        private static bool _asked;
        private static int _hellos;
        private static float _nextHello;
        private static bool _sharing;
        private static bool _filterFailed;
        private static bool _resend;
        private static uint _effects;
        private static bool _effectsKnown;
        private static float _silentPeerSince;
        private static bool _warnedPeer;
        private static bool _warnedEffects;
        private static bool _warnedVersion;
        private static bool _failed;

        private static ManualLogSource Log => CasualtiesUnescapedPlugin.LogSource;

        /// <summary>Set by the add-on once it watches every way out of a Fika raid.</summary>
        public static bool RaidHooksReady { get; set; }

        /// <summary>
        /// Set by the add-on while Fika ends the life of a downed player nobody has helped. It calls them alive for that
        /// moment, but they have had their time on the ground.
        /// </summary>
        public static bool BleedingOut { get; set; }

        /// <summary>A Fika raid, or the way to one, with the add-on in place.</summary>
        internal static bool Active => _network != null;

        /// <summary>Someone else's game runs the raid and its bots.</summary>
        internal static bool IsGuest => _network != null && !_network.IsHost;

        /// <summary>The player of this game is only a placeholder.</summary>
        internal static bool IsHeadless => _network != null && _network.IsHeadless;

        /// <summary>
        /// Fika ends its raids in its own way. Without the add-on nothing would stop a dying player from leaving one alive.
        /// </summary>
        internal static bool RaidEndWatched => RaidHooksReady || !FikaLoaded;

        internal static bool FikaLoaded
        {
            get
            {
                if (!_fikaKnown)
                {
                    try
                    {
                        _fikaLoaded = IL2CPPChainloader.Instance.Plugins.ContainsKey(FikaGuid);
                    }
                    catch (Exception)
                    {
                        _fikaLoaded = false;
                    }

                    _fikaKnown = true;
                }

                return _fikaLoaded;
            }
        }

        /// <summary>Fika has made its connection.</summary>
        public static void Connect(ICuNetwork network)
        {
            Disconnect();
            _network = network;
        }

        /// <summary>The connection is gone. Safe to call twice.</summary>
        public static void Disconnect()
        {
            if (_network != null && _sharing)
            {
                SetSharing(false);
            }

            ResetRaid();
            Links.Clear();
            _network = null;
            _linked = false;
            _refused = false;
            _hellos = 0;
            _nextHello = 0f;
            _silentPeerSince = 0f;
            _warnedPeer = false;
            _warnedEffects = false;
            _warnedVersion = false;
            _failed = false;
        }

        /// <summary>A raid begins or ends. The connection can last for several.</summary>
        public static void ResetRaid()
        {
            foreach (CuRemoteBody body in Bodies.Values)
            {
                body.Clear();
            }

            Bodies.Clear();
            LastPose.Clear();
            Silent.Clear();
            Puddles.Clear();
            CuTruce.ClearRemote();
            CuHunters.Reset();
            Local.Reset();
            _asked = false;
        }

        /// <summary>Someone else fired. Their shots do not go through the game's own code here.</summary>
        public static void ReportShot(Player shooter, Ammo ammo, bool suppressed)
        {
            CasualtiesUnescapedPlugin.Vitals?.OnGunshot(shooter, ammo, suppressed);
        }

        /// <summary>
        /// The raid ends for the local player. True when they were dying: they are dead now and it must count as a death.
        /// </summary>
        public static bool EndRaidWhileDying()
        {
            CuDying dying = CasualtiesUnescapedPlugin.Vitals?.Dying;
            return dying != null && dying.OnRaidEnding();
        }

        /// <summary>Null when there is no such player here, or no connection.</summary>
        internal static Player FindPlayer(int id)
        {
            return _network?.Find(id);
        }

        /// <summary>Negative when there is none.</summary>
        internal static int IdOf(Player player)
        {
            return _network == null ? -1 : _network.IdOf(player);
        }

        internal static bool IsRemote(Player player, out CuRemoteBody body)
        {
            foreach (CuRemoteBody candidate in Bodies.Values)
            {
                if (candidate.Is(player))
                {
                    body = candidate;
                    return true;
                }
            }

            body = null;
            return false;
        }

        internal static void Tick()
        {
            if (_network == null || _failed)
            {
                return;
            }

            if (_network.IsHost)
            {
                TickHost();
            }
            else
            {
                TickClient();
            }

            CuVitalsSystem vitals = CasualtiesUnescapedPlugin.Vitals;
            if (_resend && vitals != null)
            {
                _resend = false;
                vitals.ResendEffects();
            }
        }

        private static void TickClient()
        {
            bool inRaid = CasualtiesUnescapedPlugin.Vitals?.LocalPlayer != null;
            bool ask = _linked && inRaid && !_asked;
            if (_refused || (_linked && !ask) || Time.unscaledTime < _nextHello)
            {
                return;
            }

            if (_hellos >= MostHellos)
            {
                _refused = true;
                Warn("the host does not answer. The host needs this mod and its Fika add-on too, nothing is synced now.");
                return;
            }

            if (ask)
            {
                _asked = true;
            }
            else
            {
                _hellos++;
                _nextHello = Time.unscaledTime + HelloSeconds;
            }

            _network.Send(null, Hello(CuMessageKind.Hello, ask).ToBytes(), true);
        }

        private static void TickHost()
        {
            for (int i = Links.Count - 1; i >= 0; i--)
            {
                if (!_network.IsConnected(Links[i].Peer))
                {
                    Links.RemoveAt(i);
                }
            }

            int peers = _network.PeerCount;
            UpdateSharing(peers);
            if (peers <= Links.Count)
            {
                _silentPeerSince = 0f;
                return;
            }

            if (_silentPeerSince <= 0f)
            {
                _silentPeerSince = Time.unscaledTime;
            }
            else if (!_warnedPeer && Time.unscaledTime - _silentPeerSince > SilentPeerSeconds)
            {
                _warnedPeer = true;
                Warn("a connected player does not have this mod and its Fika add-on. They will not see what it does, " + "and effects are not shared with anyone.");
            }
        }

        /// <summary>Fika sends effects to everyone, so one game that does not know them is enough to hold them back.</summary>
        private static void UpdateSharing(int peers)
        {
            int same = 0;
            foreach (Link link in Links)
            {
                same += link.SameEffects ? 1 : 0;
            }

            bool share = peers > 0 && same >= peers;
            if (share == _sharing)
            {
                return;
            }

            SetSharing(share);
            foreach (Link link in Links)
            {
                _network.Send(link.Peer, Hello(CuMessageKind.Welcome, share).ToBytes(), true);
            }
        }

        private static void SetSharing(bool share)
        {
            if (share == _sharing)
            {
                return;
            }

            _sharing = share;
            if (!_network.ShareEffects(EffectNames(), share))
            {
                if (share && !_filterFailed)
                {
                    _filterFailed = true;
                    Log?.LogWarning("Casualties Unescaped: this version of Fika does not let effects through, others will not see yours.");
                }

                return;
            }

            // Fika remembers which effects it held back, so those already there have to start again.
            _resend = share;
        }

        private static CuMessage Hello(CuMessageKind kind, bool flag)
        {
            return new CuMessage
            {
                Kind = kind,
                Mod = CasualtiesUnescapedPlugin.PluginVersion,
                Effects = EffectTable(),
                Flag = flag
            };
        }

        private static string[] EffectNames()
        {
            var names = new List<string>();
            foreach (Type[] group in Effects.CuGroups.All)
            {
                foreach (Type effect in group)
                {
                    names.Add(effect.Name);
                }
            }

            return names.ToArray();
        }

        /// <summary>
        /// Effects travel as numbers that are given out in the order mods register them. The same mods in the same order
        /// give the same result here.
        /// </summary>
        private static uint EffectTable()
        {
            if (_effectsKnown)
            {
                return _effects;
            }

            var lines = new List<string>();
            for (int code = 0; code <= byte.MaxValue; code++)
            {
                if (HealthHelper.EffectTypeCode._byteToType.TryGetValue((byte)code, out string name))
                {
                    lines.Add(code + ":" + name);
                }
            }

            uint hash = CuHash.Start;
            foreach (string line in lines)
            {
                hash = CuHash.Add(hash, line);
            }

            _effects = hash;
            _effectsKnown = true;
            return hash;
        }

        /// <summary>Called by the add-on for every message. Never throws, or Fika would drop what comes after it.</summary>
        public static void Receive(byte[] bytes, object peer)
        {
            if (_network == null)
            {
                return;
            }

            try
            {
                CuMessage message = CuMessage.Read(bytes);
                if (message == null)
                {
                    return;
                }

                if (message.Kind == CuMessageKind.Hello)
                {
                    OnHello(message, peer);
                }
                else if (message.Kind == CuMessageKind.Welcome)
                {
                    OnWelcome(message);
                }
                else if (_network.IsHost)
                {
                    Note(message);
                    Forward(message, bytes, peer);
                    Apply(message);
                }
                else
                {
                    Apply(message);
                }
            }
            catch (Exception exception)
            {
                Fail(exception);
            }
        }

        private static void OnHello(CuMessage hello, object peer)
        {
            if (!_network.IsHost)
            {
                return;
            }

            // Answered in any case, so that the other side stops asking and can tell its player why.
            Link link = Links.Find(known => ReferenceEquals(known.Peer, peer) || known.Peer.Equals(peer));
            if (hello.Version == CuMessage.Protocol && link == null)
            {
                link = new Link
                {
                    Peer = peer
                };
                Links.Add(link);
            }

            if (link != null)
            {
                link.SameEffects = hello.Effects == EffectTable();
                UpdateSharing(_network.PeerCount);
            }

            _network.Send(peer, Hello(CuMessageKind.Welcome, _sharing).ToBytes(), true);
            Compare(hello, "a player");
            if (link != null && hello.Flag)
            {
                TellEverything(peer);
            }
        }

        private static void OnWelcome(CuMessage welcome)
        {
            if (_network.IsHost)
            {
                return;
            }

            Compare(welcome, "the host");
            if (welcome.Version != CuMessage.Protocol)
            {
                _refused = true;
                return;
            }

            _linked = true;
            _hellos = 0;
            SetSharing(welcome.Flag);
        }

        private static void Compare(CuMessage other, string who)
        {
            if (other.Version != CuMessage.Protocol)
            {
                if (!_warnedVersion)
                {
                    _warnedVersion = true;
                    Warn($"{who} has version {other.Mod}, you have {CasualtiesUnescapedPlugin.PluginVersion}. " + "These cannot sync, everyone needs the same version.");
                }
            }
            else if (other.Effects != EffectTable() && !_warnedEffects)
            {
                _warnedEffects = true;
                Warn($"{who} has other mods with health effects than you. Effects are not shared, everything else is.");
            }
        }

        /// <summary>Host: what is going on right now, for someone who has just come in.</summary>
        private static void TellEverything(object peer)
        {
            foreach (CuMessage pose in LastPose.Values)
            {
                _network.Send(peer, pose.ToBytes(), true);
            }

            foreach (int id in Silent)
            {
                _network.Send(peer, new CuMessage
                {
                    Kind = CuMessageKind.Voice,
                    Player = id,
                    Flag = true
                }.ToBytes(), true);
            }

            foreach (CuMessage puddle in Puddles)
            {
                _network.Send(peer, puddle.ToBytes(), true);
            }
        }

        private static void Note(CuMessage message)
        {
            switch (message.Kind)
            {
                case CuMessageKind.Pose:
                    if (!LastPose.TryGetValue(message.Player, out CuMessage known) || known.Limp != message.Limp || (short)(message.Step - known.Step) > 0)
                    {
                        LastPose[message.Player] = message;
                    }

                    break;
                case CuMessageKind.BodyEnd:
                    LastPose.Remove(message.Player);
                    break;
                case CuMessageKind.Voice:
                    if (message.Flag)
                    {
                        Silent.Add(message.Player);
                    }
                    else
                    {
                        Silent.Remove(message.Player);
                    }

                    break;
                case CuMessageKind.Puddle:
                    Puddles.Add(message);
                    if (Puddles.Count > MostPuddles)
                    {
                        Puddles.RemoveAt(0);
                    }

                    break;
            }
        }

        private static void Forward(CuMessage message, byte[] bytes, object from)
        {
            foreach (Link link in Links)
            {
                if (from == null || !link.Peer.Equals(from))
                {
                    _network.Send(link.Peer, bytes, message.MustArrive);
                }
            }
        }

        /// <summary>To everyone else in the raid.</summary>
        internal static void Share(CuMessage message)
        {
            if (_network == null || _failed)
            {
                return;
            }

            try
            {
                if (_network.IsHost)
                {
                    Note(message);
                    Forward(message, message.ToBytes(), null);
                }
                else if (_linked)
                {
                    _network.Send(null, message.ToBytes(), message.MustArrive);
                }
            }
            catch (Exception exception)
            {
                Fail(exception);
            }
        }

        /// <summary>A message about the local player. Costs nothing outside of a Fika raid.</summary>
        internal static void ShareOwn(CuMessage message)
        {
            Player player = _network == null ? null : CasualtiesUnescapedPlugin.Vitals?.LocalPlayer;
            if (player == null)
            {
                return;
            }

            message.Player = _network.IdOf(player);
            if (message.Player >= 0)
            {
                Share(message);
            }
        }

        /// <summary>Plays a sound of your body here, and at your body for the others.</summary>
        internal static void PlayBodySound(string file, float volume)
        {
            CasualtiesUnescapedPlugin.Soundtrack?.PlayCue(file, volume);
            int index = CuSounds.IndexOf(file);
            if (index >= 0)
            {
                ShareOwn(new CuMessage
                {
                    Kind = CuMessageKind.Sound,
                    Sound = (byte)index,
                    Volume = Mathf.Clamp(volume, 0f, 2f)
                });
            }
        }

        internal static void SharePuddle(CuVomitFx.PuddleShape puddle)
        {
            ShareOwn(new CuMessage
            {
                Kind = CuMessageKind.Puddle,
                Blood = puddle.Blood,
                Point = new CuVector(puddle.Center.x, puddle.Center.y, puddle.Center.z),
                Half = puddle.Half,
                Angle = puddle.Turn,
                Look = (byte)puddle.Look
            });
        }

        private static void Apply(CuMessage message)
        {
            // Also for a host without a screen: that is where the bots are.
            if (message.Kind == CuMessageKind.Truce)
            {
                if (_network.IsHost)
                {
                    CuTruce.SetRemote(message.Player, message.Flag);
                }

                return;
            }

            bool visuals = !_network.IsHeadless;
            bool body = message.Kind == CuMessageKind.Pose || message.Kind == CuMessageKind.BodyEnd;
            if (!body && !visuals)
            {
                return;
            }

            CuVitalsSystem vitals = CasualtiesUnescapedPlugin.Vitals;
            Player local = vitals?.LocalPlayer;
            if (message.Kind == CuMessageKind.Horror)
            {
                if (!_network.IsHost && local != null && _network.IdOf(local) == message.Player)
                {
                    CuHunters.SetFromHost(message.Flag);
                }

                return;
            }

            if (local != null && _network.IdOf(local) == message.Player)
            {
                return;
            }

            if (message.Kind == CuMessageKind.Sound)
            {
                PlayRemote(message);
                return;
            }

            // Nothing to lay a puddle on before the raid is there. Everything is sent again on arrival.
            if (message.Kind == CuMessageKind.Puddle && local == null)
            {
                return;
            }

            if (!Bodies.TryGetValue(message.Player, out CuRemoteBody remote))
            {
                remote = new CuRemoteBody(message.Player, Log);
                Bodies[message.Player] = remote;
            }

            bool visible = CasualtiesUnescapedPlugin.Settings.VisibleVomit.Value;
            switch (message.Kind)
            {
                case CuMessageKind.Pose:
                    remote.OnPose(message);
                    break;
                case CuMessageKind.BodyEnd:
                    remote.OnBodyEnd(message.Limp);
                    break;
                case CuMessageKind.Voice:
                    remote.OnVoice(message.Flag);
                    break;
                case CuMessageKind.VomitSoon:
                    remote.OnVomitSoon(message.Blood);
                    break;
                case CuMessageKind.Vomit when visible:
                    remote.OnVomit(message.Blood, message.OwnPuddle);
                    break;
                case CuMessageKind.VomitStop:
                    remote.OnVomitStop();
                    break;
                case CuMessageKind.Puddle when visible:
                    remote.OnPuddle(message);
                    break;
            }
        }

        private static void PlayRemote(CuMessage message)
        {
            Player player = _network.Find(message.Player);
            if (player != null && message.Sound < CuSounds.Shared.Length)
            {
                CasualtiesUnescapedPlugin.Soundtrack?.PlayAt(CuSounds.Shared[message.Sound], message.Volume, CuRemoteBody.SoundPlace(player, CuSounds.FromMouth(message.Sound)));
            }
        }

        /// <summary>After the local body: sends it, and lays out everyone else's.</summary>
        internal static void LateTick()
        {
            if (_network == null || _failed)
            {
                return;
            }

            try
            {
                CuVitalsSystem vitals = CasualtiesUnescapedPlugin.Vitals;
                Player player = vitals?.LocalPlayer;
                int id = player == null ? -1 : _network.IdOf(player);
                if (id >= 0)
                {
                    Local.Tick(id, player, vitals.IsBodyLimp, vitals.IsVoiceSilent, vitals.Dying.BotsIgnore);
                }

                bool visuals = !_network.IsHeadless;
                foreach (CuRemoteBody body in Bodies.Values)
                {
                    body.LateTick(_network, visuals);
                }
            }
            catch (Exception exception)
            {
                Fail(exception);
            }
        }

        /// <summary>Everyone gets their body back, and nothing is synced until the next connection.</summary>
        internal static void Fail(Exception exception)
        {
            if (_failed)
            {
                return;
            }

            _failed = true;
            Log?.LogError($"Casualties Unescaped: the Fika sync failed and is off for this raid: {exception}");
            try
            {
                ResetRaid();
            }
            catch (Exception second)
            {
                Log?.LogError($"Casualties Unescaped: cleaning up the Fika sync failed: {second}");
            }
        }

        private static void Warn(string text)
        {
            Log?.LogWarning("Casualties Unescaped: " + text);
            if (!IsHeadless)
            {
                _network.Warn("Casualties Unescaped: " + text);
            }
        }
    }
}
