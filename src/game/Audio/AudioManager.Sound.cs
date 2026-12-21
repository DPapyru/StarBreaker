#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Xna.Framework.Audio;
using StarBreaker.Assets;

namespace StarBreaker.Audio;

public readonly record struct SoundHandle(int SlotIndex, long InstanceId)
{
        public static readonly SoundHandle Invalid = new(-1, 0);

        public bool IsValid => SlotIndex >= 0 && InstanceId > 0;
}

public sealed class SoundSlot
{
        public long InstanceId;
        public string AssetKey = string.Empty;
        public IAudioVoice? Voice;
}

public static partial class AudioManager
{
        public static readonly List<SoundSlot?> _soundSlots = new();
        public static readonly List<int> _freeSoundSlots = new();
        public static long _nextSoundInstanceId = 1;

        public static int ActiveSoundCount
        {
                get
                {
                        int count = 0;
                        for (int i = 0; i < _soundSlots.Count; ++i)
                        {
                                SoundSlot? slot = _soundSlots[i];
                                if (slot?.Voice is IAudioVoice voice && voice.State != SoundState.Stopped)
                                        count++;
                        }

                        return count;
                }
        }

        public static SoundHandle PlaySound(
                string assetKey,
                float volume = 1f,
                float pitch = 0f,
                float pan = 0f,
                bool loop = false
        )
        {
                string normalizedKey = AssetManager.NormalizeKey(assetKey);
                ValidateVolume(volume);
                ValidatePitch(pitch);
                ValidatePan(pan);
                ReapFinishedVoices();

                int slotIndex = AcquireSoundSlot();
                IAudioVoice? voice = Backend.CreateVoice(normalizedKey, volume, pitch, pan, loop);
                if (voice is null)
                {
                        ReleaseSoundSlot(slotIndex);
                        return SoundHandle.Invalid;
                }

                SoundSlot slot = _soundSlots[slotIndex] ??= new SoundSlot();
                slot.InstanceId = _nextSoundInstanceId++;
                slot.AssetKey = normalizedKey;
                slot.Voice = voice;
                return new SoundHandle(slotIndex, slot.InstanceId);
        }

        public static bool TryGetActiveVoice(SoundHandle handle, [NotNullWhen(true)] out SoundSlot? slot)
        {
                slot = null;
                if ((uint)handle.SlotIndex >= (uint)_soundSlots.Count)
                        return false;

                SoundSlot? candidate = _soundSlots[handle.SlotIndex];
                if (candidate is null || candidate.InstanceId != handle.InstanceId || candidate.Voice is null)
                        return false;

                if (candidate.Voice.State == SoundState.Stopped)
                {
                        ReleaseSoundSlot(handle.SlotIndex);
                        return false;
                }

                slot = candidate;
                return true;
        }

        public static bool SetVolume(SoundHandle handle, float volume)
        {
                ValidateVolume(volume);
                if (!TryGetActiveVoice(handle, out SoundSlot? slot))
                        return false;

                slot.Voice!.Volume = volume;
                return true;
        }

        public static bool SetPitch(SoundHandle handle, float pitch)
        {
                ValidatePitch(pitch);
                if (!TryGetActiveVoice(handle, out SoundSlot? slot))
                        return false;

                slot.Voice!.Pitch = pitch;
                return true;
        }

        public static bool SetPan(SoundHandle handle, float pan)
        {
                ValidatePan(pan);
                if (!TryGetActiveVoice(handle, out SoundSlot? slot))
                        return false;

                slot.Voice!.Pan = pan;
                return true;
        }

        public static bool PauseSound(SoundHandle handle)
        {
                if (!TryGetActiveVoice(handle, out SoundSlot? slot))
                        return false;

                slot.Voice!.PausePlayback();
                return true;
        }

        public static bool ResumeSound(SoundHandle handle)
        {
                if (!TryGetActiveVoice(handle, out SoundSlot? slot))
                        return false;

                slot.Voice!.ResumePlayback();
                return true;
        }

        public static bool StopSound(SoundHandle handle)
        {
                if (!TryGetActiveVoice(handle, out SoundSlot? slot))
                        return false;

                slot.Voice!.StopPlayback();
                ReleaseSoundSlot(handle.SlotIndex);
                return true;
        }

        public static SoundState GetSoundState(SoundHandle handle)
        {
                if (!TryGetActiveVoice(handle, out SoundSlot? slot))
                        return SoundState.Stopped;

                return slot.Voice!.State;
        }

        public static bool IsSoundPlaying(SoundHandle handle) => GetSoundState(handle) == SoundState.Playing;

        public static int SetVolume(string assetKey, float volume)
        {
                string normalizedKey = AssetManager.NormalizeKey(assetKey);
                ValidateVolume(volume);
                int affected = 0;
                for (int i = 0; i < _soundSlots.Count; ++i)
                {
                        if (!TryGetSlotForBulk(normalizedKey, i, out SoundSlot? slot))
                                continue;

                        slot.Voice!.Volume = volume;
                        affected++;
                }

                return affected;
        }

        public static int SetPitch(string assetKey, float pitch)
        {
                string normalizedKey = AssetManager.NormalizeKey(assetKey);
                ValidatePitch(pitch);
                int affected = 0;
                for (int i = 0; i < _soundSlots.Count; ++i)
                {
                        if (!TryGetSlotForBulk(normalizedKey, i, out SoundSlot? slot))
                                continue;

                        slot.Voice!.Pitch = pitch;
                        affected++;
                }

                return affected;
        }

        public static int SetPan(string assetKey, float pan)
        {
                string normalizedKey = AssetManager.NormalizeKey(assetKey);
                ValidatePan(pan);
                int affected = 0;
                for (int i = 0; i < _soundSlots.Count; ++i)
                {
                        if (!TryGetSlotForBulk(normalizedKey, i, out SoundSlot? slot))
                                continue;

                        slot.Voice!.Pan = pan;
                        affected++;
                }

                return affected;
        }

        public static int StopSounds(string assetKey)
        {
                string normalizedKey = AssetManager.NormalizeKey(assetKey);
                int affected = 0;
                for (int i = 0; i < _soundSlots.Count; ++i)
                {
                        if (!TryGetSlotForBulk(normalizedKey, i, out SoundSlot? slot))
                                continue;

                        slot.Voice!.StopPlayback();
                        ReleaseSoundSlot(i);
                        affected++;
                }

                return affected;
        }

        public static void StopAllSounds()
        {
                for (int i = 0; i < _soundSlots.Count; ++i)
                {
                        SoundSlot? slot = _soundSlots[i];
                        if (slot?.Voice is IAudioVoice voice)
                                voice.Dispose();
                }

                _soundSlots.Clear();
                _freeSoundSlots.Clear();
        }

        public static void ReapFinishedVoices()
        {
                for (int i = 0; i < _soundSlots.Count; ++i)
                {
                        SoundSlot? slot = _soundSlots[i];
                        if (slot is null)
                                continue;

                        if (slot.Voice is null || slot.Voice.State == SoundState.Stopped)
                                ReleaseSoundSlot(i);
                }
        }

        public static int AcquireSoundSlot()
        {
                if (_freeSoundSlots.Count > 0)
                {
                        int last = _freeSoundSlots.Count - 1;
                        int index = _freeSoundSlots[last];
                        _freeSoundSlots.RemoveAt(last);
                        return index;
                }

                int newIndex = _soundSlots.Count;
                _soundSlots.Add(null);
                return newIndex;
        }

        public static void ReleaseSoundSlot(int slotIndex)
        {
                SoundSlot? slot = _soundSlots[slotIndex];
                if (slot?.Voice is IAudioVoice voice)
                        voice.Dispose();

                _soundSlots[slotIndex] = null;
                _freeSoundSlots.Add(slotIndex);
        }

        public static bool TryGetSlotForBulk(
                string normalizedKey,
                int slotIndex,
                [NotNullWhen(true)] out SoundSlot? slot
        )
        {
                slot = _soundSlots[slotIndex];
                if (
                        slot?.Voice is not IAudioVoice voice
                        || !string.Equals(slot.AssetKey, normalizedKey, StringComparison.Ordinal)
                )
                {
                        slot = null;
                        return false;
                }

                if (voice.State == SoundState.Stopped)
                {
                        ReleaseSoundSlot(slotIndex);
                        slot = null;
                        return false;
                }

                return true;
        }
}
