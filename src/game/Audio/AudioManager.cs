#nullable enable

using System;
using Microsoft.Xna.Framework.Media;
using StarBreaker.Assets;

namespace StarBreaker.Audio;

public static partial class AudioManager
{
        public static IAudioBackend? _backend;
        public static string? _currentMusicKey;
        public static float _musicVolume = 1f;
        public static bool _isMusicRepeating;

        public static IAudioBackend Backend => _backend ??= new FnaAudioBackend();

        public static string? CurrentMusicKey => _currentMusicKey;

        public static float MusicVolume
        {
                get => _musicVolume;
                set => SetMusicVolume(value);
        }

        public static bool IsMusicRepeating
        {
                get => _isMusicRepeating;
                set
                {
                        _isMusicRepeating = value;
                        if (_backend is not null)
                                _backend.IsMusicRepeating = value;
                }
        }

        public static MediaState MusicState => _backend?.MusicState ?? MediaState.Stopped;

        public static TimeSpan MusicPosition => _backend?.MusicPosition ?? TimeSpan.Zero;

        public static void Initialize(IAudioBackend? backend = null)
        {
                Shutdown();
                _backend = backend ?? new FnaAudioBackend();
        }

        public static void Shutdown()
        {
                StopAllSounds();
                if (_backend is not null)
                {
                        _backend.StopMusic();
                        _backend = null;
                }

                _currentMusicKey = null;
                _musicVolume = 1f;
                _isMusicRepeating = false;
        }

        public static void Update() => ReapFinishedVoices();

        public static void PlayMusic(string assetKey, float volume = 1f, bool loop = false)
        {
                string normalizedKey = AssetManager.NormalizeKey(assetKey);
                ValidateVolume(volume);
                Backend.PlayMusic(normalizedKey, volume, loop);
                _currentMusicKey = normalizedKey;
                _musicVolume = volume;
                _isMusicRepeating = loop;
        }

        public static void StopMusic()
        {
                if (_backend is not null)
                        _backend.StopMusic();

                _currentMusicKey = null;
        }

        public static void PauseMusic() => _backend?.PauseMusic();

        public static void ResumeMusic() => _backend?.ResumeMusic();

        public static void SetMusicVolume(float volume)
        {
                ValidateVolume(volume);
                _musicVolume = volume;
                if (_backend is not null)
                        _backend.SetMusicVolume(volume);
        }

        public static void ValidateVolume(float volume)
        {
                if (!(volume >= 0f && volume <= 1f))
                {
                        throw new ArgumentOutOfRangeException(
                                nameof(volume),
                                volume,
                                "Volume must be between 0 and 1."
                        );
                }
        }

        public static void ValidatePitch(float pitch)
        {
                if (!(pitch >= -1f && pitch <= 1f))
                {
                        throw new ArgumentOutOfRangeException(
                                nameof(pitch),
                                pitch,
                                "Pitch must be between -1 and 1."
                        );
                }
        }

        public static void ValidatePan(float pan)
        {
                if (!(pan >= -1f && pan <= 1f))
                {
                        throw new ArgumentOutOfRangeException(
                                nameof(pan),
                                pan,
                                "Pan must be between -1 and 1."
                        );
                }
        }
}
