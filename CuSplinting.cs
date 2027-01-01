using BepInEx.Logging;
using EFT;
using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// Strapping a splint on. Tarkov is done with one in 3 to 5 seconds, so the straps may take a little longer than that.
    /// </summary>
    internal sealed class CuSplinting : CuHandGame
    {
        /// <summary>Time for the straps after the splint is on and the weapon comes back up.</summary>
        private const float SecondsAfter = 10f;

        private const float ArmWidth = 42f;
        private const float LegWidth = 52f;
        private const float PinchTextSeconds = 1.2f;
        private const float PinchPain = 10f;
        private const float PinchPainLimit = 48f;
        private const string SplintSound = "splint.ogg";
        private const string StrapSound = "stretch.ogg";
        private const string BuckleSound = "miniClick.ogg";

        private readonly CuVitals _vitals;
        private uint[] _openHand;
        private uint[] _closedHand;
        private CuSplint _splint;
        private CuSplintArt _art;
        private EBodyPart _part;
        private float _until;
        private float _pinchedFor;

        protected override uint[] Pixels => _art.Pixels;

        protected override CuHand Hand => _splint.Hand;

        protected override bool Done => _splint.Finished;

        protected override float DoneSeconds => 0.9f;

        internal CuSplinting(CuConfig config, ManualLogSource log, CuVitals vitals) : base(config, log, "Splint")
        {
            _vitals = vitals;
        }

        internal void Begin(EBodyPart part, CuSplintKind kind)
        {
            Drop();
            if (!Config.SplintMinigame.Value || Config.SplintMinutes.Value <= 0f)
            {
                return;
            }

            Start(() =>
            {
                _openHand ??= LoadHand("hand_strap_open.png");
                _closedHand ??= LoadHand("hand_strap_hold.png");
                _part = part;
                bool arm = part == EBodyPart.LeftArm || part == EBodyPart.RightArm;
                _splint = new CuSplint(arm ? ArmWidth : LegWidth, part == EBodyPart.RightArm, Random.Range(0, int.MaxValue));
                _art = new CuSplintArt(arm ? ArmWidth : LegWidth, kind);
                CasualtiesUnescapedPlugin.Soundtrack?.Prepare(SplintSound);
                CasualtiesUnescapedPlugin.Soundtrack?.Prepare(StrapSound);
                CasualtiesUnescapedPlugin.Soundtrack?.Prepare(BuckleSound);
            });
        }

        /// <summary>The splint is used up and holds. The straps still count for a while.</summary>
        internal void Applied()
        {
            _until = Time.time + SecondsAfter;
        }

        /// <summary>Call every frame before <see cref="CuHandGame.Tick"/>.</summary>
        internal void KeepGoing()
        {
            if (!Running || _until <= 0f)
            {
                return;
            }

            if (Time.time < _until)
            {
                Report();
            }
            else
            {
                Drop();
            }
        }

        /// <summary>A hit shakes the hand. With the weapon back up it also ends this, so that you can shoot.</summary>
        internal override void Jolt()
        {
            if (Open && _until > 0f)
            {
                Close();
                return;
            }

            base.Jolt();
        }

        protected override void Forget()
        {
            _splint = null;
            _art = null;
            _until = _pinchedFor = 0f;
        }

        protected override string Play(System.Numerics.Vector2 move, bool pressed, float pain, float awake, float deltaTime)
        {
            switch (_splint.Tick(move, pressed, pain, Config.SurgeryHandShake.Value, awake, deltaTime))
            {
                case CuSplint.Event.Grabbed:
                    PlaySound(StrapSound, 0.25f);
                    break;
                case CuSplint.Event.Threaded:
                    PlaySound(BuckleSound, 0.5f);
                    break;
                case CuSplint.Event.Fastened:
                case CuSplint.Event.Finished:
                    PlaySound(SplintSound, 0.6f);
                    _vitals.Splints.SetPace(_part, _splint.TimeFactor);
                    break;
                case CuSplint.Event.Pinched:
                    _vitals.HurtPart(_part, PinchPain, PinchPainLimit);
                    CuBodyActs.SayPain();
                    _pinchedFor = PinchTextSeconds;
                    break;
            }

            _pinchedFor = Mathf.Max(0f, _pinchedFor - deltaTime);
            _art.Paint(_splint, _splint.Holding ? _closedHand : _openHand, pain, Time.time);
            return _splint.Finished ? _splint.Average > 0.8f ? "Sits tight" : _splint.Average > 0.4f ? "It will hold" : "That is a wobbly splint" :
                _pinchedFor > 0f ? "<color=#FF5040>Too tight</color>" :
                _splint.Threaded ? "Pull down and let go in the <color=#6CC46C>green</color>\n<color=#8A8A8A><b>RMB</b> leave it as it is</color>" :
                "Hold <b>LMB</b> on the ring and pull the strap to its buckle\n<color=#8A8A8A><b>RMB</b> leave it as it is</color>";
        }
    }
}
