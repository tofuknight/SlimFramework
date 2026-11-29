namespace SlimFramework.GodotAdapter;

/// <summary>把相对路径规范成 <c>user://a/b</c>。</summary>
public static class UserDataPaths
{
    public static string ToUserPath(string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
            throw new ArgumentException("相对路径不能为空。", nameof(relativePath));

        var text = relativePath.Replace('\\', '/').Trim();
        var body = text.StartsWith("user://", StringComparison.Ordinal)
            ? text["user://".Length..].Trim('/')
            : text.TrimStart('/');

        if (body.Length == 0)
            throw new ArgumentException("相对路径不能为空。", nameof(relativePath));

        foreach (var segment in body.Split('/'))
        {
            if (segment == "..")
                throw new ArgumentException($"路径不允许包含向上穿越段 '..': {relativePath}", nameof(relativePath));
        }

        return "user://" + body;
    }
}
