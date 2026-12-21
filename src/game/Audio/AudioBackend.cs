#nullable enable

using System;
using Microsoft.Xna.Framework.Audio;
using Microsoft.Xna.Framework.Media;
using StarBreaker.Assets;

namespace StarBreaker.Audio;

public interface IAudioVoice : IDisposable
{
        SoundState State { get; }
        float Volume { get; set; }
        float Pitch { get; set; }
        float Pan { get; set; }
        void PausePlayback();
        void ResumePlayback();
        void StopPlayback();
}

public interface IAudioBackend
{
        IAudioVoice? CreateVoice(
                string assetKey,
                float volume,
                float pitch,
                float pan,
                bool looping
        );
        void PlayMusic(string assetKey, float volume, bool looping);
        void StopMusic();
        void PauseMusic();
        void ResumeMusic();
        void SetMusicVolume(float volume);
        bool IsMusicRepeating { get; set; }
        MediaState MusicState { get; }
        TimeSpan MusicPosition { get; }
}

public sealed class FnaAudioBackend : IAudioBackend
{
        public IAudioVoice? CreateVoice(
                string assetKey,
                float volume,
                float pitch,
                float pan,
                bool looping
        )
        {
                SoundEffect effect = AssetManager.Load<SoundEffect>(assetKey).Value;
                SoundEffectInstance instance = effect.CreateInstance();
                instance.IsLooped = looping;
                instance.Volume = volume;
                instance.Pitch = pitch;
                instance.Pan = pan;
                instance.Play();
                if (instance.State != SoundState.Playing)
                {
                        instance.Dispose();
                        return null;
                }

                return new FnaAudioVoice(instance);
        }

        public void PlayMusic(string assetKey, float volume, bool looping)
        {
                Song song = AssetManager.Load<Song>(assetKey).Value;
                MediaPlayer.IsRepeating = looping;
                MediaPlayer.Volume = volume;
                MediaPlayer.Play(song);
        }

        public void StopMusic() => MediaPlayer.Stop();

        public void PauseMusic() => MediaPlayer.Pause();

        public void ResumeMusic() => MediaPlayer.Resume();

        public void SetMusicVolume(float volume) => MediaPlayer.Volume = volume;

        public bool IsMusicRepeating
        {
                get => MediaPlayer.IsRepeating;
                set => MediaPlayer.IsRepeating = value;
        }

        public MediaState MusicState => MediaPlayer.State;

        public TimeSpan MusicPosition => MediaPlayer.PlayPosition;
}

public sealed class FnaAudioVoice : IAudioVoice
{
        public readonly SoundEffectInstance _instance;

        public FnaAudioVoice(SoundEffectInstance instance) => _instance = instance;

        public SoundState State => _instance.IsDisposed ? SoundState.Stopped : _instance.State;

        public float Volume
        {
                get => _instance.IsDisposed ? 0f : _instance.Volume;
                set
                {
                        if (!_instance.IsDisposed)
                                _instance.Volume = value;
                }
        }

        public float Pitch
        {
                get => _instance.IsDisposed ? 0f : _instance.Pitch;
                set
                {
                        if (!_instance.IsDisposed)
                                _instance.Pitch = value;
                }
        }

        public float Pan
        {
                get => _instance.IsDisposed ? 0f : _instance.Pan;
                set
                {
                        if (!_instance.IsDisposed)
                                _instance.Pan = value;
                }
        }

        public void PausePlayback()
        {
                if (!_instance.IsDisposed)
                        _instance.Pause();
        }

        public void ResumePlayback()
        {
                if (!_instance.IsDisposed)
                        _instance.Resume();
        }

        public void StopPlayback()
        {
                if (!_instance.IsDisposed)
                        _instance.Stop();
        }

        public void Dispose()
        {
                if (!_instance.IsDisposed)
                        _instance.Dispose();
        }
}
