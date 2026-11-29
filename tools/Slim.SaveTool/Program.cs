using Google.Protobuf;
using SlimFramework.Contracts.Save.V1;

if (args.Length < 2)
{
    Console.Error.WriteLine("用法:");
    Console.Error.WriteLine("  Slim.SaveTool pack <file> <displayName>");
    Console.Error.WriteLine("  Slim.SaveTool unpack <file>");
    return 1;
}

var file = args[1];
try
{
    switch (args[0])
    {
        case "pack":
            var displayName = args.Length > 2 ? args[2] : "";
            var slot = new SaveSlot
            {
                FormatVersion = 1,
                DisplayName = displayName,
            };
            var dir = Path.GetDirectoryName(Path.GetFullPath(file));
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            File.WriteAllBytes(file, slot.ToByteArray());
            Console.WriteLine($"wrote {file}");
            return 0;
        case "unpack":
            if (!File.Exists(file))
            {
                Console.Error.WriteLine($"找不到存档文件: {file}");
                return 1;
            }

            var parsed = SaveSlot.Parser.ParseFrom(File.ReadAllBytes(file));
            Console.WriteLine($"format_version={parsed.FormatVersion}");
            Console.WriteLine($"display_name={parsed.DisplayName}");
            Console.WriteLine($"sections={parsed.Sections.Count}");
            return 0;
        default:
            Console.Error.WriteLine($"未知命令: {args[0]}");
            return 1;
    }
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidProtocolBufferException)
{
    Console.Error.WriteLine($"处理存档失败: {ex.Message}");
    return 1;
}
