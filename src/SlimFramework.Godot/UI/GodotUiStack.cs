using Godot;

namespace SlimFramework.GodotAdapter;

/// <summary>
/// 全屏 UI 宿主。打开顺序是栈，<see cref="CloseTop"/> 关闭最后打开的页面。
/// <see cref="UiLayer"/> 只参与绘制顺序。可选按路径缓存一份实例。
/// </summary>
public sealed class GodotUiStack : IUiStack
{
    private readonly Node _parent;
    private readonly GodotAssetLoader _assets;
    private readonly List<PageEntry> _stack = new();
    private readonly Dictionary<string, PageEntry> _cache = new(StringComparer.Ordinal);
    private CanvasLayer? _canvas;
    private Control? _host;
    private int _subOrder;

    public GodotUiStack(Node parent, GodotAssetLoader assets)
    {
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentNullException.ThrowIfNull(assets);
        _parent = parent;
        _assets = assets;
    }

    public int OpenCount => _stack.Count;

    /// <summary>
    /// 页面已进入栈，并且 <see cref="IUiPage.OnOpen"/> 已经调用。
    /// 没有订阅者时，打开路径不变。订阅者不要在回调里再调用 <see cref="Open"/> 或 <see cref="CloseTop"/>。
    /// </summary>
    public event Action<Control>? PagePresented;

    /// <summary>
    /// 页面已离开栈，并且 <see cref="IUiPage.OnClose"/> 已经调用，节点尚未销毁或收进缓存。
    /// 没有订阅者时，关闭路径不变。
    /// </summary>
    public event Action<Control>? PageDismissed;

    public void Init(SlimApp app)
    {
        _canvas = new CanvasLayer
        {
            Name = "SlimUI",
            Layer = 128,
            ProcessMode = Node.ProcessModeEnum.Always,
        };
        _host = new Control { Name = "SlimUIHost", MouseFilter = Control.MouseFilterEnum.Ignore };
        FullRect(_host);
        _canvas.AddChild(_host);
        _parent.AddChild(_canvas);
    }

    public void Shutdown()
    {
        foreach (var entry in _stack.ToArray())
        {
            if (entry.Root is IUiPage page && GodotObject.IsInstanceValid(entry.Root))
                page.OnClose();
            Destroy(entry);
        }
        _stack.Clear();
        foreach (var entry in _cache.Values)
            Destroy(entry);
        _cache.Clear();
        _canvas?.QueueFree();
        _canvas = null;
        _host = null;
    }

    public void Open(string scenePath, UiLayer layer = UiLayer.Auto, bool cache = false) =>
        Show(scenePath, layer, cache);

    public void OpenWithArgs<TArgs>(string scenePath, TArgs args, UiLayer layer = UiLayer.Auto, bool cache = false) =>
        ShowWithArgs(scenePath, args, layer, cache);

    public Control Show(string scenePath, UiLayer layer = UiLayer.Auto, bool cache = false) =>
        ShowCore(scenePath, layer, cache, beforeOpen: null);

    public Control ShowWithArgs<TArgs>(string scenePath, TArgs args, UiLayer layer = UiLayer.Auto, bool cache = false) =>
        ShowCore(scenePath, layer, cache, root =>
        {
            if (root is IUiPage<TArgs> typedPage)
                typedPage.OnOpen(args);
        });

    private Control ShowCore(string scenePath, UiLayer layer, bool cache, Action<Control>? beforeOpen)
    {
        if (_host == null)
            throw new InvalidOperationException("GodotUiStack 尚未 Init。");
        if (string.IsNullOrWhiteSpace(scenePath))
            throw new ArgumentException("场景路径不能为空。", nameof(scenePath));

        PageEntry? entry = null;
        if (cache && _cache.Remove(scenePath, out var cached))
        {
            if (GodotObject.IsInstanceValid(cached.Root))
            {
                entry = cached;
                entry.Layer = layer;
                entry.SubOrder = ++_subOrder;
                entry.Root.Visible = true;
                entry.Root.MouseFilter = Control.MouseFilterEnum.Stop;
            }
            else
            {
                cached.Ticket.Dispose();
            }
        }

        if (entry == null)
        {
            var ticket = _assets.LoadTicket<PackedScene>(scenePath);
            var node = ticket.Asset.Instantiate();
            if (node is not Control control)
            {
                node.QueueFree();
                ticket.Dispose();
                throw new InvalidOperationException($"UI 根节点必须是 Control: {scenePath}");
            }

            entry = new PageEntry(scenePath, control, ticket, layer, cache, ++_subOrder);
            _host.AddChild(control);
        }

        _stack.Add(entry);
        try
        {
            beforeOpen?.Invoke(entry.Root);
            if (entry.Root is IUiPage page)
                page.OnOpen();
        }
        catch
        {
            _stack.Remove(entry);
            Destroy(entry);
            Restack();
            throw;
        }

        Restack();
        PagePresented?.Invoke(entry.Root);
        return entry.Root;
    }

    public void CloseTop()
    {
        if (_stack.Count == 0)
            return;

        Close(_stack[^1], restack: true);
    }

    public void CloseAll()
    {
        if (_stack.Count == 0)
            return;

        while (_stack.Count > 0)
            Close(_stack[^1], restack: false);
        Restack();
    }

    private void Close(PageEntry entry, bool restack)
    {
        _stack.Remove(entry);
        var valid = GodotObject.IsInstanceValid(entry.Root);
        if (valid)
        {
            if (entry.Root is IUiPage page)
                page.OnClose();
            PageDismissed?.Invoke(entry.Root);
        }

        if (valid && entry.Cache && !_cache.ContainsKey(entry.Path))
        {
            entry.Root.Visible = false;
            entry.Root.MouseFilter = Control.MouseFilterEnum.Ignore;
            _cache[entry.Path] = entry;
        }
        else
        {
            Destroy(entry);
        }

        if (restack)
            Restack();
    }

    private void Destroy(PageEntry entry)
    {
        if (GodotObject.IsInstanceValid(entry.Root))
            entry.Root.QueueFree();
        entry.Ticket.Dispose();
    }

    private void Restack()
    {
        if (_host == null)
            return;

        var ordered = _stack.OrderBy(entry => (int)entry.Layer).ThenBy(entry => entry.SubOrder).ToArray();
        for (var i = 0; i < ordered.Length; i++)
        {
            var root = ordered[i].Root;
            root.ZIndex = (int)ordered[i].Layer;
            if (root.GetParent() == _host)
                _host.MoveChild(root, i);
        }
    }

    private static void FullRect(Control control)
    {
        control.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        control.GrowHorizontal = Control.GrowDirection.Both;
        control.GrowVertical = Control.GrowDirection.Both;
    }

    private sealed class PageEntry
    {
        public PageEntry(string path, Control root, AssetTicket<PackedScene> ticket, UiLayer layer, bool cache, int subOrder)
        {
            Path = path;
            Root = root;
            Ticket = ticket;
            Layer = layer;
            Cache = cache;
            SubOrder = subOrder;
        }

        public string Path { get; }
        public Control Root { get; }
        public AssetTicket<PackedScene> Ticket { get; }
        public UiLayer Layer { get; set; }
        public bool Cache { get; }
        public int SubOrder { get; set; }
    }
}
