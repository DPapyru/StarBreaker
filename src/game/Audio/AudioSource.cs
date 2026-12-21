#nullable enable

namespace StarBreaker.Audio;

public enum AudioState
{
        Stopped = 0,
        Playing = 1,
        Paused = 2,
}

public readonly record struct AudioSource(
        string Key,
        float Volume = 1f,
        float Pitch = 0f,
        float Pan = 0f,
        bool Loop = false
);
