#nullable enable

using System;
using StarBreaker.Assets;

namespace StarBreaker.Audio;

public static partial class AudioManager
{
        public static int _musicGeneration;
        public static float _musicVolume = 1f;
        public static bool _musicLoop;

        public static bool HasActiveMusic =>
                _musicGeneration > 0 && _backend is { IsAvailable: true, MusicState: not AudioState.Stopped };

        public static MusicHandle PlayMusic(
                string key,
                float volume = 1f,
                bool loop = false,
                string scope = AssetScopes.Global
        ) => PlayMusic(new AudioSource(key, volume, Loop: loop), scope);

        public static MusicHandle PlayMusic(in AudioSource source, string scope = AssetScopes.Global)
        {
                ValidateSource(source);
                if (source.Pitch != 0f || source.Pan != 0f)
                        throw new NotSupportedException("Music playback does not support pitch or pan.");

                string normalizedKey = AssetManager.NormalizeKey(source.Key);
                string normalizedScope = AssetManager.NormalizeScope(scope);
                IAudioBackend? backend = _backend;
                if (backend is null || !backend.IsAvailable)
                        return MusicHandle.None;

                StopActiveMusic();
                _musicVolume = source.Volume;
                _musicLoop = source.Loop;
                _musicGeneration++;
                backend.PlayMusic(normalizedKey, normalizedScope, source.Volume, source.Loop);
                return new MusicHandle(_musicGeneration);
        }

        public static bool StopActiveMusic()
        {
                IAudioBackend? backend = _backend;
                if (backend is null || !backend.IsAvailable || backend.MusicState == AudioState.Stopped)
                        return false;

                backend.StopMusic();
                _musicGeneration++;
                return true;
        }

        public static bool IsMusicValid(MusicHandle handle) => GetMusicState(handle) != AudioState.Stopped;

        public static AudioState GetMusicState(MusicHandle handle)
        {
                if (handle.Generation <= 0 || handle.Generation != _musicGeneration)
                        return AudioState.Stopped;

                IAudioBackend? backend = _backend;
                if (backend is null || !backend.IsAvailable)
                        return AudioState.Stopped;

                return backend.MusicState;
        }

        public static float GetMusicVolume(MusicHandle handle)
        {
                RequireActiveMusic(handle);
                return _musicVolume;
        }

        public static void SetMusicVolume(MusicHandle handle, float volume)
        {
                ValidateVolume(volume);
                RequireActiveMusic(handle);
                _backend!.SetMusicVolume(volume);
                _musicVolume = volume;
        }

        public static bool GetMusicLoop(MusicHandle handle)
        {
                RequireActiveMusic(handle);
                return _musicLoop;
        }

        public static void SetMusicLoop(MusicHandle handle, bool loop)
        {
                RequireActiveMusic(handle);
                _backend!.SetMusicLoop(loop);
                _musicLoop = loop;
        }

        public static bool PauseMusic(MusicHandle handle)
        {
                if (!IsMusicValid(handle) || _backend!.MusicState != AudioState.Playing)
                        return false;

                _backend.PauseMusic();
                return true;
        }

        public static bool ResumeMusic(MusicHandle handle)
        {
                if (!IsMusicValid(handle) || _backend!.MusicState != AudioState.Paused)
                        return false;

                _backend.ResumeMusic();
                return true;
        }

        public static bool StopMusic(MusicHandle handle)
        {
                if (!IsMusicValid(handle))
                        return false;

                return StopActiveMusic();
        }

        public static void RequireActiveMusic(MusicHandle handle)
        {
                if (!IsMusicValid(handle))
                        throw new InvalidOperationException($"Music handle {handle} is no longer active.");
        }
}
