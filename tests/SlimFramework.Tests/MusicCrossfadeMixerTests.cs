using SlimFramework.Audio;
using SlimFramework.MusicCrossfade;
using SlimFramework.Resources;
using Xunit;

namespace SlimFramework.Tests;

public sealed class MusicCrossfadeMixerTests
{
    private sealed class StubAudio : IAudio
    {
        public void SetVolume(AudioBus bus, float linear01) { }
        public float GetVolume(AudioBus bus) => 1f;
        public void PlayMusic(string path) { }
        public void StopMusic() { }
        public void PlaySfx(string path) { }
        public void PlayUi(string path) { }
        public void Init(SlimApp app) { }
        public void Shutdown() { }
    }

    private sealed class StubAssetLoader : IAssetLoader, IModule
    {
        public T Load<T>(string path) where T : class => throw new NotImplementedException();
        public void Release(string path) { }
        public void Init(SlimApp app) { }
        public void Shutdown() { }
    }

    [Fact]
    public void Crossfade_UsesEqualPowerCurve_AndCompletesOutgoingOnFinalStep()
    {
        var mixer = new CrossfadeMixer();

        // 首次立即进入活跃轨
        Assert.False(mixer.StartCrossfade(0f, keepCurrentAsOutgoing: false));
        Assert.Equal(1f, mixer.ActiveGain, 5);
        Assert.False(mixer.IsTransitioning);

        // 切歌：2 秒交叉淡化
        Assert.True(mixer.StartCrossfade(2f, keepCurrentAsOutgoing: true));
        Assert.True(mixer.IsTransitioning);
        Assert.Equal(0f, mixer.ActiveGain, 5);
        Assert.Equal(1f, mixer.OutgoingGain, 5);

        // 中点：等功率曲线 ActiveGain^2 + OutgoingGain^2 == 1
        var mid = mixer.Step(1.0);
        Assert.True(mid.Changed);
        Assert.False(mid.OutgoingFinished);
        var power = mixer.ActiveGain * mixer.ActiveGain + mixer.OutgoingGain * mixer.OutgoingGain;
        Assert.Equal(1f, power, 4);

        // 完成
        var end = mixer.Step(1.0);
        Assert.True(end.Changed);
        Assert.True(end.OutgoingFinished);
        Assert.False(mixer.IsTransitioning);
        Assert.Equal(1f, mixer.ActiveGain, 5);
        Assert.Equal(0f, mixer.OutgoingGain, 5);
    }

    [Fact]
    public void InterruptingCrossfade_FadesOutgoingFromCurrentGainWithoutJump()
    {
        var mixer = new CrossfadeMixer();
        mixer.StartCrossfade(2f, keepCurrentAsOutgoing: false);
        mixer.Step(1.0); // ActiveGain = sin(PI/4) ≈ 0.7071
        var gainAtInterrupt = mixer.ActiveGain;

        Assert.True(mixer.StartCrossfade(1f, keepCurrentAsOutgoing: true));
        Assert.Equal(0f, mixer.ActiveGain, 5);
        Assert.Equal(gainAtInterrupt, mixer.OutgoingGain, 5);
    }

    [Fact]
    public void FadeOut_TransitionsToSilence_AndRejectsInvalidDurations()
    {
        var mixer = new CrossfadeMixer();
        Assert.False(mixer.StartFadeOut(1f));

        mixer.StartCrossfade(0f, keepCurrentAsOutgoing: false);
        Assert.True(mixer.StartFadeOut(1f));
        Assert.Equal(0f, mixer.ActiveGain, 5);
        Assert.Equal(1f, mixer.OutgoingGain, 5);

        var half = mixer.Step(0.5);
        Assert.True(half.Changed);
        Assert.False(half.OutgoingFinished);
        Assert.True(mixer.OutgoingGain > 0f && mixer.OutgoingGain < 1f);

        var done = mixer.Step(0.6);
        Assert.True(done.OutgoingFinished);
        Assert.False(mixer.IsTransitioning);
        Assert.Equal(0f, mixer.OutgoingGain, 5);

        Assert.Throws<ArgumentOutOfRangeException>(() => mixer.StartCrossfade(-0.1f, false));
        Assert.Throws<ArgumentOutOfRangeException>(() => mixer.StartFadeOut(float.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => mixer.StartFadeOut(float.PositiveInfinity));
    }

    [Fact]
    public void LinearGainToDb_MatchesSilenceThresholdAndUnity()
    {
        Assert.Equal(CrossfadeMixer.SilentDb, CrossfadeMixer.LinearGainToDb(0f));
        Assert.Equal(CrossfadeMixer.SilentDb, CrossfadeMixer.LinearGainToDb(0.0001f));
        Assert.Equal(0f, CrossfadeMixer.LinearGainToDb(1f), 5);
    }

    [Fact]
    public void MusicCrossfadePlugin_ValidatesPrerequisitesAndDuration()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new MusicCrossfadePlugin(-1f));

        var plugin = new MusicCrossfadePlugin(0.5f);
        Assert.Equal("music-crossfade", plugin.Id);

        using var app = new SlimApp();
        app.Add(new StubAudio());
        app.Add(new StubAssetLoader());
        Assert.Throws<InvalidOperationException>(() => app.Use(plugin));
    }
}
