using System;
using System.IO;
using BepInEx.Logging;
using EFT.CameraControl;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.Rendering;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// Casualties: Unknown's full-screen effects, drawn over the raid camera.
    /// Call Tick every frame on the main thread. Nothing is drawn while everything is healthy.
    /// </summary>
    internal sealed class CuScreenFx : IDisposable
    {
        private const CameraEvent DrawPoint = CameraEvent.AfterHaloAndLensFlares;
        private const float FadeSpeed = 1f;
        private const float SleepBlack = 0.965f;

        private static readonly int TempId = Shader.PropertyToID("_CuScreenFxTemp");
        private static readonly int PainId = Shader.PropertyToID("_Pain");
        private static readonly int PainWarpId = Shader.PropertyToID("_PainWarp");
        private static readonly int InsanityId = Shader.PropertyToID("_Insanity");
        private static readonly int FrostId = Shader.PropertyToID("_Frost");
        private static readonly int HeatId = Shader.PropertyToID("_Heat");
        private static readonly int SicknessId = Shader.PropertyToID("_Sickness");
        private static readonly int BlurId = Shader.PropertyToID("_Blur");
        private static readonly int BlackId = Shader.PropertyToID("_Black");
        private static readonly int EyesClosedId = Shader.PropertyToID("_EyesClosed");
        private static readonly int StrengthId = Shader.PropertyToID("_Strength");
        private static readonly int TimeId = Shader.PropertyToID("_CuTime");
        private static readonly int ScreenId = Shader.PropertyToID("_CuScreen");

        private static readonly int DamageId = Shader.PropertyToID("_Damage");
        private static readonly int AberrationId = Shader.PropertyToID("_Aberration");
        private static readonly int DistortId = Shader.PropertyToID("_Distort");
        private static readonly int DimId = Shader.PropertyToID("_Dim");
        private static readonly int SaturationId = Shader.PropertyToID("_Saturation");

        private static readonly int BlindId = Shader.PropertyToID("_Blind");
        private static readonly int SightId = Shader.PropertyToID("_Sight");
        private static readonly int LensId = Shader.PropertyToID("_CuLens");
        private static readonly int DirtId = Shader.PropertyToID("_Dirt");
        private static readonly int DoubleId = Shader.PropertyToID("_Double");
        private static readonly int LostSideId = Shader.PropertyToID("_LostSide");
        private static readonly int HalfBlindId = Shader.PropertyToID("_HalfBlind");

        // The passes of the shader. Without a number Unity would draw all of them.
        private const int MainPass = 0;
        private const int DamagedPass = 1;
        private const int DruggedPass = 2;
        private const int BlindPass = 3;
        private const int DirtPass = 4;
        private const int DoublePass = 5;
        private const int HalfBlindPass = 6;

        // C:U's saturation on hard stimulants, and how fast it comes and goes.
        private const float LoudColours = 4f;
        private const float LoudPerSecond = 0.05f;

        // C:U takes 70% of the colour away from the hollow.
        private const float HollowColours = 0.3f;
        private const float HollowPerSecond = 0.35f;

        private readonly ManualLogSource _log;
        private AssetBundle _bundle;
        private Material _material;
        private CommandBuffer _commands;
        private Camera _camera;
        private const float BlinkBlack = 0.85f;

        private float _strength, _pain, _mood, _frost, _heat, _sickness, _blur, _beat, _black, _eyesClosed;

        // Optional inputs. The defaults are healthy, so these effects stay off until something sets them.
        /// <summary>Body temperature in C. Ice shows below 34, heat above 38.5.</summary>
        internal float Temperature = 37f;

        /// <summary>0 to 100.</summary>
        internal float Sickness;

        /// <summary>100 is fully awake. Lower blurs the view, and below 70 it also darkens.</summary>
        internal float Consciousness = 100f;

        /// <summary>0 is awake, 1 is asleep or knocked out.</summary>
        internal float Sleep;

        /// <summary>C:U's opiate reception: above zero drugged, below zero in withdrawal.</summary>
        internal float Opioid;

        /// <summary>On hard stimulants. Colours slowly get louder.</summary>
        internal bool Stimulated;

        /// <summary>Hollow: most of the colour is gone.</summary>
        internal bool Hollow;

        /// <summary>100 is healthy. Lower doubles the view, shifts and splits its colours and stains it.</summary>
        internal float Brain = 100f;

        /// <summary>0 to 1, how much of the brain damage look is shown.</summary>
        internal float BrainVision = 1f;

        /// <summary>The low mood look begins below this and is complete at -100.</summary>
        internal float LowMoodStart = -40f;

        /// <summary>Both eyes gone: only what is close can be made out.</summary>
        internal bool Blind;

        /// <summary>One eye gone: -1 the left, 1 the right, 0 none.</summary>
        internal int LostEye;

        /// <summary>Metres until it is black for the blind.</summary>
        internal float BlindRange = 15f;

        /// <summary>0 to 1, dirt thrown onto the lens by a blast. Whoever sets it also fades it.</summary>
        internal float Dirt;

        /// <summary>0 to 1, how far a drunk sees two of everything. Whoever sets it also fades it.</summary>
        internal float DoubleVision;

        /// <summary>Left and right are swapped. Works at any effect strength.</summary>
        internal bool Mirror;

        // The picture is zoomed in by this share of its size on each side, so that shaking never shows an edge.
        private const float ShakeRoom = 0.03f;
        private const float ShakePace = 14f;
        private float _shake, _shakeSeconds, _shakeLeft;
        private bool _recordedPlain;
        private bool _hasPasses;
        private bool _stepsChanged;
        private bool _hasBlindPass;
        private bool _hasDirtPass;
        private bool _hasDoublePass;
        private bool _hasHalfBlindPass;
        private bool _drawDamaged, _drawDrugged, _drawBlind, _drawDirt, _drawDouble, _drawHalfBlind;
        private float _blind;
        private float _halfBlind;
        private float _opioid;
        private float _saturation = 1f;
        private bool _movesFailed;
        private RenderTexture _copyTo;
        private int _copyFrame;

        public CuScreenFx(ManualLogSource log) : this(log, "cuscreenfx") { }

        internal CuScreenFx(ManualLogSource log, string bundleName)
        {
            _log = log;
            string path = null;
            try
            {
                path = Path.Combine(Path.GetDirectoryName(typeof(CuScreenFx).Assembly.Location), "Resources", "Shaders", bundleName);
                _bundle = File.Exists(path) ? AssetBundle.LoadFromFile(path) : null;
                UnityEngine.Object asset = _bundle == null ? null : _bundle.LoadAsset("CuScreen", Il2CppType.Of<Material>());
                Material material = asset == null ? null : asset.TryCast<Material>();
                if (material == null || !material.shader.isSupported)
                {
                    _log.LogError("Screen effects are off: the shader is missing or does not work on this Unity version: " + path);
                    return;
                }

                // Keep everything alive when the game unloads unused assets between raids.
                material.hideFlags = HideFlags.HideAndDontSave;
                material.shader.hideFlags = HideFlags.HideAndDontSave;
                foreach (string name in new[] { "_PainImage", "_PainNoise", "_PainGrain", "_MoodOverlay", "_IceOverlay", "_WarpMask", "_SleepVignette", "_BrainTex", "_DirtTex" })
                {
                    Texture texture = material.GetTexture(name);
                    if (texture == null) _log.LogWarning("Screen effects: texture missing: " + name);
                    else texture.hideFlags = HideFlags.HideAndDontSave;
                }

                _hasPasses = material.passCount >= 3;
                _hasBlindPass = material.passCount >= 4;
                _hasDirtPass = material.passCount >= 5;
                _hasDoublePass = material.passCount >= 6;
                _hasHalfBlindPass = material.passCount >= 7;
                if (!_hasHalfBlindPass) _log.LogWarning("Screen effects: the shader file is old, some effects are off.");
                _material = material;
            }
            catch (Exception e)
            {
                _log.LogError("Screen effects are off: could not load " + path + ": " + e);
            }
        }

        /// <summary>Shakes the picture and fades out. A weaker shake never cuts off a stronger one.</summary>
        internal void Shake(float strength, float seconds)
        {
            if (strength >= ShakeNow())
            {
                _shake = strength;
                _shakeSeconds = _shakeLeft = seconds;
            }
        }

        private float ShakeNow()
        {
            return _shakeLeft > 0f ? _shake * _shakeLeft / _shakeSeconds : 0f;
        }

        /// <summary>Copies the camera's picture once. Ask <see cref="CopyDone"/> on later frames.</summary>
        internal void RequestCopy(RenderTexture target)
        {
            _copyTo = target;
            _copyFrame = -1;
        }

        internal bool CopyDone(RenderTexture target)
        {
            return target == _copyTo && _copyFrame >= 0 && Time.frameCount > _copyFrame;
        }

        /// <summary>The target is about to be destroyed: it may not stay in the command buffer.</summary>
        internal void CancelCopy()
        {
            if (ReferenceEquals(_copyTo, null)) return;
            _copyTo = null;
            _copyFrame = -1;
            if (_commands != null) Record(false, 0f);
        }

        /// <summary>Blur from dirt in the eyes, on the scale of being unconscious (1.5).</summary>
        internal float EyeBlur { get; set; }

        /// <summary>0 to 1, eyes squeezed shut for a moment.</summary>
        internal float Blink { get; set; }

        /// <param name="inRaid">False fades everything out and detaches from the camera.</param>
        /// <param name="pain">0 to 100.</param>
        /// <param name="mood">0 to -100, C:U's scale.</param>
        /// <param name="strength">0 to 1.</param>
        public void Tick(bool inRaid, float pain, float mood, float strength)
        {
            if (_material == null) return;

            // Smoothing rates are C:U's.
            float dt = Time.deltaTime;
            _strength = Mathf.MoveTowards(_strength, inRaid ? Mathf.Clamp01(strength) : 0f, dt * FadeSpeed);
            _pain = Smooth(_pain, Mathf.Clamp(pain, 0f, 100f), dt * 6f, 0.1f);
            _mood = Smooth(_mood, Mathf.Clamp(mood, -100f, 0f), dt * 0.5f, 0.1f);
            _frost = Smooth(_frost, Mathf.Clamp01((34f - Temperature) * 0.17f), dt, 0.001f);
            _heat = Smooth(_heat, Mathf.Clamp01((Temperature - 38.5f) * 0.25f), dt, 0.001f);
            _sickness = Smooth(_sickness, Mathf.Clamp01(Sickness * 0.01f), dt, 0.001f);
            _blur = Smooth(_blur, Mathf.Max(Mathf.Clamp01(1f - Consciousness * 0.01f) * 1.5f, inRaid ? EyeBlur : 0f), dt * 4f, 0.001f);

            // Never fully black, as in C:U. Falling asleep darkens faster than coming round clears.
            float sleep = Mathf.Clamp01(Sleep);
            float drowsy = Mathf.Clamp((0.7f - Consciousness * 0.01f) * 2.1f, 0f, SleepBlack);
            _black = Mathf.MoveTowards(_black, Mathf.Lerp(drowsy, SleepBlack, sleep), dt * (sleep > 0f ? 2f : 0.8f));
            _eyesClosed = Mathf.MoveTowards(_eyesClosed, sleep, dt * 0.4f);

            _opioid = Smooth(_opioid, inRaid ? Opioid : 0f, dt, 0.05f);
            _saturation = !inRaid ? 1f :
                Hollow ? Mathf.MoveTowards(_saturation, HollowColours, dt * HollowPerSecond) :
                _saturation < 1f ? Mathf.MoveTowards(_saturation, 1f, dt * HollowPerSecond) : Mathf.MoveTowards(_saturation, Stimulated ? LoudColours : 1f, dt * LoudPerSecond);
            _stepsChanged |= SetBrainAndDrugs();
            _blind = inRaid ? Mathf.MoveTowards(_blind, Blind ? 1f : 0f, dt) : 0f;
            bool blind = _hasBlindPass && _blind * _strength > 0f;
            _stepsChanged |= blind != _drawBlind;
            _drawBlind = blind;
            float dirt = inRaid && _hasDirtPass ? Mathf.Clamp01(Dirt) * _strength : 0f;
            _stepsChanged |= dirt > 0.002f != _drawDirt;
            _drawDirt = dirt > 0.002f;
            _material.SetFloat(DirtId, dirt);
            float twice = inRaid && _hasDoublePass ? Mathf.Clamp01(DoubleVision) * _strength : 0f;
            _stepsChanged |= twice > 0.002f != _drawDouble;
            _drawDouble = twice > 0.002f;
            _material.SetFloat(DoubleId, twice);
            _halfBlind = inRaid ? Mathf.MoveTowards(_halfBlind, LostEye != 0 ? 1f : 0f, dt * 2f) : 0f;
            bool half = _hasHalfBlindPass && _halfBlind * _strength > 0f;
            _stepsChanged |= half != _drawHalfBlind;
            _drawHalfBlind = half;
            _material.SetFloat(HalfBlindId, _halfBlind * _strength);
            if (LostEye != 0) _material.SetFloat(LostSideId, LostEye);

            _shakeLeft = inRaid ? Mathf.Max(0f, _shakeLeft - Time.unscaledDeltaTime) : 0f;
            bool mirror = Mirror && inRaid && !_movesFailed;
            float shake = _movesFailed ? 0f : ShakeNow();
            bool copy = _copyTo != null && _copyFrame < 0 && inRaid;
            bool moves = mirror || shake > 0f || copy;

            // The shader itself has no dead zone: at a mood of -10 its dark overlay is already at 27%.
            float start = Mathf.Clamp(LowMoodStart, -99f, 0f);
            float insanity = Mathf.Clamp01((start - _mood) / (100f + start));

            bool visible = moves || _strength > 0f && (_pain > 0f || insanity > 0f || _frost > 0f || _heat > 0f || _sickness > 0f || _blur > 0f || _black > 0f || _eyesClosed > 0f
                                                       || _drawDamaged || _drawDrugged || _drawBlind || _drawDirt || _drawDouble || _drawHalfBlind);
            Attach(visible ? RaidCamera() : null);
            if (_camera == null) return;
            if (moves || !_recordedPlain || _stepsChanged)
            {
                Record(mirror, shake);
                if (copy) _copyFrame = Time.frameCount;
            }

            if (_drawBlind) SetBlind();
            _beat = Mathf.Repeat(_beat + Time.unscaledDeltaTime * 7f * _pain * 0.01f, Mathf.PI * 2f);
            _material.SetFloat(PainId, _pain * (1f + Mathf.Sin(_beat) * 0.15f) * 0.01f);
            _material.SetFloat(PainWarpId, Mathf.Clamp01((_pain - 50f) * 0.0025f));
            _material.SetFloat(InsanityId, insanity);
            _material.SetFloat(FrostId, _frost);
            _material.SetFloat(HeatId, _heat);
            _material.SetFloat(SicknessId, _sickness);
            _material.SetFloat(BlurId, _blur);
            _material.SetFloat(BlackId, Mathf.Max(_black, inRaid ? Blink * BlinkBlack : 0f));
            _material.SetFloat(EyesClosedId, _eyesClosed);
            _material.SetFloat(StrengthId, _strength);
            _material.SetFloat(TimeId, Time.time);
            _material.SetVector(ScreenId, new Vector4(_camera.pixelWidth, _camera.pixelHeight, 0f, 0f));
        }

        /// <summary>
        /// C:U's damage and aberration passes, driven by its own formulas. Both are left out while they would do
        /// nothing. True when the drawing steps have to be written again.
        /// </summary>
        private bool SetBrainAndDrugs()
        {
            float vision = Mathf.Clamp01(BrainVision) * _strength;
            float lost = Mathf.Clamp01(1f - Brain * 0.01f);
            float damage = Mathf.Min(2f, lost * lost / 0.49f) * vision;

            // Withdrawal splits colours in C:U. A high does not; that mild share is this mod's own.
            float split = _opioid < 0f ? _opioid * -0.05f + Mathf.Max(0f, -30f - _opioid) : _opioid * 0.015f;
            split = Mathf.Min(3f, split * _strength + lost * 3f * vision);

            // C:U: the view bulges on opiates and draws together a little in withdrawal.
            float high = _opioid * 0.015f;
            float distort = -Mathf.Clamp(high, -0.4f, 1.5f) * 0.1f * _strength;
            float dim = Mathf.Clamp(high, 0f, 1.4f) * _strength;
            float saturation = Mathf.Lerp(1f, _saturation, _strength);

            _material.SetFloat(DamageId, damage);
            _material.SetFloat(AberrationId, split);
            _material.SetFloat(DistortId, distort);
            _material.SetFloat(DimId, dim);
            _material.SetFloat(SaturationId, saturation);

            bool damaged = _hasPasses && damage > 0.0005f;
            bool drugged = _hasPasses && (split > 0.005f || Mathf.Abs(distort) > 0.0002f || dim > 0.005f || Mathf.Abs(saturation - 1f) > 0.001f);
            bool changed = damaged != _drawDamaged || drugged != _drawDrugged;
            _drawDamaged = damaged;
            _drawDrugged = drugged;
            return changed;
        }

        private void SetBlind()
        {
            // The game's deferred camera makes a depth picture anyway. This covers any other camera.
            if ((_camera.depthTextureMode & DepthTextureMode.Depth) == 0) _camera.depthTextureMode |= DepthTextureMode.Depth;
            float up = Mathf.Tan(_camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            _material.SetVector(LensId, new Vector4(up * _camera.aspect, up, _camera.nearClipPlane, _camera.farClipPlane));
            _material.SetFloat(SightId, Mathf.Max(1f, BlindRange));
            _material.SetFloat(BlindId, _blind * _strength);
        }

        public void Dispose()
        {
            Attach(null);
            if (_commands != null) _commands.Release();
            _commands = null;
            _material = null;
            if (_bundle != null) _bundle.Unload(true);
            _bundle = null;
        }

        private static float Smooth(float value, float target, float t, float snap)
        {
            value = Mathf.Lerp(value, target, Mathf.Clamp01(t));
            return Mathf.Abs(value - target) < snap ? target : value;
        }

        internal static Camera RaidCamera()
        {
            ICameraManager manager = CameraManager.Instance;
            return manager == null ? null : manager.Camera;
        }

        private void Attach(Camera camera)
        {
            // Unity's == also catches a camera the game has destroyed.
            if (camera == _camera) return;
            if (_camera != null) _camera.RemoveCommandBuffer(DrawPoint, _commands);
            _camera = camera;
            if (camera == null) return;

            if (_commands == null)
            {
                _commands = new CommandBuffer();
                _commands.name = "CuScreenFx";
                Record(false, 0f);
            }

            camera.AddCommandBuffer(DrawPoint, _commands);
        }

        private void Draw(RenderTargetIdentifier screen, RenderTargetIdentifier temp, int pass)
        {
            _commands.Blit(screen, temp);
            _commands.Blit(temp, screen, _material, pass);
        }

        /// <summary>
        /// Writes the drawing steps. Repeated every frame while the picture is mirrored or shaking, and once more
        /// without either afterwards.
        /// </summary>
        private void Record(bool mirror, float shake)
        {
            RenderTargetIdentifier screen = BuiltinRenderTextureType.CameraTarget;
            RenderTargetIdentifier temp = TempId;
            _commands.Clear();
            _stepsChanged = false;
            _commands.GetTemporaryRT(TempId, -1, -1, 0, FilterMode.Bilinear, RenderTextureFormat.DefaultHDR);

            // C:U's order: damage, everything else, then the colour split on top.
            if (_drawDamaged) Draw(screen, temp, DamagedPass);
            if (_drawDouble) Draw(screen, temp, DoublePass);
            if (_drawDirt) Draw(screen, temp, DirtPass);
            if (_drawBlind) Draw(screen, temp, BlindPass);
            if (_drawHalfBlind) Draw(screen, temp, HalfBlindPass);
            Draw(screen, temp, MainPass);
            if (_drawDrugged) Draw(screen, temp, DruggedPass);
            bool copy = _copyTo != null && _copyFrame < 0;
            if (copy)
            {
                RenderTargetIdentifier target = _copyTo;
                _commands.Blit(screen, target);
            }

            if (mirror || shake > 0f)
            {
                try
                {
                    float room = ShakeRoom * shake;
                    float time = Time.unscaledTime * ShakePace;
                    float size = 1f - 2f * room;
                    float x = room * 2f * Mathf.Clamp01(Mathf.PerlinNoise(time, 0.5f));
                    float y = room * 2f * Mathf.Clamp01(Mathf.PerlinNoise(0.5f, time));
                    _commands.Blit(screen, temp);
                    _commands.Blit(temp, screen, new Vector2(mirror ? -size : size, size), new Vector2(mirror ? size + x : x, y));
                }
                catch (Exception e)
                {
                    // Start over without: a half written list must not be drawn.
                    _movesFailed = true;
                    _log.LogError("Screen effects: mirroring and shaking do not work here: " + e);
                    Record(false, 0f);
                    return;
                }
            }

            _commands.ReleaseTemporaryRT(TempId);
            _recordedPlain = !mirror && !(shake > 0f) && !copy;
        }
    }
}
