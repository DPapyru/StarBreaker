#nullable enable

using System;

namespace StarBreaker.Audio;

public readonly struct SoundHandle : IEquatable<SoundHandle>
{
        public static readonly SoundHandle None;

        public SoundHandle(int slot, int version)
        {
                Slot = slot;
                Version = version;
        }

        public int Slot { get; }

        public int Version { get; }

        public bool IsValid => AudioManager.IsSoundValid(this);

        public AudioState State => AudioManager.GetSoundState(this);

        public bool IsPlaying => State == AudioState.Playing;

        public bool IsPaused => State == AudioState.Paused;

        public float Volume
        {
                get => AudioManager.GetSoundVolume(this);
                set => AudioManager.SetSoundVolume(this, value);
        }

        public float Pitch
        {
                get => AudioManager.GetSoundPitch(this);
                set => AudioManager.SetSoundPitch(this, value);
        }

        public float Pan
        {
                get => AudioManager.GetSoundPan(this);
                set => AudioManager.SetSoundPan(this, value);
        }

        public bool Pause() => AudioManager.PauseSound(this);

        public bool Resume() => AudioManager.ResumeSound(this);

        public bool Stop() => AudioManager.StopSound(this);

        public bool Equals(SoundHandle other) => Slot == other.Slot && Version == other.Version;

        public override bool Equals(object? obj) => obj is SoundHandle other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(Slot, Version);

        public static bool operator ==(SoundHandle left, SoundHandle right) => left.Equals(right);

        public static bool operator !=(SoundHandle left, SoundHandle right) => !left.Equals(right);
}
