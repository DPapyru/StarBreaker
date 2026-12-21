#nullable enable

using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework.Audio;
using Microsoft.Xna.Framework.Media;
using StarBreaker.Audio;
using Xunit;

namespace StarBreaker.Tests.Unit;

/// <summary>
/// 验证 AudioManager 的音效实例池、结构体句柄、实时参数修改、批量控制与音乐状态委托行为。
/// </summary>
[Collection("StaticSystems")]
public sealed class AudioManagerTests : IDisposable
{
        /// <summary>
        /// 测试专用的音频后端替身，用于记录调用并避免依赖原生音频设备。
        /// </summary>
        private readonly FakeAudioBackend _backend = new();

        /// <summary>
        /// 在每个测试执行前注入测试音频后端。
        /// </summary>
        public AudioManagerTests() => AudioManager.Initialize(_backend);

        /// <summary>
        /// 在每个测试执行后关闭并重置 AudioManager 静态状态。
        /// </summary>
        public void Dispose() => AudioManager.Shutdown();

        /// <summary>
        /// 验证同一音效可创建多个独立实例，并可通过各自结构体句柄实时修改音量、音高与声像。
        /// </summary>
        [Fact]
        public void PlaySound_CreatesIndependentVoicesAndAllowsLiveParameterChanges()
        {
                SoundHandle first = AudioManager.PlaySound("sfx\\hit", 0.8f, 0.2f, -0.4f, true);
                SoundHandle second = AudioManager.PlaySound("sfx/hit", 0.5f, -0.1f, 0.3f);

                Assert.True(first.IsValid);
                Assert.True(second.IsValid);
                Assert.NotEqual(first, second);
                Assert.Equal(2, AudioManager.ActiveSoundCount);
                Assert.Equal(["sfx/hit", "sfx/hit"], _backend.CreatedKeys);
                FakeAudioVoice firstVoice = _backend.Voices[0];
                FakeAudioVoice secondVoice = _backend.Voices[1];
                Assert.Equal(0.8f, firstVoice.Volume);
                Assert.Equal(0.2f, firstVoice.Pitch);
                Assert.Equal(-0.4f, firstVoice.Pan);
                Assert.True(firstVoice.IsLooped);
                Assert.Equal(0.5f, secondVoice.Volume);

                Assert.True(AudioManager.SetVolume(first, 0.25f));
                Assert.True(AudioManager.SetPitch(first, 0.7f));
                Assert.True(AudioManager.SetPan(first, 0.9f));
                Assert.Equal(0.25f, firstVoice.Volume);
                Assert.Equal(0.7f, firstVoice.Pitch);
                Assert.Equal(0.9f, firstVoice.Pan);
                Assert.Equal(0.5f, secondVoice.Volume);
                Assert.Equal(-0.1f, secondVoice.Pitch);
                Assert.Equal(0.3f, secondVoice.Pan);
                Assert.False(AudioManager.SetPitch(SoundHandle.Invalid, 0f));
        }

        /// <summary>
        /// 验证按资产 Key 批量修改与停止只影响匹配的活跃实例，且暂停与恢复正常工作。
        /// </summary>
        [Fact]
        public void BulkControls_AffectOnlyMatchingActiveInstances()
        {
                SoundHandle hitA = AudioManager.PlaySound("sfx/hit");
                SoundHandle hitB = AudioManager.PlaySound("sfx/hit");
                SoundHandle other = AudioManager.PlaySound("sfx/other");

                Assert.Equal(2, AudioManager.SetPitch("sfx/hit", 0.4f));
                Assert.Equal(2, AudioManager.SetVolume("sfx/hit", 0.3f));
                Assert.Equal(2, AudioManager.SetPan("sfx/hit", -0.2f));
                Assert.Equal(0.4f, _backend.Voices[0].Pitch);
                Assert.Equal(0.4f, _backend.Voices[1].Pitch);
                Assert.Equal(0f, _backend.Voices[2].Pitch);
                Assert.Equal(0.3f, _backend.Voices[0].Volume);
                Assert.Equal(0.3f, _backend.Voices[1].Volume);
                Assert.Equal(1f, _backend.Voices[2].Volume);
                Assert.Equal(-0.2f, _backend.Voices[1].Pan);
                Assert.Equal(0f, _backend.Voices[2].Pan);

                Assert.True(AudioManager.PauseSound(hitA));
                Assert.Equal(SoundState.Paused, AudioManager.GetSoundState(hitA));
                Assert.False(AudioManager.IsSoundPlaying(hitA));
                Assert.True(AudioManager.ResumeSound(hitA));
                Assert.True(AudioManager.IsSoundPlaying(hitA));

                Assert.Equal(2, AudioManager.StopSounds("sfx/hit"));
                Assert.Equal(1, AudioManager.ActiveSoundCount);
                Assert.Equal(SoundState.Stopped, AudioManager.GetSoundState(hitA));
                Assert.False(AudioManager.SetVolume(hitB, 0.5f));
                Assert.True(AudioManager.IsSoundPlaying(other));
                Assert.Equal(1, _backend.Voices[0].DisposeCount);
        }

        /// <summary>
        /// 验证播放结束后通过 Update 回收槽位，旧句柄失效且新播放复用槽位但生成新实例编号。
        /// </summary>
        [Fact]
        public void Update_ReapsFinishedVoicesAndInvalidatesStaleHandles()
        {
                SoundHandle first = AudioManager.PlaySound("sfx/hit");
                SoundHandle second = AudioManager.PlaySound("sfx/hit");
                FakeAudioVoice firstVoice = _backend.Voices[0];
                firstVoice.State = SoundState.Stopped;

                AudioManager.Update();
                Assert.Equal(1, AudioManager.ActiveSoundCount);
                Assert.False(AudioManager.SetPitch(first, 0.3f));
                Assert.Equal(1, firstVoice.DisposeCount);

                SoundHandle reused = AudioManager.PlaySound("sfx/hit");
                Assert.True(reused.IsValid);
                Assert.Equal(first.SlotIndex, reused.SlotIndex);
                Assert.NotEqual(first.InstanceId, reused.InstanceId);
                Assert.Equal(2, AudioManager.ActiveSoundCount);
                Assert.True(AudioManager.IsSoundPlaying(second));
                Assert.True(AudioManager.IsSoundPlaying(reused));
                Assert.True(AudioManager.StopSound(second));
                Assert.Equal(1, AudioManager.ActiveSoundCount);
                Assert.Equal(1, _backend.Voices[1].DisposeCount);
        }

        /// <summary>
        /// 验证后端无法创建实例时返回无效句柄且不泄漏槽位。
        /// </summary>
        [Fact]
        public void PlaySound_ReturnsInvalidWhenBackendFailsToCreateVoice()
        {
                _backend.FailVoiceCreation = true;
                SoundHandle failed = AudioManager.PlaySound("sfx/hit");
                Assert.Equal(SoundHandle.Invalid, failed);
                Assert.False(failed.IsValid);
                Assert.Equal(0, AudioManager.ActiveSoundCount);

                _backend.FailVoiceCreation = false;
                SoundHandle valid = AudioManager.PlaySound("sfx/hit");
                Assert.True(valid.IsValid);
                Assert.Equal(0, valid.SlotIndex);
                Assert.Equal(1, AudioManager.ActiveSoundCount);
        }

        /// <summary>
        /// 验证非法音量、音高、声像与资产 Key 在执行前被拒绝且不创建实例。
        /// </summary>
        [Fact]
        public void InvalidArguments_AreRejected()
        {
                Assert.Throws<ArgumentOutOfRangeException>(() => AudioManager.PlaySound("sfx/hit", -0.1f));
                Assert.Throws<ArgumentOutOfRangeException>(() => AudioManager.PlaySound("sfx/hit", pitch: 1.1f));
                Assert.Throws<ArgumentOutOfRangeException>(() => AudioManager.PlaySound("sfx/hit", pan: -1.1f));
                Assert.Throws<ArgumentException>(() => AudioManager.PlaySound("../escape"));
                Assert.ThrowsAny<ArgumentException>(() => AudioManager.PlaySound(" "));
                Assert.Throws<ArgumentOutOfRangeException>(() => AudioManager.SetMusicVolume(1.1f));
                Assert.Empty(_backend.Voices);
        }

        /// <summary>
        /// 验证音乐播放、音量、暂停恢复、循环与停止操作正确委托后端并同步管理状态。
        /// </summary>
        [Fact]
        public void MusicControls_TrackStateAndDelegateToBackend()
        {
                AudioManager.PlayMusic("music\\theme", 0.6f, loop: true);
                Assert.Equal("music/theme", AudioManager.CurrentMusicKey);
                Assert.Equal("music/theme", _backend.MusicKey);
                Assert.Equal(0.6f, AudioManager.MusicVolume);
                Assert.Equal(0.6f, _backend.AppliedMusicVolume);
                Assert.True(AudioManager.IsMusicRepeating);
                Assert.True(_backend.IsMusicRepeating);
                Assert.Equal(MediaState.Playing, AudioManager.MusicState);

                AudioManager.SetMusicVolume(0.35f);
                Assert.Equal(0.35f, _backend.AppliedMusicVolume);
                AudioManager.PauseMusic();
                Assert.Equal(MediaState.Paused, AudioManager.MusicState);
                AudioManager.ResumeMusic();
                Assert.Equal(MediaState.Playing, AudioManager.MusicState);
                AudioManager.IsMusicRepeating = false;
                Assert.False(_backend.IsMusicRepeating);

                _backend.MusicPosition = TimeSpan.FromSeconds(12);
                Assert.Equal(TimeSpan.FromSeconds(12), AudioManager.MusicPosition);

                AudioManager.StopMusic();
                Assert.Null(AudioManager.CurrentMusicKey);
                Assert.Equal(MediaState.Stopped, AudioManager.MusicState);
                Assert.Equal(["play", "volume", "pause", "resume", "stop"], _backend.MusicCalls);
        }

        /// <summary>
        /// 验证 Shutdown 会释放全部音效实例、停止音乐并清空音乐与句柄状态。
        /// </summary>
        [Fact]
        public void Shutdown_DisposesVoicesStopsMusicAndClearsState()
        {
                SoundHandle handle = AudioManager.PlaySound("sfx/hit");
                AudioManager.PlayMusic("music/theme", 0.5f, loop: true);
                FakeAudioVoice voice = _backend.Voices[0];

                AudioManager.Shutdown();

                Assert.Equal(SoundState.Stopped, voice.State);
                Assert.Equal(1, voice.DisposeCount);
                Assert.Equal(0, AudioManager.ActiveSoundCount);
                Assert.False(AudioManager.SetPitch(handle, 0.1f));
                Assert.Null(AudioManager.CurrentMusicKey);
                Assert.Equal(MediaState.Stopped, AudioManager.MusicState);
                Assert.Equal(1f, AudioManager.MusicVolume);
                Assert.False(AudioManager.IsMusicRepeating);
                Assert.Equal(["play", "stop"], _backend.MusicCalls);
        }

        private sealed class FakeAudioVoice : IAudioVoice
        {
                public SoundState State { get; set; } = SoundState.Playing;
                public float Volume { get; set; }
                public float Pitch { get; set; }
                public float Pan { get; set; }
                public bool IsLooped { get; set; }
                public int DisposeCount { get; private set; }

                public void PausePlayback()
                {
                        if (State == SoundState.Playing)
                                State = SoundState.Paused;
                }

                public void ResumePlayback()
                {
                        if (State == SoundState.Paused)
                                State = SoundState.Playing;
                }

                public void StopPlayback() => State = SoundState.Stopped;

                public void Dispose()
                {
                        DisposeCount++;
                        State = SoundState.Stopped;
                }
        }

        private sealed class FakeAudioBackend : IAudioBackend
        {
                public readonly List<string> CreatedKeys = new();
                public readonly List<FakeAudioVoice> Voices = new();
                public readonly List<string> MusicCalls = new();
                public bool FailVoiceCreation { get; set; }
                public bool IsMusicRepeating { get; set; }
                public MediaState MusicState { get; private set; } = MediaState.Stopped;
                public TimeSpan MusicPosition { get; set; }
                public float AppliedMusicVolume { get; private set; } = 1f;
                public string? MusicKey { get; private set; }

                public IAudioVoice? CreateVoice(
                        string assetKey,
                        float volume,
                        float pitch,
                        float pan,
                        bool looping
                )
                {
                        if (FailVoiceCreation)
                                return null;

                        var voice = new FakeAudioVoice
                        {
                                Volume = volume,
                                Pitch = pitch,
                                Pan = pan,
                                IsLooped = looping,
                        };
                        CreatedKeys.Add(assetKey);
                        Voices.Add(voice);
                        return voice;
                }

                public void PlayMusic(string assetKey, float volume, bool looping)
                {
                        MusicCalls.Add("play");
                        MusicKey = assetKey;
                        AppliedMusicVolume = volume;
                        IsMusicRepeating = looping;
                        MusicState = MediaState.Playing;
                        MusicPosition = TimeSpan.Zero;
                }

                public void StopMusic()
                {
                        MusicCalls.Add("stop");
                        MusicState = MediaState.Stopped;
                }

                public void PauseMusic()
                {
                        MusicCalls.Add("pause");
                        if (MusicState == MediaState.Playing)
                                MusicState = MediaState.Paused;
                }

                public void ResumeMusic()
                {
                        MusicCalls.Add("resume");
                        if (MusicState == MediaState.Paused)
                                MusicState = MediaState.Playing;
                }

                public void SetMusicVolume(float volume)
                {
                        MusicCalls.Add("volume");
                        AppliedMusicVolume = volume;
                }
        }
}
