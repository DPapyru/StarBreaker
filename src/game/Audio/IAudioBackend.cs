#nullable enable

using System;

namespace StarBreaker.Audio;

public interface IAudioVoice : IDisposable
{
        float Volume { get; set; }

        float Pitch { get; set; }

        float Pan { get; set; }

        bool IsLooped { get; set; }

        AudioState State { get; }

        void Play();

        void Pause();

        void ResumePlayback();

        void StopPlayback();
}

public interface IAudioBackend
{
        bool IsAvailable { get; }

        AudioState MusicState { get; }

        IAudioVoice? CreateVoice(string key, string scope);

        void PlayMusic(string key, string scope, float volume, bool isLooping);

        void SetMusicVolume(float volume);

        void SetMusicLoop(bool isLooping);

        void PauseMusic();

        void ResumeMusic();

        void StopMusic();
}
