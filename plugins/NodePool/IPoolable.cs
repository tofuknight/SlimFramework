namespace SlimFramework.NodePool;

/// <summary>节点可选实现：从对象池租出与归还时的重置回调。</summary>
public interface IPoolable
{
    void OnRent();

    void OnReturn();
}
