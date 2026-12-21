#nullable enable

using System;
using System.Diagnostics.CodeAnalysis;
using StarBreaker.Assets;

namespace StarBreaker.Audio;

public struct SoundSlot
{
        public IAudioVoice? Voice;
        public int Version;
        public string? Key;
        public string? Scope;
        public bool Active;
}

public static partial class AudioManager
{
        public static readonly int DefaultMaxSoundInstances = 64;
        public static readonly SoundSlot[] _soundSlots = new SoundSlot[DefaultMaxSoundInstances];
        public static IAudioBackend? _backend;

        public static bool IsInitialized => _backend is not null;

        public static int ActiveSoundCount
        {
                get
                {
                        int count = 0;
                        for (int i = 0; i < _soundSlots.Length; ++i)
                        {
                                if (_soundSlots[i].Active)
                                        count++;
                        }

                        return count;
                }
        }

        public static void Initialize(IAudioBackend? backend = null)
        {
                StopAllSounds();
                StopActiveMusic();
                _musicGeneration++;
                _backend = backend ?? new FnaAudioBackend();
        }

        public static void Shutdown()
        {
                StopAllSounds();
                StopActiveMusic();
                _musicGeneration++;
                _backend = null;
        }

        public static void Reset()
        {
                StopAllSounds();
                StopActiveMusic();
                _musicGeneration++;
                _backend = null;
                _musicVolume = 1f;
                _musicLoop = false;
        }

        public static SoundHandle PlaySound(
                string key,
                float volume = 1f,
                float pitch = 0f,
                float pan = 0f,
                bool loop = false,
                string scope = AssetScopes.Global
        ) => PlaySound(new AudioSource(key, volume, pitch, pan, loop), scope);

        public static SoundHandle PlaySound(in AudioSource source, string scope = AssetScopes.Global)
        {
                ValidateSource(source);
                string normalizedKey = AssetManager.NormalizeKey(source.Key);
                string normalizedScope = AssetManager.NormalizeScope(scope);
                IAudioBackend? backend = _backend;
                if (backend is null || !backend.IsAvailable)
                        return SoundHandle.None;

                int slotIndex = AcquireSoundSlot();
                if (slotIndex < 0)
                        return SoundHandle.None;

                IAudioVoice? voice = backend.CreateVoice(normalizedKey, normalizedScope);
                if (voice is null)
                        return SoundHandle.None;

                try
                {
                        voice.IsLooped = source.Loop;
                        voice.Volume = source.Volume;
                        voice.Pitch = source.Pitch;
                        voice.Pan = source.Pan;
                        voice.Play();
                }
                catch
                {
                        voice.Dispose();
                        throw;
                }

                ref SoundSlot slot = ref _soundSlots[slotIndex];
                slot.Voice = voice;
                slot.Version++;
                slot.Key = normalizedKey;
                slot.Scope = normalizedScope;
                slot.Active = true;
                return new SoundHandle(slotIndex + 1, slot.Version);
        }

        public static int AcquireSoundSlot()
        {
                for (int i = 0; i < _soundSlots.Length; ++i)
                {
                        ref SoundSlot slot = ref _soundSlots[i];
                        if (!slot.Active)
                                return i;
                        if (slot.Voice is null || slot.Voice.State == AudioState.Stopped)
                        {
                                ReleaseSoundSlot(ref slot);
                                return i;
                        }
                }

                return -1;
        }

        public static bool IsSoundValid(SoundHandle handle) => TryGetSoundVoice(handle, out _);

        public static AudioState GetSoundState(SoundHandle handle) =>
                TryGetSoundVoice(handle, out IAudioVoice? voice) ? voice.State : AudioState.Stopped;

        public static float GetSoundVolume(SoundHandle handle) => RequireSoundVoice(handle).Volume;

        public static void SetSoundVolume(SoundHandle handle, float volume)
        {
                ValidateVolume(volume);
                RequireSoundVoice(handle).Volume = volume;
        }

        public static float GetSoundPitch(SoundHandle handle) => RequireSoundVoice(handle).Pitch;

        public static void SetSoundPitch(SoundHandle handle, float pitch)
        {
                ValidatePitch(pitch);
                RequireSoundVoice(handle).Pitch = pitch;
        }

        public static float GetSoundPan(SoundHandle handle) => RequireSoundVoice(handle).Pan;

        public static void SetSoundPan(SoundHandle handle, float pan)
        {
                ValidatePan(pan);
                RequireSoundVoice(handle).Pan = pan;
        }

        public static bool PauseSound(SoundHandle handle)
        {
                if (!TryGetSoundVoice(handle, out IAudioVoice? voice) || voice.State != AudioState.Playing)
                        return false;

                voice.Pause();
                return true;
        }

        public static bool ResumeSound(SoundHandle handle)
        {
                if (!TryGetSoundVoice(handle, out IAudioVoice? voice) || voice.State != AudioState.Paused)
                        return false;

                voice.ResumePlayback();
                return true;
        }

        public static bool StopSound(SoundHandle handle)
        {
                if (!TryGetSoundSlot(handle, out int slotIndex))
                        return false;

                ref SoundSlot slot = ref _soundSlots[slotIndex];
                ReleaseSoundSlot(ref slot);
                return true;
        }

        public static int Update()
        {
                int released = 0;
                for (int i = 0; i < _soundSlots.Length; ++i)
                {
                        ref SoundSlot slot = ref _soundSlots[i];
                        if (!slot.Active)
                                continue;
                        if (slot.Voice is null || slot.Voice.State == AudioState.Stopped)
                        {
                                ReleaseSoundSlot(ref slot);
                                released++;
                        }
                }

                return released;
        }

        public static int StopSoundsInScope(string scope)
        {
                string normalizedScope = AssetManager.NormalizeScope(scope);
                int stopped = 0;
                for (int i = 0; i < _soundSlots.Length; ++i)
                {
                        ref SoundSlot slot = ref _soundSlots[i];
                        if (!slot.Active || !string.Equals(slot.Scope, normalizedScope, StringComparison.Ordinal))
                                continue;
                        ReleaseSoundSlot(ref slot);
                        stopped++;
                }

                return stopped;
        }

        public static int StopAllSounds()
        {
                int stopped = 0;
                for (int i = 0; i < _soundSlots.Length; ++i)
                {
                        ref SoundSlot slot = ref _soundSlots[i];
                        if (!slot.Active)
                                continue;
                        ReleaseSoundSlot(ref slot);
                        stopped++;
                }

                return stopped;
        }

        public static bool TryGetSoundSlot(SoundHandle handle, out int slotIndex)
        {
                slotIndex = handle.Slot - 1;
                bool inRange = handle.Slot > 0 && handle.Slot <= _soundSlots.Length && handle.Version > 0;
                if (!inRange)
                        return false;

                ref SoundSlot slot = ref _soundSlots[slotIndex];
                return slot.Active && slot.Version == handle.Version && slot.Voice is not null;
        }

        public static bool TryGetSoundVoice(SoundHandle handle, [NotNullWhen(true)] out IAudioVoice? voice)
        {
                if (TryGetSoundSlot(handle, out int slotIndex))
                {
                        voice = _soundSlots[slotIndex].Voice;
                        return voice is not null;
                }

                voice = null;
                return false;
        }

        public static IAudioVoice RequireSoundVoice(SoundHandle handle)
        {
                if (TryGetSoundVoice(handle, out IAudioVoice? voice))
                        return voice;

                throw new InvalidOperationException($"Sound handle {handle} is no longer active.");
        }

        public static void ReleaseSoundSlot(ref SoundSlot slot)
        {
                IAudioVoice? voice = slot.Voice;
                slot.Active = false;
                slot.Voice = null;
                slot.Key = null;
                slot.Scope = null;
                if (voice is null)
                        return;

                if (voice.State != AudioState.Stopped)
                        voice.StopPlayback();
                voice.Dispose();
        }

        public static void ValidateSource(in AudioSource source)
        {
                ArgumentException.ThrowIfNullOrWhiteSpace(source.Key);
                ValidateVolume(source.Volume);
                ValidatePitch(source.Pitch);
                ValidatePan(source.Pan);
        }

        public static void ValidateVolume(float volume)
        {
                if (volume < 0f || volume > 1f)
                        throw new ArgumentOutOfRangeException(nameof(volume), volume, "Volume must be between 0 and 1.");
        }

        public static void ValidatePitch(float pitch)
        {
                if (pitch < -1f || pitch > 1f)
                        throw new ArgumentOutOfRangeException(nameof(pitch), pitch, "Pitch must be between -1 and 1.");
        }

        public static void ValidatePan(float pan)
        {
                if (pan < -1f || pan > 1f)
                        throw new ArgumentOutOfRangeException(nameof(pan), pan, "Pan must be between -1 and 1.");
        }
}
