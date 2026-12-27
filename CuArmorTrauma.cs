using System.Collections.Generic;
using BepInEx.Unity.IL2CPP;
using EFT;
using EFT.Ballistics;
using EFT.InventoryLogic;
using EFTEffectManager;
using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// Behind-armour blunt trauma: the armour stops the bullet, your body still takes the blow. C:U has no bullets,
    /// so the blow becomes the force of its Limb.ImpactDamage, and pain, adrenaline and internal bleeding are its
    /// shares of that force. It never takes health: Tarkov's own blunt damage already does.
    /// <para>
    /// Tarkov itself shakes and blurs the view when a helmet stops a bullet, so none of that is repeated here.
    /// </para>
    /// </summary>
    internal sealed class CuArmorTrauma
    {
        private const string ConcussionModGuid = "com.harmonyzt.BringBackConcussion";

        // A 5.56 rifle round is 1.5 of C:U's jumps. The force grows with the root of the energy, like speed.
        private const float RifleEnergy = 1700f;
        private const float RifleForce = 40f;
        private const float Jump = 26f;
        private const float LeastForce = 8f;

        // Hits this close together are one blow, for example the pellets of one shell.
        private const float GatherSeconds = 0.05f;

        // C:U's shares.
        private const float PainShare = 0.4f;
        private const float AdrenalineShare = 0.075f;
        private const float InsideShare = 0.22f;
        private const float InsideChance = 0.66f;

        /// <summary>C:U takes 1.6. A helmet's padding is there for exactly this, so half.</summary>
        private const float DazeShare = 0.8f;

        private const float PainLimit = 66f;
        private const float TraumaShare = 0.7f;
        private const float LimbTraumaShare = 0.35f;
        private const float FadePerSecond = 0.22f;
        private const float FadePause = 10f;
        private const float AcheFrom = 10f;
        private const float AcheShare = 0.3f;

        private const float StaminaShare = 0.005f;
        private const float MostStamina = 0.45f;
        private const float WindedSecondsShare = 0.25f;
        private const float MostWinded = 20f;
        private const float WindedStaminaPerSecond = 0.025f;
        private const float WindedBreath = 45f;
        private const float WindedFade = 5f;

        /// <summary>The worst tier. From here on every further blow to the chest can break ribs.</summary>
        internal const float Battered = 65f;

        private const float CoughForce = 35f;
        private const float RingForce = 20f;
        private const float LongRingForce = 45f;
        private const float HearingShare = 0.15f;

        private struct Blow
        {
            internal float Energy;
            internal float Through;
            internal float Blunt;
            internal float Due;
        }

        private readonly CuConfig _config;
        private readonly CuVitals _vitals;
        private readonly CuConsciousness _mind;
        private readonly CuFall _ears;
        private readonly Dictionary<EBodyPart, Blow> _blows = new Dictionary<EBodyPart, Blow>();
        private readonly List<EBodyPart> _ready = new List<EBodyPart>();

        // The stopped hit that Tarkov is working on right now.
        private bool _noted;
        private int _notedFrame;
        private Player _player;
        private EBodyPart _notedPart;
        private float _notedAbsorbed;
        private float _notedPenetration;
        private AmmoTemplate _notedAmmo;

        private float _body;
        private float _head;
        private float _pause;
        private float _winded;
        private int _coughs;
        private float _nextCough;

        /// <summary>0 to 100, the worse of body and head.</summary>
        internal float Level => Mathf.Max(_body, _head);

        internal bool HeadWorse => _head > _body;

        internal bool Winded => _winded > 0f;

        /// <summary>Taken from the breathing rate, 0 to 100, while the wind is knocked out of you.</summary>
        internal float BreathLoss => WindedBreath * Mathf.Clamp01(_winded / WindedFade);

        internal float ChestAche => Mathf.Max(0f, _body - AcheFrom) * AcheShare;

        internal float HeadAche => Mathf.Max(0f, _head - AcheFrom) * AcheShare;

        internal CuArmorTrauma(CuConfig config, CuVitals vitals, CuConsciousness mind, CuFall ears)
        {
            _config = config;
            _vitals = vitals;
            _mind = mind;
            _ears = ears;
        }

        internal void Reset()
        {
            _blows.Clear();
            _noted = false;
            _notedAmmo = null;
            _player = null;
            _body = _head = _pause = _winded = 0f;
            _coughs = 0;
            _nextCough = 0f;
        }

        /// <summary>Armour has stopped this one. Tarkov deals the damage right after, and <see cref="OnHit"/> follows.</summary>
        internal void Note(DamageInfo damage, EBodyPart part)
        {
            _noted = true;
            _notedFrame = Time.frameCount;
            _notedPart = part;
            _notedAbsorbed = damage.DidArmorDamage;
            _notedPenetration = damage.PenetrationPower;
            _notedAmmo = damage.DamageType == EDamageType.GrenadeFragment
                ? null
                : damage.Weapon?.TryCast<Weapon>()?.CurrentAmmoTemplate;
        }

        /// <returns>True when armour stopped this one.</returns>
        internal bool OnHit(HitInfo hit)
        {
            if (!_noted || hit.BodyPart != _notedPart || _notedFrame != Time.frameCount)
            {
                _noted = false;
                return false;
            }

            _noted = false;
            _player = hit.Player;
            float blunt = Mathf.Max(0f, hit.Damage);
            float absorbed = Mathf.Max(0f, hit.Absorbed > 0f ? hit.Absorbed : _notedAbsorbed);
            float energy = Energy(blunt, absorbed, hit.DamageType);

            // Soft armour passes on more than a plate.
            float share = absorbed > 0f ? blunt / (blunt + absorbed) : 0.2f;
            float through = Mathf.Clamp(0.6f + 2f * share, 0.6f, 1.4f);
            if (hit.Material == MaterialType.HelmetRicochet)
            {
                through *= 0.5f;
            }

            if (!_blows.TryGetValue(hit.BodyPart, out Blow blow))
            {
                blow.Due = Time.time + GatherSeconds;
            }

            blow.Energy += energy;
            blow.Through = Mathf.Max(blow.Through, through);
            blow.Blunt += blunt;
            _blows[hit.BodyPart] = blow;
            return true;
        }

        /// <summary>In joules, where it hit you. The damage left tells how much speed the bullet had left.</summary>
        private float Energy(float blunt, float absorbed, EDamageType type)
        {
            float total = blunt + absorbed;
            AmmoTemplate ammo = _notedAmmo;
            _notedAmmo = null;
            if (ammo != null && ammo.Damage > 0)
            {
                float muzzle = 0.0005f * ammo.BulletMassGram * ammo.InitialSpeed * ammo.InitialSpeed;

                // The mass of buckshot is a placeholder in Tarkov's data.
                if (muzzle > 50f)
                {
                    float left = absorbed > 0f ? Mathf.Clamp(total / ammo.Damage, 0.3f, 1.1f) : 1f;
                    return muzzle * left * left;
                }
            }

            float guess = 25f * total * (0.4f + _notedPenetration * 0.02f);
            return type == EDamageType.GrenadeFragment ? Mathf.Min(guess, 250f) : guess;
        }

        /// <summary>Call every frame while alive.</summary>
        /// <param name="able">False while dying, in a last stand or at the start of a raid: blows are forgotten.</param>
        internal void Tick(bool able, bool conscious, float deltaTime)
        {
            if (!able)
            {
                _blows.Clear();
                _winded = 0f;
                _coughs = 0;
            }

            _ready.Clear();
            foreach (KeyValuePair<EBodyPart, Blow> pair in _blows)
            {
                if (Time.time >= pair.Value.Due)
                {
                    _ready.Add(pair.Key);
                }
            }

            foreach (EBodyPart part in _ready)
            {
                Blow blow = _blows[part];
                _blows.Remove(part);
                Strike(part, blow);
            }

            if (_pause > 0f)
            {
                _pause -= deltaTime;
            }
            else
            {
                _body = Mathf.Max(0f, _body - FadePerSecond * deltaTime);
                _head = Mathf.Max(0f, _head - FadePerSecond * deltaTime);
            }

            if (_winded > 0f)
            {
                _winded = Mathf.Max(0f, _winded - deltaTime);
                _vitals.WantedStaminaLoss += WindedStaminaPerSecond * deltaTime;
            }

            if (_coughs > 0 && conscious && Time.time >= _nextCough)
            {
                _coughs--;
                _nextCough = Time.time + UnityEngine.Random.Range(4f, 9f);
                CuBodyActs.SayCough();
            }
        }

        private void Strike(EBodyPart part, Blow blow)
        {
            float force = RifleForce * Mathf.Sqrt(blow.Energy / RifleEnergy) * blow.Through * _config.ArmorTrauma.Value;
            if (force < LeastForce)
            {
                return;
            }

            bool head = part == EBodyPart.Head;
            bool body = part == EBodyPart.Chest || part == EBodyPart.Stomach;
            _pause = FadePause;
            _vitals.HurtPart(part, force * PainShare, PainLimit);
            _vitals.AddAdrenaline(force * AdrenalineShare);
            if (head)
            {
                _head = Stack(_head, force * TraumaShare);
                StrikeHead(force, blow.Blunt);
            }
            else
            {
                _body = Stack(_body, force * (body ? TraumaShare : LimbTraumaShare));
            }

            if (body)
            {
                _vitals.Bones.OnBlow(part, force, _body >= Battered, _vitals, _config);
                _vitals.WantedStaminaLoss += Mathf.Min(MostStamina, force * StaminaShare);
                _winded = Mathf.Max(_winded, Mathf.Min(MostWinded, force * WindedSecondsShare));
                if (force >= CoughForce)
                {
                    _coughs = Mathf.Max(_coughs, force >= Jump * 2f ? 3 : 2);
                    _nextCough = Mathf.Max(_nextCough, Time.time + UnityEngine.Random.Range(1f, 2.5f));
                }

                if (force > Jump * 2f && UnityEngine.Random.value < InsideChance)
                {
                    _vitals.HurtInside(force * InsideShare);
                }
            }
        }

        private void StrikeHead(float force, float blunt)
        {
            // Every hit to the head already takes 1.6 times its damage, so only what is missing.
            _mind.Knock(force * DazeShare - blunt * 1.6f);
            _vitals.Skull.Jolt(force, _config);
            float ears = CuHearing.HasHeadset(_player) ? 1f - _config.HeadsetProtection.Value * 0.5f : 1f;
            _vitals.AddNoise(force * HearingShare * ears, 0f);
            if (force >= RingForce && !HasConcussionMod())
            {
                _ears.Ring(force >= LongRingForce);
            }
        }

        /// <summary>Repeated hits add up, each a little less.</summary>
        private static float Stack(float level, float added)
        {
            return Mathf.Min(100f, level + added * (1f - level / 150f));
        }

        /// <summary>Bring Back Concussion has a ringing of its own for the same hit.</summary>
        private static bool HasConcussionMod()
        {
            return IL2CPPChainloader.Instance.Plugins.ContainsKey(ConcussionModGuid);
        }
    }
}
