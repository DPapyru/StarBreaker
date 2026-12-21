#nullable enable

using System;
using System.Collections.Generic;
using StarBreaker.Assets;
using StarBreaker.Audio;
using Xunit;

namespace StarBreaker.Tests.Unit;

/// <summary>
/// 验证 AudioManager 的音效实例池、结构体句柄控制、音乐切换与无头后端协作行为的单元测试。
/// </summary>
[Collection("StaticSystems")]
public sealed class AudioManagerTests : IDisposable
{
        /// <summary>
        /// 记录每次播放请求的假音频后端，用于无头验证 AudioManager 对后端的调用行为。
        /// </summary>
        public sealed class FakeAudioBackend : IAudioBackend
        {
                /// <summary>
                /// 获取或设置后端是否可用。
                /// </summary>
                public bool IsAvailable { get; set; } = true;

                /// <summary>
                /// 获取或设置当前音乐状态。
                /// </summary>
                public AudioState MusicState { get; set; }

                /// <summary>
                /// 获取已创建的音效实例列表。
                /// </summary>
                public List<FakeAudioVoice> Voices { get; } = new();

                /// <summary>
                /// 获取按创建顺序记录的资产键列表。
                /// </summary>
                public List<string> CreatedKeys { get; } = new();

                /// <summary>
                /// 获取按创建顺序记录的资产作用域列表。
                /// </summary>
                public List<string> CreatedScopes { get; } = new();

                /// <summary>
                /// 获取最近一次播放音乐使用的资产键。
                /// </summary>
                public string? MusicKey { get; set; }

                /// <summary>
                /// 获取最近一次播放音乐使用的资产作用域。
                /// </summary>
                public string? MusicScope { get; set; }

                /// <summary>
                /// 获取最近一次播放音乐使用的音量。
                /// </summary>
                public float MusicVolume { get; set; }

                /// <summary>
                /// 获取最近一次播放音乐使用的循环标志。
                /// </summary>
                public bool MusicLoop { get; set; }

                /// <summary>
                /// 获取或设置假后端记录的停止音乐调用次数。
                /// </summary>
                public int StopMusicCallCount { get; set; }

                /// <summary>
                /// 创建一个假音效实例并记录传入的键与作用域。
                /// </summary>
                /// <param name="key">规范化的资产键。</param>
                /// <param name="scope">规范化的资产作用域。</param>
                /// <returns>新建的假音效实例；后端不可用时返回 null。</returns>
                public IAudioVoice? CreateVoice(string key, string scope)
                {
                        CreatedKeys.Add(key);
                        CreatedScopes.Add(scope);
                        if (!IsAvailable)
                                return null;

                        var voice = new FakeAudioVoice();
                        Voices.Add(voice);
                        return voice;
                }

                /// <summary>
                /// 记录播放音乐请求并进入播放状态。
                /// </summary>
                /// <param name="key">规范化的资产键。</param>
                /// <param name="scope">规范化的资产作用域。</param>
                /// <param name="volume">初始音量。</param>
                /// <param name="isLooping">是否循环播放。</param>
                public void PlayMusic(string key, string scope, float volume, bool isLooping)
                {
                        MusicKey = key;
                        MusicScope = scope;
                        MusicVolume = volume;
                        MusicLoop = isLooping;
                        MusicState = AudioState.Playing;
                }

                /// <summary>
                /// 更新假后端记录的音乐音量。
                /// </summary>
                /// <param name="volume">新的音乐音量。</param>
                public void SetMusicVolume(float volume) => MusicVolume = volume;

                /// <summary>
                /// 更新假后端记录的音乐循环标志。
                /// </summary>
                /// <param name="isLooping">新的循环标志。</param>
                public void SetMusicLoop(bool isLooping) => MusicLoop = isLooping;

                /// <summary>
                /// 将假后端音乐状态切换为暂停。
                /// </summary>
                public void PauseMusic() => MusicState = AudioState.Paused;

                /// <summary>
                /// 将假后端音乐状态切换为播放。
                /// </summary>
                public void ResumeMusic() => MusicState = AudioState.Playing;

                /// <summary>
                /// 将假后端音乐状态切换为停止并累加调用次数。
                /// </summary>
                public void StopMusic()
                {
                        MusicState = AudioState.Stopped;
                        StopMusicCallCount++;
                }
        }

        /// <summary>
        /// 可手动驱动的假音效实例，用于验证属性写入、状态流转与释放次数。
        /// </summary>
        public sealed class FakeAudioVoice : IAudioVoice
        {
                /// <summary>
                /// 获取或设置当前音量。
                /// </summary>
                public float Volume { get; set; } = 1f;

                /// <summary>
                /// 获取或设置当前音高。
                /// </summary>
                public float Pitch { get; set; }

                /// <summary>
                /// 获取或设置当前声像。
                /// </summary>
                public float Pan { get; set; }

                /// <summary>
                /// 获取或设置是否循环播放。
                /// </summary>
                public bool IsLooped { get; set; }

                /// <summary>
                /// 获取或设置当前播放状态。
                /// </summary>
                public AudioState State { get; set; } = AudioState.Stopped;

                /// <summary>
                /// 获取 Play 被调用的次数。
                /// </summary>
                public int PlayCount { get; set; }

                /// <summary>
                /// 获取 Stop 被调用的次数。
                /// </summary>
                public int StopCount { get; set; }

                /// <summary>
                /// 获取 Dispose 被调用的次数。
                /// </summary>
                public int DisposeCount { get; set; }

                /// <summary>
                /// 将假实例切换为播放状态并累加播放次数。
                /// </summary>
                public void Play()
                {
                        State = AudioState.Playing;
                        PlayCount++;
                }

                /// <summary>
                /// 在播放状态下将假实例切换为暂停状态。
                /// </summary>
                public void Pause()
                {
                        if (State == AudioState.Playing)
                                State = AudioState.Paused;
                }

                /// <summary>
                /// 在暂停状态下将假实例恢复为播放状态。
                /// </summary>
                public void ResumePlayback()
                {
                        if (State == AudioState.Paused)
                                State = AudioState.Playing;
                }

                /// <summary>
                /// 将假实例切换为停止状态并累加停止次数。
                /// </summary>
                public void StopPlayback()
                {
                        State = AudioState.Stopped;
                        StopCount++;
                }

                /// <summary>
                /// 累加释放次数以验证 AudioManager 的清理行为。
                /// </summary>
                public void Dispose() => DisposeCount++;
        }

        /// <summary>
        /// 在每个测试前清理 AudioManager 并恢复默认状态。
        /// </summary>
        public AudioManagerTests() => AudioManager.Reset();

        /// <summary>
        /// 在每个测试后清理 AudioManager 并恢复默认状态。
        /// </summary>
        public void Dispose() => AudioManager.Reset();

        /// <summary>
        /// 验证播放音效时规范化键与作用域，并将音源默认音频数据写入后端实例且开始播放。
        /// </summary>
        [Fact]
        public void PlaySound_AppliesSourceDataAndNormalizesKeyAndScope()
        {
                var backend = new FakeAudioBackend();
                AudioManager.Initialize(backend);

                SoundHandle handle = AudioManager.PlaySound(
                        new AudioSource(" sfx\\hit ", Volume: 0.4f, Pitch: 0.25f, Pan: -0.5f, Loop: true),
                        " ingame "
                );

                Assert.True(handle.IsValid);
                Assert.True(handle.IsPlaying);
                Assert.Equal(AudioState.Playing, handle.State);
                Assert.Equal(0.4f, handle.Volume);
                Assert.Equal(0.25f, handle.Pitch);
                Assert.Equal(-0.5f, handle.Pan);
                Assert.Single(backend.Voices);
                Assert.Equal(["sfx/hit"], backend.CreatedKeys);
                Assert.Equal(["ingame"], backend.CreatedScopes);
                FakeAudioVoice voice = backend.Voices[0];
                Assert.True(voice.IsLooped);
                Assert.Equal(0.4f, voice.Volume);
                Assert.Equal(0.25f, voice.Pitch);
                Assert.Equal(-0.5f, voice.Pan);
                Assert.Equal(1, voice.PlayCount);
        }

        /// <summary>
        /// 验证同一音效并发播放产生的独立实例可通过各自结构体句柄单独修改音频数据。
        /// </summary>
        [Fact]
        public void SoundHandles_ModifyConcurrentInstancesIndependently()
        {
                var backend = new FakeAudioBackend();
                AudioManager.Initialize(backend);

                SoundHandle first = AudioManager.PlaySound("sfx/slash");
                SoundHandle second = AudioManager.PlaySound("sfx/slash", pitch: -0.2f);

                Assert.NotEqual(first, second);
                Assert.Equal(2, AudioManager.ActiveSoundCount);
                first.Pitch = 0.6f;
                first.Volume = 0.3f;
                first.Pan = 0.8f;
                second.Pitch = -0.7f;

                Assert.Equal(0.6f, first.Pitch);
                Assert.Equal(0.3f, first.Volume);
                Assert.Equal(0.8f, first.Pan);
                Assert.Equal(-0.7f, second.Pitch);
                Assert.Equal(1f, second.Volume);
                FakeAudioVoice firstVoice = backend.Voices[0];
                FakeAudioVoice secondVoice = backend.Voices[1];
                Assert.Equal(0.6f, firstVoice.Pitch);
                Assert.Equal(0.3f, firstVoice.Volume);
                Assert.Equal(0.8f, firstVoice.Pan);
                Assert.Equal(-0.7f, secondVoice.Pitch);
                Assert.Equal(1f, secondVoice.Volume);
        }

        /// <summary>
        /// 验证音效句柄的暂停、恢复与停止状态流转，并在停止后使旧句柄失效且释放后端实例。
        /// </summary>
        [Fact]
        public void SoundHandle_PauseResumeStop_TransitionsStateAndInvalidatesStaleHandle()
        {
                var backend = new FakeAudioBackend();
                AudioManager.Initialize(backend);
                SoundHandle handle = AudioManager.PlaySound("sfx/jump");
                FakeAudioVoice voice = backend.Voices[0];

                Assert.True(handle.Pause());
                Assert.False(handle.Pause());
                Assert.True(handle.IsPaused);
                Assert.False(handle.IsPlaying);
                Assert.Equal(AudioState.Paused, voice.State);

                Assert.True(handle.Resume());
                Assert.False(handle.Resume());
                Assert.True(handle.IsPlaying);

                Assert.True(handle.Stop());
                Assert.False(handle.Stop());
                Assert.False(handle.IsValid);
                Assert.Equal(AudioState.Stopped, handle.State);
                Assert.False(handle.Pause());
                Assert.False(handle.Resume());
                Assert.Throws<InvalidOperationException>(() => handle.Volume);
                Assert.Throws<InvalidOperationException>(() => handle.Pitch = 0.1f);
                Assert.Equal(1, voice.StopCount);
                Assert.Equal(1, voice.DisposeCount);
                Assert.Equal(0, AudioManager.ActiveSoundCount);
        }

        /// <summary>
        /// 验证 Update 回收自然结束的音效实例，且复用槽位后新句柄版本递增、旧句柄保持失效。
        /// </summary>
        [Fact]
        public void Update_ReapsFinishedVoicesAndSlotReuseInvalidatesOldHandle()
        {
                var backend = new FakeAudioBackend();
                AudioManager.Initialize(backend);
                SoundHandle first = AudioManager.PlaySound("sfx/fire");
                FakeAudioVoice firstVoice = backend.Voices[0];
                firstVoice.State = AudioState.Stopped;

                Assert.Equal(1, AudioManager.Update());
                Assert.Equal(1, firstVoice.DisposeCount);
                Assert.False(first.IsValid);
                Assert.Equal(0, AudioManager.ActiveSoundCount);

                SoundHandle second = AudioManager.PlaySound("sfx/fire");
                Assert.True(second.IsValid);
                Assert.False(first.IsValid);
                Assert.NotEqual(first, second);
                Assert.Equal(0, AudioManager.Update());
        }

        /// <summary>
        /// 验证实例池满时新播放返回 None，停止一个实例后可复用其槽位且旧句柄不会复活。
        /// </summary>
        [Fact]
        public void PlaySound_WhenCapacityExhausted_ReusesStoppedSlotsAndRejectsFullPool()
        {
                var backend = new FakeAudioBackend();
                AudioManager.Initialize(backend);
                var handles = new List<SoundHandle>();
                for (int i = 0; i < AudioManager.DefaultMaxSoundInstances; ++i)
                {
                        handles.Add(AudioManager.PlaySound("sfx/tick"));
                }

                Assert.Equal(AudioManager.DefaultMaxSoundInstances, AudioManager.ActiveSoundCount);
                SoundHandle overflow = AudioManager.PlaySound("sfx/tick");
                Assert.Equal(SoundHandle.None, overflow);
                Assert.False(overflow.IsValid);
                Assert.Equal(AudioManager.DefaultMaxSoundInstances, backend.Voices.Count);

                Assert.True(handles[0].Stop());
                SoundHandle reused = AudioManager.PlaySound("sfx/tick");
                Assert.True(reused.IsValid);
                Assert.False(handles[0].IsValid);
                Assert.Equal(handles[0].Slot, reused.Slot);
                Assert.NotEqual(handles[0].Version, reused.Version);
        }

        /// <summary>
        /// 验证后端不可用时播放音效与音乐均返回 None 且不创建后端实例。
        /// </summary>
        [Fact]
        public void Playback_WhenBackendUnavailable_ReturnsNoneWithoutCreatingVoice()
        {
                var backend = new FakeAudioBackend { IsAvailable = false };
                AudioManager.Initialize(backend);

                SoundHandle sound = AudioManager.PlaySound("sfx/a");
                MusicHandle music = AudioManager.PlayMusic("music/theme");

                Assert.Equal(SoundHandle.None, sound);
                Assert.False(sound.IsValid);
                Assert.Equal(MusicHandle.None, music);
                Assert.False(music.IsValid);
                Assert.Empty(backend.Voices);
                Assert.Equal(AudioState.Stopped, AudioManager.GetMusicState(music));
                Assert.False(AudioManager.HasActiveMusic);
        }

        /// <summary>
        /// 验证按作用域停止音效仅停止匹配作用域的实例，全量停止会释放剩余实例。
        /// </summary>
        [Fact]
        public void StopSoundsInScopeAndAll_StopOnlyMatchingInstances()
        {
                var backend = new FakeAudioBackend();
                AudioManager.Initialize(backend);
                SoundHandle global = AudioManager.PlaySound("sfx/a", scope: AssetScopes.Global);
                SoundHandle inGameA = AudioManager.PlaySound("sfx/a", scope: AssetScopes.InGame);
                SoundHandle inGameB = AudioManager.PlaySound("sfx/b", scope: AssetScopes.InGame);

                Assert.Equal(2, AudioManager.StopSoundsInScope(AssetScopes.InGame));
                Assert.True(global.IsValid);
                Assert.False(inGameA.IsValid);
                Assert.False(inGameB.IsValid);
                Assert.Equal(1, AudioManager.ActiveSoundCount);

                Assert.Equal(1, AudioManager.StopAllSounds());
                Assert.False(global.IsValid);
                Assert.Equal(0, AudioManager.ActiveSoundCount);
        }

        /// <summary>
        /// 验证播放新音乐替换当前曲目并使旧句柄失效，同时句柄可实时修改新曲目的音量与循环标志。
        /// </summary>
        [Fact]
        public void PlayMusic_ReplacesTrackAndHandleControlsLiveMusicData()
        {
                var backend = new FakeAudioBackend();
                AudioManager.Initialize(backend);
                MusicHandle first = AudioManager.PlayMusic(
                        "music/theme",
                        volume: 0.5f,
                        loop: true,
                        scope: AssetScopes.InGame
                );

                Assert.True(first.IsValid);
                Assert.True(first.IsPlaying);
                Assert.Equal(0.5f, first.Volume);
                Assert.True(first.Loop);
                Assert.Equal("music/theme", backend.MusicKey);
                Assert.Equal("ingame", backend.MusicScope);
                Assert.Equal(0.5f, backend.MusicVolume);
                Assert.True(backend.MusicLoop);

                MusicHandle second = AudioManager.PlayMusic("music/boss", volume: 0.8f);
                Assert.False(first.IsValid);
                Assert.Equal(1, backend.StopMusicCallCount);
                Assert.Equal("music/boss", backend.MusicKey);
                Assert.True(second.IsValid);
                Assert.Equal(0.8f, second.Volume);
                second.Volume = 0.3f;
                second.Loop = true;
                Assert.Equal(0.3f, backend.MusicVolume);
                Assert.True(backend.MusicLoop);
                Assert.True(second.Pause());
                Assert.False(second.Pause());
                Assert.True(second.IsPaused);
                Assert.True(second.Resume());
                Assert.False(second.Resume());
                Assert.True(second.IsPlaying);
                Assert.True(second.Stop());
                Assert.False(second.Stop());
                Assert.False(second.IsValid);
                Assert.False(AudioManager.HasActiveMusic);
                Assert.Throws<InvalidOperationException>(() => second.Volume);
        }

        /// <summary>
        /// 验证音乐自然播放结束后句柄立即失效且不再处于活动状态。
        /// </summary>
        [Fact]
        public void MusicHandle_WhenBackendStopsNaturally_BecomesInvalid()
        {
                var backend = new FakeAudioBackend();
                AudioManager.Initialize(backend);
                MusicHandle handle = AudioManager.PlayMusic("music/theme");
                backend.MusicState = AudioState.Stopped;

                Assert.False(handle.IsValid);
                Assert.Equal(AudioState.Stopped, handle.State);
                Assert.False(handle.Stop());
                Assert.False(AudioManager.HasActiveMusic);
                Assert.Throws<InvalidOperationException>(() => handle.Volume);
        }

        /// <summary>
        /// 验证音源中超出范围的音量、音高与声像数据在创建后端实例前抛出参数越界异常。
        /// </summary>
        [Theory]
        [InlineData(-0.1f, 0f, 0f)]
        [InlineData(1.1f, 0f, 0f)]
        [InlineData(0.5f, -1.1f, 0f)]
        [InlineData(0.5f, 1.1f, 0f)]
        [InlineData(0.5f, 0f, -1.1f)]
        [InlineData(0.5f, 0f, 1.1f)]
        public void PlaySound_InvalidAudioData_ThrowsArgumentOutOfRangeException(
                float volume,
                float pitch,
                float pan
        )
        {
                var backend = new FakeAudioBackend();
                AudioManager.Initialize(backend);

                Assert.Throws<ArgumentOutOfRangeException>(() =>
                        AudioManager.PlaySound(new AudioSource("sfx/a", volume, pitch, pan))
                );
                Assert.Empty(backend.Voices);
        }

        /// <summary>
        /// 验证通过音效句柄写入非法音频数据时抛出越界异常且不改动后端实例属性。
        /// </summary>
        [Fact]
        public void SoundHandle_InvalidDataUpdates_ThrowAndLeaveVoiceUnchanged()
        {
                var backend = new FakeAudioBackend();
                AudioManager.Initialize(backend);
                SoundHandle handle = AudioManager.PlaySound("sfx/a");
                FakeAudioVoice voice = backend.Voices[0];

                Assert.Throws<ArgumentOutOfRangeException>(() => handle.Volume = -0.1f);
                Assert.Throws<ArgumentOutOfRangeException>(() => handle.Volume = 1.1f);
                Assert.Throws<ArgumentOutOfRangeException>(() => handle.Pitch = -1.1f);
                Assert.Throws<ArgumentOutOfRangeException>(() => handle.Pitch = 1.1f);
                Assert.Throws<ArgumentOutOfRangeException>(() => handle.Pan = -1.1f);
                Assert.Throws<ArgumentOutOfRangeException>(() => handle.Pan = 1.1f);
                Assert.Equal(1f, voice.Volume);
                Assert.Equal(0f, voice.Pitch);
                Assert.Equal(0f, voice.Pan);
        }

        /// <summary>
        /// 验证空资产键与音乐不支持的音高或声像参数会立即抛出对应异常。
        /// </summary>
        [Fact]
        public void PlayMusic_UnsupportedMusicDataOrBlankKey_Throws()
        {
                var backend = new FakeAudioBackend();
                AudioManager.Initialize(backend);

                Assert.Throws<NotSupportedException>(() =>
                        AudioManager.PlayMusic(new AudioSource("music/theme", Pitch: 0.2f))
                );
                Assert.Throws<NotSupportedException>(() =>
                        AudioManager.PlayMusic(new AudioSource("music/theme", Pan: 0.2f))
                );
                Assert.Throws<ArgumentException>(() => AudioManager.PlaySound("  "));
                Assert.Throws<ArgumentException>(() => AudioManager.PlayMusic(" "));
                Assert.Null(backend.MusicKey);
        }

        /// <summary>
        /// 验证 Reset 会停止活动音效与音乐、释放后端实例并清空后端；重新初始化后旧句柄仍保持失效。
        /// </summary>
        [Fact]
        public void Reset_StopsActivePlaybackDisposesVoicesAndClearsBackend()
        {
                var backend = new FakeAudioBackend();
                AudioManager.Initialize(backend);
                SoundHandle sound = AudioManager.PlaySound("sfx/a");
                MusicHandle music = AudioManager.PlayMusic("music/theme");
                FakeAudioVoice voice = backend.Voices[0];

                AudioManager.Reset();

                Assert.False(sound.IsValid);
                Assert.False(music.IsValid);
                Assert.Equal(1, voice.StopCount);
                Assert.Equal(1, voice.DisposeCount);
                Assert.Equal(1, backend.StopMusicCallCount);
                Assert.Equal(0, AudioManager.ActiveSoundCount);
                Assert.False(AudioManager.IsInitialized);
                Assert.False(AudioManager.HasActiveMusic);

                AudioManager.Initialize(backend);
                SoundHandle next = AudioManager.PlaySound("sfx/a");
                Assert.True(next.IsValid);
                Assert.False(sound.IsValid);
        }
}
