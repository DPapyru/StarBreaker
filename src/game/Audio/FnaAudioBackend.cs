#nullable enable

using Microsoft.Xna.Framework.Audio;
using Microsoft.Xna.Framework.Media;
using StarBreaker.Assets;

namespace StarBreaker.Audio;

public sealed class FnaAudioBackend : IAudioBackend
{
        public bool IsAvailable { get; set; } = true;

        public AudioState MusicState
        {
                get
                {
                        if (!IsAvailable)
                                return AudioState.Stopped;

                        return MediaPlayer.State switch
                        {
                                MediaState.Playing => AudioState.Playing,
                                MediaState.Paused => AudioState.Paused,
                                _ => AudioState.Stopped,
                        };
                }
        }

        public IAudioVoice? CreateVoice(string key, string scope)
        {
                if (!IsAvailable)
                        return null;

                try
                {
                        SoundEffect effect = AssetManager.Load<SoundEffect>(key, scope).Value;
                        return new FnaAudioVoice(effect.CreateInstance());
                }
                catch (NoAudioHardwareException)
                {
                        IsAvailable = false;
                        return null;
                }
        }

        public void PlayMusic(string key, string scope, float volume, bool isLooping)
        {
                if (!IsAvailable)
                        return;

                try
                {
                        Song song = AssetManager.Load<Song>(key, scope).Value;
                        MediaPlayer.IsRepeating = isLooping;
                        MediaPlayer.Volume = volume;
                        MediaPlayer.Play(song);
                }
                catch (NoAudioHardwareException)
                {
                        IsAvailable = false;
                }
        }

        public void SetMusicVolume(float volume)
        {
                if (IsAvailable)
                        MediaPlayer.Volume = volume;
        }

        public void SetMusicLoop(bool isLooping)
        {
                if (IsAvailable)
                        MediaPlayer.IsRepeating = isLooping;
        }

        public void PauseMusic()
        {
                if (IsAvailable)
                        MediaPlayer.Pause();
        }

        public void ResumeMusic()
        {
                if (IsAvailable)
                        MediaPlayer.Resume();
        }

        public void StopMusic()
        {
                if (IsAvailable)
                        MediaPlayer.Stop();
        }
}
