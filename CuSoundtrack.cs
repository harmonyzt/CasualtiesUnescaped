using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using BepInEx.Logging;
using NVorbis;
using UnityEngine;
using UnityEngine.Audio;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// The C:U "drones": looping tracks that fade in while something is badly wrong and
    /// fade out again afterwards. Several can play at once, as in C:U.
    /// </summary>
    internal sealed class CuSoundtrack
    {
        private const float RaidOverFade = 2f;
        private const float CueQuiet = 2f;
        private const float DyingFade = 1f;

        // C:U: no critical drone once the heart has all but stopped.
        private const float CriticalMinHeartRate = 5f;

        // Shares of the stamina bar: where the exhausted track starts, is at its loudest and stops again.
        private const float BreathStarts = 0.15f;
        private const float BreathFull = 0.02f;
        private const float BreathEnds = 0.3f;
        private const float BreathFloor = 0.4f;
        private const float BreathSeconds = 4f;

        // Between these it is decoded ahead of time, or it would come after the stamina is back.
        private const float BreathReady = 0.45f;
        private const float BreathUnready = 0.8f;

        private readonly CuConfig _config;
        private readonly ManualLogSource _log;
        private readonly DroneTrack[] _tracks;
        private readonly DroneTrack _pain;
        private readonly DroneTrack _despair;
        private readonly DroneTrack _exhausted;
        private readonly DroneTrack _dying;
        private readonly DroneTrack _criticalOut;
        private readonly DroneTrack _hearing;
        private readonly DroneTrack _lastBreath;

        private GameObject _host;
        private AudioMixerGroup _mixerGroup;
        private AudioSource _oneShots;
        private readonly Dictionary<string, ClipLoader> _cues = new Dictionary<string, ClipLoader>();
        private readonly Dictionary<string, float> _waiting = new Dictionary<string, float>();
        private readonly Dictionary<string, OwnCue> _own = new Dictionary<string, OwnCue>();
        private readonly List<string> _started = new List<string>();
        private readonly Dictionary<string, float> _quietUntil = new Dictionary<string, float>();
        private bool _outOfBreath;
        private float _breathUntil;
        private bool _hasLast;
        private float _lastHunger;
        private float _lastThirst;
        private float _lastHappiness;

        internal CuSoundtrack(CuConfig config, ManualLogSource log)
        {
            _config = config;
            _log = log;

            // The gains bring every file to about the same loudness (-26 LUFS). As shipped,
            // they are up to 14 dB apart.
            _pain = new DroneTrack("PainDrone.ogg", 0.50f, 10f, 8f);
            _despair = new DroneTrack("despair.ogg", 0.17f, 14f, 10f);
            _exhausted = new DroneTrack("exhausted.ogg", 0.37f, 1.5f, 5f);
            _dying = new DroneTrack("isthistheend.ogg", 0.36f, 14f, 10f);
            _criticalOut = new DroneTrack("criticalloop-unconscious.ogg", 0.50f, 2f, 2f);
            _hearing = new DroneTrack("brownian.ogg", 1f, 1f, 1f);
            _lastBreath = new DroneTrack("DrawYourLastBreath1.ogg", 0.20f, 0.3f, 0.3f);
            _tracks = new[] { _pain, _despair, _exhausted, _dying, _criticalOut, _hearing, _lastBreath };
        }

        /// <summary>Call every frame. Uses real time, so fades keep running while the game is paused.</summary>
        internal void Tick(CuVitalsSystem system)
        {
            bool raid = system != null && system.IsTracking;
            bool play = _config.MusicEnabled.Value && raid;

            CuVitals vitals = system?.Vitals;
            _pain.Target = play ? Ramp(vitals.Pain, 60f, 85f, 0.2f) : 0f;
            bool despairing = play && vitals.Mood <= _config.DespairMood.Value;
            _despair.Target = despairing ? 1f : 0f;

            // C:U: despair drowns out the dying track.
            _dying.Target = play && !despairing && vitals.Dying ? 1f : 0f;

            // C:U: passed out with moments left, on top of the other tracks. Despair and hollowness do not
            // silence it. Decoded while still awake, so it starts as you pass out.
            bool critical = play && vitals.CriticallyDying && vitals.Blood.HeartRate > CriticalMinHeartRate;
            _criticalOut.Keep = critical;
            _criticalOut.Target = critical && !system.Consciousness.Conscious ? 1f : 0f;

            // C:U: the same rushing for bad ears and a bad brain, whichever is worse.
            float brainNoise = play && system.Fits.Enabled ? 1f - vitals.Blood.Brain * 0.01f : 0f;
            _hearing.Target = play ? Mathf.Max(vitals.HearingDamage * 0.01f, brainNoise) * _config.HearingNoise.Value : 0f;
            TickExhausted(play ? vitals.Stamina : 1f);

            // C:U: no music for the hollow. Bad ears and lungs still make their noise.
            if (play && system.Hollow.Active)
            {
                _pain.Target = _despair.Target = _dying.Target = 0f;
            }

            // While the ring drains there is only one sound, and in a last stand only its own.
            bool lastBreath = play && system.Dying.IsDying;
            bool quiet = lastBreath || (play && system.Dying.IsLastStand);
            if (quiet)
            {
                foreach (DroneTrack track in _tracks)
                {
                    track.Target = 0f;
                }
            }

            _lastBreath.Target = lastBreath ? 1f : 0f;

            float deltaTime = Time.unscaledDeltaTime;
            float master = Mathf.Clamp01(_config.MusicVolume.Value);
            foreach (DroneTrack track in _tracks)
            {
                float fadeOut = !raid ? RaidOverFade : quiet ? Mathf.Min(DyingFade, track.FadeOut) : track.FadeOut;
                TickTrack(track, deltaTime, track.FadeIn, fadeOut, master);
            }

            // Eating or a body in view changes a value in one step. Resets between raids must not count.
            TickChanges(play && !system.JustStarted ? vitals : null);
            TickCues();
        }

        /// <summary>Starts late, stops later: stamina going up and down around one value must not restart it.</summary>
        private void TickExhausted(float stamina)
        {
            if (stamina < BreathStarts)
            {
                _outOfBreath = true;
                _breathUntil = Time.unscaledTime + BreathSeconds;
            }
            else if (stamina >= 1f || (stamina > BreathEnds && Time.unscaledTime > _breathUntil))
            {
                _outOfBreath = false;
            }

            _exhausted.Keep = stamina < (_exhausted.Keep ? BreathUnready : BreathReady);
            _exhausted.Target = _outOfBreath ? Mathf.Lerp(BreathFloor, 1f, Mathf.InverseLerp(BreathStarts, BreathFull, stamina)) : 0f;
        }

        /// <summary>Plays a short sound once. It stays decoded for the next time.</summary>
        internal void PlayCue(string file, float volume)
        {
            if (!_config.MusicEnabled.Value)
            {
                return;
            }

            if (!_cues.ContainsKey(file))
            {
                _cues[file] = new ClipLoader(file);
            }

            // Decoding takes a frame or more, so the sound starts from TickCues.
            _waiting[file] = volume;
        }

        private const float NearMetres = 1.5f;
        private const float FarMetres = 25f;
        private const int MostPlaced = 12;

        private struct PlacedCue
        {
            internal string File;
            internal float Volume;
            internal Vector3 Place;
        }

        private readonly List<PlacedCue> _placed = new List<PlacedCue>();

        /// <summary>Plays a short sound once at a place in the raid: something that happens to somebody else.</summary>
        internal void PlayAt(string file, float volume, Vector3 place)
        {
            if (!_config.MusicEnabled.Value || _placed.Count >= MostPlaced)
            {
                return;
            }

            Prepare(file);
            _placed.Add(new PlacedCue
            {
                File = file,
                Volume = volume,
                Place = place
            });
        }

        private void TickPlaced()
        {
            for (int i = _placed.Count - 1; i >= 0; i--)
            {
                PlacedCue placed = _placed[i];
                if (!_cues.TryGetValue(placed.File, out ClipLoader cue) || cue.Failed)
                {
                    _placed.RemoveAt(i);
                    continue;
                }

                if (!cue.Ready || !EnsureHost())
                {
                    continue;
                }

                _placed.RemoveAt(i);
                var holder = new GameObject("CasualtiesUnescaped_Sound");
                holder.transform.position = placed.Place;
                AudioSource source = CreateSource(holder, false);
                source.spatialBlend = 1f;
                source.rolloffMode = AudioRolloffMode.Linear;
                source.minDistance = NearMetres;
                source.maxDistance = FarMetres;
                source.ignoreListenerPause = false;
                source.priority = 96;
                ApplyMixerGroup(source);
                source.clip = cue.Clip;
                source.volume = Mathf.Clamp01(placed.Volume * Mathf.Clamp01(_config.MusicVolume.Value));
                source.Play();
                UnityEngine.Object.Destroy(holder, cue.Clip.length + 0.5f);
            }
        }

        /// <summary>Decodes a sound now, so that it starts without delay later.</summary>
        internal void Prepare(string file)
        {
            if (_config.MusicEnabled.Value && !_cues.ContainsKey(file))
            {
                _cues[file] = new ClipLoader(file);
            }
        }

        /// <summary>
        /// Plays a sound once on a source of its own, so that <see cref="StopOwn"/> can end it.
        /// <paramref name="mixer"/> false: past the game's mixer, which the death screen may turn down.
        /// </summary>
        internal void PlayOwn(string file, float volume, bool mixer)
        {
            if (!_config.MusicEnabled.Value)
            {
                return;
            }

            Prepare(file);
            if (!_own.TryGetValue(file, out OwnCue own))
            {
                own = new OwnCue();
                _own[file] = own;
            }

            own.Volume = volume;
            own.Mixer = mixer;
            own.Waiting = true;
        }

        internal void SetOwnVolume(string file, float volume)
        {
            if (_own.TryGetValue(file, out OwnCue own))
            {
                own.Volume = volume;
            }
        }

        internal void StopOwn(string file)
        {
            if (_own.TryGetValue(file, out OwnCue own))
            {
                own.Waiting = false;
                if (own.Source != null)
                {
                    own.Source.Stop();
                }
            }
        }

        private void TickOwn()
        {
            foreach (KeyValuePair<string, OwnCue> pair in _own)
            {
                OwnCue own = pair.Value;
                bool playing = own.Source != null && own.Source.isPlaying;
                if (playing)
                {
                    // Turning the sounds off or down also counts for what is already playing.
                    own.Source.volume = _config.MusicEnabled.Value ? own.Volume * Mathf.Clamp01(_config.MusicVolume.Value) : 0f;
                }

                ClipLoader cue = _cues[pair.Key];
                if (!own.Waiting || (!cue.Ready && !cue.Failed) || !EnsureHost())
                {
                    continue;
                }

                own.Waiting = false;
                if (cue.Failed)
                {
                    continue;
                }

                if (own.Source == null)
                {
                    own.Source = CreateSource(false);
                }

                if (own.Mixer)
                {
                    ApplyMixerGroup(own.Source);
                }

                own.Source.clip = cue.Clip;
                own.Source.volume = own.Volume * Mathf.Clamp01(_config.MusicVolume.Value);
                own.Source.Play();
            }
        }

        private sealed class OwnCue
        {
            internal AudioSource Source;
            internal float Volume;
            internal bool Mixer;
            internal bool Waiting;
        }

        private void TickCues()
        {
            foreach (ClipLoader cue in _cues.Values)
            {
                cue.Pump(_log);
            }

            TickOwn();
            TickPlaced();

            if (_waiting.Count == 0 || !EnsureHost())
            {
                return;
            }

            if (_oneShots == null)
            {
                _oneShots = CreateSource(false);
            }

            _started.Clear();
            foreach (KeyValuePair<string, float> wanted in _waiting)
            {
                ClipLoader cue = _cues[wanted.Key];
                if (cue.Ready)
                {
                    ApplyMixerGroup(_oneShots);
                    _oneShots.volume = 1f;
                    _oneShots.PlayOneShot(cue.Clip, wanted.Value * Mathf.Clamp01(_config.MusicVolume.Value));
                }

                if (cue.Ready || cue.Failed)
                {
                    _started.Add(wanted.Key);
                }
            }

            foreach (string file in _started)
            {
                _waiting.Remove(file);
            }
        }

        /// <summary>
        /// C:U's small cues for food, drink and mood. It compares every frame: 1 point of hunger or
        /// thirst, or half a point of mood, all at once is an event. Drains stay silent, also Tarkov's own step once a minute. A meal
        /// here rises in steps, so a sound stays quiet until its value has rested for two seconds.
        /// </summary>
        private void TickChanges(CuVitals vitals)
        {
            if (vitals == null)
            {
                _hasLast = false;
                _quietUntil.Clear();
                return;
            }

            vitals.TakeQuietLoss(out float quietFood, out float quietWater);
            if (_hasLast)
            {
                Cue(vitals.Hunger - _lastHunger + quietFood, 1f, "hungerup.ogg", 0.28f, "hungerdown.ogg", 0.39f);
                Cue(vitals.Thirst - _lastThirst + quietWater, 1f, "thirstup.ogg", 0.38f, "thirstdown.ogg", 0.31f);
                Cue(vitals.Happiness - _lastHappiness, 0.5f, "moodup.ogg", 1f, "mooddown.ogg", 0.8f);
            }

            _hasLast = true;
            _lastHunger = vitals.Hunger;
            _lastThirst = vitals.Thirst;
            _lastHappiness = vitals.Happiness;
        }

        private void Cue(float change, float limit, string up, float upVolume, string down, float downVolume)
        {
            if (change >= limit)
            {
                CueOnce(up, upVolume);
            }
            else if (change <= -limit)
            {
                CueOnce(down, downVolume);
            }
        }

        private void CueOnce(string file, float volume)
        {
            float now = Time.unscaledTime;
            if (!_quietUntil.TryGetValue(file, out float quietUntil) || now > quietUntil)
            {
                PlayCue(file, volume);
            }

            _quietUntil[file] = now + CueQuiet;
        }

        internal void Dispose()
        {
            foreach (DroneTrack track in _tracks)
            {
                track.Unload();
            }

            foreach (ClipLoader cue in _cues.Values)
            {
                cue.Dispose();
            }

            _cues.Clear();
            _waiting.Clear();
            _own.Clear();
            _placed.Clear();
            if (_host != null)
            {
                UnityEngine.Object.Destroy(_host);
                _host = null;
            }
        }

        private void TickTrack(DroneTrack track, float deltaTime, float fadeIn, float fadeOut, float master)
        {
            if (track.Target <= 0f && track.Loader == null && !track.Keep)
            {
                return;
            }

            if (track.Loader == null)
            {
                track.Loader = new ClipLoader(track.File);
            }

            if (track.Loader.Failed)
            {
                return;
            }

            if (!track.Loader.Ready)
            {
                if (track.Target <= 0f && !track.Keep)
                {
                    track.Unload();
                    return;
                }

                if (!track.Loader.Pump(_log))
                {
                    return;
                }
            }

            if (track.Target <= 0f && track.Level <= 0f && track.Keep)
            {
                if (track.Source != null && track.Source.isPlaying)
                {
                    track.Source.Stop();
                }

                return;
            }

            if (track.Source == null)
            {
                if (!EnsureHost())
                {
                    return;
                }

                track.Source = CreateSource(true);
            }

            ApplyMixerGroup(track.Source);
            float seconds = track.Target > track.Level ? fadeIn : fadeOut;
            track.Level = Mathf.MoveTowards(track.Level, track.Target, deltaTime / Mathf.Max(0.1f, seconds));
            track.Source.volume = track.Level * track.Gain * master;

            if (track.Level <= 0f && track.Target <= 0f)
            {
                // Decoded music is large (despair is about 120 MB), so do not keep silent tracks around.
                track.Unload();
                return;
            }

            if (!track.Source.isPlaying)
            {
                track.Source.clip = track.Loader.Clip;
                track.Source.Play();
            }
        }

        private static float Ramp(float value, float from, float to, float floor)
        {
            return value <= from ? 0f : Mathf.Lerp(floor, 1f, Mathf.InverseLerp(from, to, value));
        }

        private bool EnsureHost()
        {
            if (_host == null)
            {
                _host = new GameObject("CasualtiesUnescaped_Soundtrack");
                UnityEngine.Object.DontDestroyOnLoad(_host);
                _mixerGroup = null;
            }

            return _host != null;
        }

        private AudioSource CreateSource(bool loop)
        {
            return CreateSource(_host, loop);
        }

        private static AudioSource CreateSource(GameObject holder, bool loop)
        {
            AudioSource source = holder.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 0f;
            source.spatialize = false;
            source.dopplerLevel = 0f;
            source.reverbZoneMix = 0f;
            source.bypassEffects = true;
            source.bypassListenerEffects = true;
            source.bypassReverbZones = true;
            source.ignoreListenerPause = true;
            source.priority = 16;
            source.volume = 0f;
            return source;
        }

        /// <summary>Routes through the game's master group, so the game's own volume setting still applies.</summary>
        private void ApplyMixerGroup(AudioSource source)
        {
            if (_mixerGroup == null)
            {
                if (!MonoBehaviourSingleton<BetterAudio>.Instantiated)
                {
                    return;
                }

                BetterAudio audio = MonoBehaviourSingleton<BetterAudio>.Instance;
                if (audio == null)
                {
                    return;
                }

                _mixerGroup = audio.MasterMixerGroup;
                if (_mixerGroup == null)
                {
                    return;
                }
            }

            if (source.outputAudioMixerGroup != _mixerGroup)
            {
                source.outputAudioMixerGroup = _mixerGroup;
            }
        }

        private sealed class DroneTrack
        {
            internal readonly string File;
            internal readonly float Gain;
            internal readonly float FadeIn;
            internal readonly float FadeOut;

            internal float Target;
            internal float Level;

            /// <summary>Stay decoded while silent: it is about to be needed.</summary>
            internal bool Keep;

            internal AudioSource Source;
            internal ClipLoader Loader;

            internal DroneTrack(string file, float gain, float fadeIn, float fadeOut)
            {
                File = file;
                Gain = gain;
                FadeIn = fadeIn;
                FadeOut = fadeOut;
            }

            internal void Unload()
            {
                Level = 0f;
                if (Source != null)
                {
                    Source.Stop();
                    Source.clip = null;
                }

                Loader?.Dispose();
                Loader = null;
            }
        }

        /// <summary>
        /// Decodes an .ogg on a worker thread and uploads it to an AudioClip in small pieces on
        /// the main thread, so starting a track never freezes a frame. The worker touches managed
        /// data only: IL2CPP objects belong to the main thread.
        /// </summary>
        private sealed class ClipLoader : IDisposable
        {
            private const int ChunksPerFrame = 4;

            private readonly BlockingCollection<float[]> _chunks = new BlockingCollection<float[]>(8);
            private readonly CancellationTokenSource _cancel = new CancellationTokenSource();
            private readonly string _file;

            private volatile Exception _error;
            private volatile bool _headerRead;
            private int _channels;
            private int _sampleRate;
            private int _totalFrames;
            private int _uploadedFrames;

            internal AudioClip Clip { get; private set; }

            internal bool Ready { get; private set; }

            internal bool Failed { get; private set; }

            internal ClipLoader(string file)
            {
                _file = file;
                string path = Path.Combine(Path.GetDirectoryName(typeof(CuSoundtrack).Assembly.Location) ?? string.Empty, "Resources", "Sounds", file);
                Task.Run(() => Decode(path));
            }

            private void Decode(string path)
            {
                try
                {
                    using (var reader = new VorbisReader(path))
                    {
                        _channels = reader.Channels;
                        _sampleRate = reader.SampleRate;
                        _totalFrames = checked((int)reader.TotalSamples);
                        _headerRead = true;

                        int remaining = checked(_totalFrames * _channels);
                        while (remaining > 0)
                        {
                            // One second at a time, always whole frames.
                            var chunk = new float[Math.Min(remaining, _sampleRate * _channels)];
                            int filled = 0;
                            while (filled < chunk.Length)
                            {
                                int read = reader.ReadSamples(chunk, filled, chunk.Length - filled);
                                if (read <= 0)
                                {
                                    break;
                                }

                                filled += read;
                            }

                            // A short file is padded with silence.
                            _chunks.Add(chunk, _cancel.Token);
                            remaining -= chunk.Length;
                            if (filled == 0)
                            {
                                break;
                            }
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    // Track no longer needed.
                }
                catch (Exception exception)
                {
                    _error = exception;
                }
                finally
                {
                    _chunks.CompleteAdding();
                }
            }

            /// <summary>Main thread: uploads what has been decoded so far. True once the clip can play.</summary>
            internal bool Pump(ManualLogSource log)
            {
                if (Ready || Failed)
                {
                    return Ready;
                }

                if (_error != null)
                {
                    return Fail(log, _error.ToString());
                }

                if (!_headerRead)
                {
                    return false;
                }

                if (Clip == null)
                {
                    Clip = AudioClip.Create("CU_" + _file, _totalFrames, _channels, _sampleRate, false);
                    if (Clip == null)
                    {
                        return Fail(log, "AudioClip.Create returned nothing.");
                    }

                    Clip.hideFlags = HideFlags.DontUnloadUnusedAsset;
                }

                for (int i = 0; i < ChunksPerFrame && _chunks.TryTake(out float[] chunk); i++)
                {
                    if (!Clip.SetData(chunk, _uploadedFrames))
                    {
                        return Fail(log, "AudioClip.SetData failed.");
                    }

                    _uploadedFrames += chunk.Length / _channels;
                }

                Ready = _chunks.IsCompleted && _error == null;
                return Ready;
            }

            private bool Fail(ManualLogSource log, string reason)
            {
                Failed = true;
                log.LogError($"Casualties Unescaped: could not load sound '{_file}': {reason}");
                _cancel.Cancel();
                DestroyClip();
                return false;
            }

            public void Dispose()
            {
                _cancel.Cancel();
                Ready = false;
                DestroyClip();
            }

            private void DestroyClip()
            {
                if (Clip != null)
                {
                    UnityEngine.Object.Destroy(Clip);
                    Clip = null;
                }
            }
        }
    }
}
