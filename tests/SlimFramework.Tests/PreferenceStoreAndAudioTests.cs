using SlimFramework.Audio;
using SlimFramework.Persistence;
using Xunit;

namespace SlimFramework.Tests;

public sealed class PreferenceStoreAndAudioTests
{
    private sealed class FakeAudio : IAudio
    {
        private readonly Dictionary<AudioBus, float> _volumes = new()
        {
            [AudioBus.Music] = 1f,
            [AudioBus.Sfx] = 1f,
            [AudioBus.Ui] = 1f,
        };

        public void SetVolume(AudioBus bus, float linear01) => _volumes[bus] = Math.Clamp(linear01, 0f, 1f);
        public float GetVolume(AudioBus bus) => _volumes[bus];
        public void PlayMusic(string path) { }
        public void StopMusic() { }
        public void PlaySfx(string path) { }
        public void PlayUi(string path) { }
        public void Init(SlimApp app) { }
        public void Shutdown() { }
    }

    [Fact]
    public void PreferenceStore_RoundTripsTypes_FlushesOnShutdown_AndHandlesCorruptJson()
    {
        var textStore = new MemoryTextStore();
        var prefs = new PreferenceStore(textStore);

        using (var app = new SlimApp())
        {
            app.Add(prefs);
            app.Init();
            Assert.False(prefs.TryGet("missing", out _));
            prefs.Set("empty", "");
            Assert.True(prefs.TryGet("empty", out var emptyVal));
            Assert.Equal("", emptyVal);

            prefs.SetInt("fps", 60);
            prefs.SetBool("vsync", true);
            prefs.SetFloat("gamma", 1.25f);
            app.Shutdown();
        }

        var reloaded = new PreferenceStore(textStore);
        reloaded.Load();
        Assert.Equal(60, reloaded.GetInt("fps"));
        Assert.True(reloaded.GetBool("vsync"));
        Assert.Equal(1.25f, reloaded.GetFloat("gamma"), 4);

        textStore.Write("""{"nullKey": null, "ok": "yes"}""");
        reloaded.Load();
        Assert.Equal("", reloaded.Get("nullKey", "fallback"));
        Assert.Equal("yes", reloaded.Get("ok"));

        textStore.Write("{not valid json");
        reloaded.Load();
        Assert.Equal(0, reloaded.GetInt("fps"));
    }

    [Fact]
    public void AudioPreferences_AppliesValidValues_PreservesExistingOnInvalidOrMissing()
    {
        var textStore = new MemoryTextStore();
        var prefs = new PreferenceStore(textStore);
        var audio = new FakeAudio();
        audio.SetVolume(AudioBus.Music, 0.8f);
        audio.SetVolume(AudioBus.Sfx, 0.7f);
        audio.SetVolume(AudioBus.Ui, 0.6f);

        using var app = new SlimApp();
        app.Add(prefs);
        app.Add(audio);
        app.Init();

        prefs.SetFloat(AudioPreferences.MusicKey, 0.25f);
        prefs.Set(AudioPreferences.SfxKey, "not-a-float");
        // AudioPreferences.UiKey 刻意缺键

        AudioPreferences.Apply(app);

        Assert.Equal(0.25f, audio.GetVolume(AudioBus.Music), 4);
        Assert.Equal(0.7f, audio.GetVolume(AudioBus.Sfx), 4);
        Assert.Equal(0.6f, audio.GetVolume(AudioBus.Ui), 4);
        Assert.False(prefs.TryGet(AudioPreferences.UiKey, out _));
    }
}
