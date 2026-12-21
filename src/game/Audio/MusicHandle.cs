#nullable enable

using System;

namespace StarBreaker.Audio;

public readonly struct MusicHandle : IEquatable<MusicHandle>
{
        public static readonly MusicHandle None;

        public MusicHandle(int generation) => Generation = generation;

        public int Generation { get; }

        public bool IsValid => AudioManager.IsMusicValid(this);

        public AudioState State => AudioManager.GetMusicState(this);

        public bool IsPlaying => State == AudioState.Playing;

        public bool IsPaused => State == AudioState.Paused;

        public float Volume
        {
                get => AudioManager.GetMusicVolume(this);
                set => AudioManager.SetMusicVolume(this, value);
        }

        public bool Loop
        {
                get => AudioManager.GetMusicLoop(this);
                set => AudioManager.SetMusicLoop(this, value);
        }

        public bool Pause() => AudioManager.PauseMusic(this);

        public bool Resume() => AudioManager.ResumeMusic(this);

        public bool Stop() => AudioManager.StopMusic(this);

        public bool Equals(MusicHandle other) => Generation == other.Generation;

        public override bool Equals(object? obj) => obj is MusicHandle other && Equals(other);

        public override int GetHashCode() => Generation;

        public static bool operator ==(MusicHandle left, MusicHandle right) => left.Equals(right);

        public static bool operator !=(MusicHandle left, MusicHandle right) => !left.Equals(right);
}
