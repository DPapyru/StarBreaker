#nullable enable

using System;
using Microsoft.Xna.Framework.Audio;

namespace StarBreaker.Audio;

public sealed class FnaAudioVoice : IAudioVoice
{
        public SoundEffectInstance _instance;

        public FnaAudioVoice(SoundEffectInstance instance)
        {
                ArgumentNullException.ThrowIfNull(instance);
                _instance = instance;
        }

        public float Volume
        {
                get => _instance.Volume;
                set => _instance.Volume = value;
        }

        public float Pitch
        {
                get => _instance.Pitch;
                set => _instance.Pitch = value;
        }

        public float Pan
        {
                get => _instance.Pan;
                set => _instance.Pan = value;
        }

        public bool IsLooped
        {
                get => _instance.IsLooped;
                set => _instance.IsLooped = value;
        }

        public AudioState State
        {
                get
                {
                        if (_instance.IsDisposed)
                                return AudioState.Stopped;

                        return _instance.State switch
                        {
                                SoundState.Playing => AudioState.Playing,
                                SoundState.Paused => AudioState.Paused,
                                _ => AudioState.Stopped,
                        };
                }
        }

        public void Play()
        {
                if (!_instance.IsDisposed)
                        _instance.Play();
        }

        public void Pause()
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
                        _instance.Stop(true);
        }

        public void Dispose()
        {
                if (!_instance.IsDisposed)
                        _instance.Dispose();
        }
}
