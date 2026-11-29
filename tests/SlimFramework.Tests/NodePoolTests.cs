using SlimFramework.NodePool;
using SlimFramework.Resources;
using Xunit;

namespace SlimFramework.Tests;

public sealed class NodePoolTests
{
    private sealed class StubAssetLoader : IAssetLoader, IModule
    {
        public T Load<T>(string path) where T : class => throw new NotImplementedException();
        public void Release(string path) { }
        public void Init(SlimApp app) { }
        public void Shutdown() { }
    }

    private sealed class FakeNode
    {
        public FakeNode(string name, bool valid = true)
        {
            Name = name;
            IsValid = valid;
        }

        public string Name { get; }
        public bool IsValid { get; set; }
    }

    [Fact]
    public void PoolBucket_EnforcesMaxCount_SkipsInvalid_AndDrainsCleanly()
    {
        var bucket = new PoolBucket<FakeNode>(maxCount: 2);
        var a = new FakeNode("a");
        var b = new FakeNode("b");
        var c = new FakeNode("c");

        Assert.True(bucket.TryPush(a));
        Assert.True(bucket.TryPush(b));
        Assert.False(bucket.TryPush(c));
        Assert.Equal(2, bucket.IdleCount);

        // 标记栈顶 b 失效，应自动跳过并返回有效节点 a
        b.IsValid = false;
        Assert.True(bucket.TryPopValid(static n => n.IsValid, out var popped));
        Assert.Same(a, popped);
        Assert.Equal(0, bucket.IdleCount);

        bucket.TryPush(a);
        bucket.TryPush(c);
        var discarded = new List<string>();
        bucket.MaxCount = 1;
        bucket.TrimToMax(n => discarded.Add(n.Name));
        Assert.Equal(new[] { "c" }, discarded);
        Assert.Equal(1, bucket.IdleCount);

        bucket.Drain(n => discarded.Add(n.Name));
        Assert.Equal(new[] { "c", "a" }, discarded);
        Assert.Equal(0, bucket.IdleCount);
    }

    [Fact]
    public void NodePoolPlugin_ValidatesMaxAndPrerequisites()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new NodePoolPlugin(-1));

        var plugin = new NodePoolPlugin(16);
        Assert.Equal("node-pool", plugin.Id);

        using var app = new SlimApp();
        app.Add(new StubAssetLoader());
        Assert.Throws<InvalidOperationException>(() => app.Use(plugin));
    }
}
