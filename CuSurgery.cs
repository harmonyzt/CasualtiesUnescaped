using BepInEx.Logging;
using EFT;
using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>Sewing a wound shut while a surgery kit is in use.</summary>
    internal sealed class CuSurgery : CuHandGame
    {
        /// <summary>Boss medkits are done before you could thread a needle.</summary>
        private const float ShortestOperation = 8f;

        private const float ArmWidth = 84f;
        private const float OtherWidth = 104f;
        private const float TearTextSeconds = 1.2f;
        private const string TearSound = "gore1.ogg";
        private const string GrabSound = "gore2.ogg";
        private const string StitchSound = "miniClick.ogg";

        private uint[] _openHand;
        private uint[] _pinchedHand;
        private CuSuture _suture;
        private CuSutureArt _art;
        private float _tornFor;

        /// <summary>Multiplies what the operation hurts from now on. 1 without sewing.</summary>
        internal float PainFactor => _suture?.PainFactor ?? 1f;

        /// <summary>Multiplies the shock of the whole operation. 1 without sewing.</summary>
        internal float ShockFactor => _suture?.ShockFactor ?? 1f;

        protected override uint[] Pixels => _art.Pixels;

        protected override CuHand Hand => _suture.Hand;

        protected override bool Done => _suture.Finished;

        protected override float DoneSeconds => 0.9f;

        internal CuSurgery(CuConfig config, ManualLogSource log) : base(config, log, "Surgery")
        {
        }

        /// <summary>An operation begins</summary>
        internal void Begin(EBodyPart part, float seconds)
        {
            Drop();
            if (!Config.SurgeryMinigame.Value || seconds < ShortestOperation)
            {
                return;
            }

            Start(() =>
            {
                _openHand ??= LoadHand("hand_open.png");
                _pinchedHand ??= LoadHand("hand_pinch.png");
                bool arm = part == EBodyPart.LeftArm || part == EBodyPart.RightArm;
                _suture = new CuSuture(seconds, part == EBodyPart.RightArm, Random.Range(0, int.MaxValue));
                _art = new CuSutureArt(arm ? ArmWidth : OtherWidth);
                CasualtiesUnescapedPlugin.Soundtrack?.Prepare(TearSound);
                CasualtiesUnescapedPlugin.Soundtrack?.Prepare(GrabSound);
                CasualtiesUnescapedPlugin.Soundtrack?.Prepare(StitchSound);
            });
        }

        /// <summary>The operation is over. Returns how badly it was sewn, 0 to 1.</summary>
        internal float End()
        {
            float mess = _suture?.Mess ?? 0f;
            Drop();
            return mess;
        }

        protected override void Forget()
        {
            _suture = null;
            _art = null;
            _tornFor = 0f;
        }

        protected override string Play(System.Numerics.Vector2 move, bool pressed, float pain, float awake, float deltaTime)
        {
            switch (_suture.Tick(move, pressed, pain, Config.SurgeryHandShake.Value, awake, deltaTime))
            {
                case CuSuture.Event.Grabbed:
                    PlaySound(GrabSound, 0.25f);
                    break;
                case CuSuture.Event.Stitched:
                case CuSuture.Event.Finished:
                    PlaySound(StitchSound, 0.6f);
                    break;
                case CuSuture.Event.Torn:
                    PlaySound(TearSound, 0.7f);
                    CuBodyActs.SayPain();
                    _tornFor = TearTextSeconds;
                    break;
            }

            _tornFor = Mathf.Max(0f, _tornFor - deltaTime);
            _art.Paint(_suture, _suture.Sewing ? _pinchedHand : _openHand, pain, Time.time);
            return _suture.Finished ? _suture.Mess > 0f ? "That will leave a mess" : _suture.Average > 0.8f ? "Clean work" : "It will hold" :
                _tornFor > 0f ? "<color=#FF5040>The thread tore out</color>" :
                "Hold <b>LMB</b> on the ring and follow the dots\n<color=#8A8A8A><b>RMB</b> let the kit do the rest</color>";
        }
    }
}
