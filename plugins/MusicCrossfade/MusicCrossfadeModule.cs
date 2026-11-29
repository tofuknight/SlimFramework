using Godot;
using SlimFramework;
using SlimFramework.GodotAdapter;

namespace SlimFramework.MusicCrossfade;

/// <summary>
/// 在 <see cref="GodotAudio.Host"/> 下维护双轨 <see cref="AudioStreamPlayer"/>（走 Music 总线），
/// 实现平滑交叉淡化与淡出。受 <see cref="GodotAudio.SetVolume"/> 的 Music 总线音量统一控制。
/// </summary>
public sealed class MusicCrossfadeModule : IModule, ITickable
{
    private readonly GodotAudio _audio;
    private readonly GodotAssetLoader _assets;
    private readonly CrossfadeMixer _mixer = new();
    private float _defaultDuration;
    private TrackSlot? _active;
    private TrackSlot? _outgoing;
    private AudioStreamPlayer? _playerA;
    private AudioStreamPlayer? _playerB;
    private bool _initialized;
    private bool _suppressAudioEvent;

    public MusicCrossfadeModule(GodotAudio audio, GodotAssetLoader assets, float defaultDurationSeconds = 1f)
    {
        ArgumentNullException.ThrowIfNull(audio);
        ArgumentNullException.ThrowIfNull(assets);
        CrossfadeMixer.ValidateDuration(defaultDurationSeconds);
        _audio = audio;
        _assets = assets;
        _defaultDuration = defaultDurationSeconds;
    }

    public float DefaultDuration
    {
        get => _defaultDuration;
        set
        {
            CrossfadeMixer.ValidateDuration(value);
            _defaultDuration = value;
        }
    }

    /// <summary>当前目标 BGM 路径；淡出或停止后为 null。</summary>
    public string? CurrentPath => _active?.Path;

    /// <summary>是否正在进行淡入、淡出或交叉淡化。</summary>
    public bool IsTransitioning => _mixer.IsTransitioning;

    public void Init(SlimApp app)
    {
        var host = _audio.Host ?? throw new InvalidOperationException("MusicCrossfadeModule 必须在 GodotAudio Init 之后初始化。");
        _playerA = new AudioStreamPlayer { Name = "CrossfadeA", Bus = GodotAudio.BusMusic };
        _playerB = new AudioStreamPlayer { Name = "CrossfadeB", Bus = GodotAudio.BusMusic };
        host.AddChild(_playerA);
        host.AddChild(_playerB);
        _audio.MusicPlayed += OnDirectMusicChanged;
        _audio.MusicStopped += OnDirectMusicStopped;
        _initialized = true;
    }

    public void Shutdown()
    {
        if (!_initialized)
            return;

        _audio.MusicPlayed -= OnDirectMusicChanged;
        _audio.MusicStopped -= OnDirectMusicStopped;
        StopImmediate();

        FreePlayer(_playerA);
        FreePlayer(_playerB);
        _playerA = null;
        _playerB = null;
        _initialized = false;
    }

    /// <summary>交叉淡化到指定曲目。目标与当前播放曲目相同时不重启。</summary>
    public void CrossfadeTo(string path, float? durationSeconds = null)
    {
        EnsureInitialized();
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("路径不能为空。", nameof(path));

        var duration = durationSeconds ?? _defaultDuration;
        CrossfadeMixer.ValidateDuration(duration);

        if (_active != null &&
            string.Equals(_active.Path, path, StringComparison.Ordinal) &&
            GodotObject.IsInstanceValid(_active.Player) &&
            _active.Player.Playing)
        {
            return;
        }

        // 先加载新资源；若路径非法或缺失，保持当前 BGM 不受影响。
        var ticket = _assets.LoadTicket<AudioStream>(path);

        StopDirectMusicQuietly();

        if (duration <= 0f)
        {
            ReleaseSlot(ref _outgoing);
            ReleaseSlot(ref _active);
            var player = _playerA!;
            _active = new TrackSlot(path, player, ticket);
            _mixer.StartCrossfade(0f, keepCurrentAsOutgoing: false);
            player.Stream = ticket.Asset;
            player.VolumeDb = CrossfadeMixer.LinearGainToDb(_mixer.ActiveGain);
            player.Play();
            return;
        }

        // 若已有上一轮尚未淡完的旧轨，先释放它以腾出槽位。
        ReleaseSlot(ref _outgoing);

        var keepCurrent = _active != null && GodotObject.IsInstanceValid(_active.Player) && _active.Player.Playing;
        if (keepCurrent)
        {
            _outgoing = _active;
            _active = null;
        }
        else
        {
            ReleaseSlot(ref _active);
        }

        var nextPlayer = PickFreePlayer();
        _active = new TrackSlot(path, nextPlayer, ticket);
        var hasOutgoing = _mixer.StartCrossfade(duration, keepCurrentAsOutgoing: keepCurrent);
        if (!hasOutgoing)
            ReleaseSlot(ref _outgoing);

        nextPlayer.Stream = ticket.Asset;
        nextPlayer.VolumeDb = CrossfadeMixer.LinearGainToDb(_mixer.ActiveGain);
        nextPlayer.Play();
        ApplyGains();
    }

    /// <summary>淡出当前 BGM 并释放资源引用。</summary>
    public void FadeOut(float? durationSeconds = null)
    {
        EnsureInitialized();
        var duration = durationSeconds ?? _defaultDuration;
        CrossfadeMixer.ValidateDuration(duration);

        StopDirectMusicQuietly();

        if (_active == null && _outgoing == null)
        {
            _mixer.Reset();
            return;
        }

        if (duration <= 0f)
        {
            StopImmediate();
            return;
        }

        if (_active != null)
        {
            ReleaseSlot(ref _outgoing);
            _outgoing = _active;
            _active = null;
        }

        if (!_mixer.StartFadeOut(duration))
        {
            StopImmediate();
            return;
        }

        ApplyGains();
    }

    /// <summary>立即停止所有淡化轨道并释放资源引用。</summary>
    public void StopImmediate()
    {
        ReleaseSlot(ref _active);
        ReleaseSlot(ref _outgoing);
        _mixer.Reset();
    }

    public void Tick(double delta)
    {
        if (!_initialized || !_mixer.IsTransitioning)
            return;

        var result = _mixer.Step(delta);
        if (!result.Changed)
            return;

        ApplyGains();
        if (result.OutgoingFinished)
            ReleaseSlot(ref _outgoing);
    }

    private void OnDirectMusicChanged(string _)
    {
        if (!_suppressAudioEvent)
            StopImmediate();
    }

    private void OnDirectMusicStopped()
    {
        if (!_suppressAudioEvent)
            StopImmediate();
    }

    private void StopDirectMusicQuietly()
    {
        if (_audio.CurrentMusicPath == null)
            return;
        _suppressAudioEvent = true;
        try
        {
            _audio.StopMusic();
        }
        finally
        {
            _suppressAudioEvent = false;
        }
    }

    private AudioStreamPlayer PickFreePlayer()
    {
        if (_outgoing != null && ReferenceEquals(_outgoing.Player, _playerA))
            return _playerB!;
        return _playerA!;
    }

    private void ApplyGains()
    {
        if (_active != null && GodotObject.IsInstanceValid(_active.Player))
            _active.Player.VolumeDb = CrossfadeMixer.LinearGainToDb(_mixer.ActiveGain);
        if (_outgoing != null && GodotObject.IsInstanceValid(_outgoing.Player))
            _outgoing.Player.VolumeDb = CrossfadeMixer.LinearGainToDb(_mixer.OutgoingGain);
    }

    private static void ReleaseSlot(ref TrackSlot? slot)
    {
        if (slot == null)
            return;
        if (GodotObject.IsInstanceValid(slot.Player))
        {
            slot.Player.Stop();
            slot.Player.Stream = null;
            slot.Player.VolumeDb = 0f;
        }

        slot.Ticket.Dispose();
        slot = null;
    }

    private static void FreePlayer(AudioStreamPlayer? player)
    {
        if (player != null && GodotObject.IsInstanceValid(player))
            player.QueueFree();
    }

    private void EnsureInitialized()
    {
        if (!_initialized || _playerA == null || _playerB == null)
            throw new InvalidOperationException("MusicCrossfadeModule 尚未 Init。");
    }

    private sealed class TrackSlot
    {
        public TrackSlot(string path, AudioStreamPlayer player, AssetTicket<AudioStream> ticket)
        {
            Path = path;
            Player = player;
            Ticket = ticket;
        }

        public string Path { get; }
        public AudioStreamPlayer Player { get; }
        public AssetTicket<AudioStream> Ticket { get; }
    }
}
