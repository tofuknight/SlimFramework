using System.Text;
using Google.Protobuf;
using SlimFramework.Contracts.Save.V1;
using SlimFramework.Persistence;
using Xunit;

namespace SlimFramework.Tests;

public sealed class SaveServiceTests
{
    private sealed class StringContributor : ISaveContributor
    {
        public StringContributor(string sectionId, string initial = "")
        {
            SectionId = sectionId;
            Value = initial;
        }

        public string SectionId { get; }
        public string Value { get; set; }
        public int RestoreCount { get; private set; }

        public byte[] Capture() => Encoding.UTF8.GetBytes(Value);

        public void Restore(byte[] payload)
        {
            RestoreCount++;
            Value = payload.Length == 0 ? "" : Encoding.UTF8.GetString(payload);
        }
    }

    private sealed class StepMigrator : ISaveMigrator
    {
        private readonly Func<SaveSlot, SaveSlot> _fn;

        public StepMigrator(int from, int to, Func<SaveSlot, SaveSlot> fn)
        {
            FromVersion = from;
            ToVersion = to;
            _fn = fn;
        }

        public int FromVersion { get; }
        public int ToVersion { get; }

        public SaveSlot Migrate(SaveSlot source) => _fn(source);
    }

    [Fact]
    public void Save_PreservesUnclaimedSections_AndTryPeekDoesNotRestore()
    {
        var store = new MemorySaveStore();
        var writer = new SaveService(store);
        var profile = new StringContributor("profile", "hero");
        var extra = new StringContributor("dlc", "secret");
        writer.Register(profile);
        writer.Register(extra);
        writer.Save(0, "night-1");

        // 模拟 dlc contributor 暂时未注册时覆盖存档
        var partial = new SaveService(store);
        var profile2 = new StringContributor("profile", "hero-v2");
        partial.Register(profile2);

        Assert.True(partial.TryPeek(0, out var info));
        Assert.Equal("night-1", info.DisplayName);
        Assert.Contains("dlc", info.SectionIds);
        Assert.Equal(0, profile2.RestoreCount);
        Assert.Equal("", partial.CurrentDisplayName);

        partial.Save(0, "night-2");

        // 重新用完整 contributor 读回，确认未认领的 dlc 段完整保留
        var reader = new SaveService(store);
        var profile3 = new StringContributor("profile");
        var extra3 = new StringContributor("dlc");
        var missing3 = new StringContributor("missing", "old");
        reader.Register(profile3);
        reader.Register(extra3);
        reader.Register(missing3);

        Assert.True(reader.TryLoad(0));
        Assert.Equal("night-2", reader.CurrentDisplayName);
        Assert.Equal("hero-v2", profile3.Value);
        Assert.Equal("secret", extra3.Value);
        Assert.Equal("", missing3.Value);
    }

    [Fact]
    public void Migrate_ChainsMultipleVersions_AndRejectsInvalidEnvelopes()
    {
        var store = new MemorySaveStore();
        var v1 = new SaveSlot { FormatVersion = 1, DisplayName = "legacy" };
        v1.Sections["score"] = ByteString.CopyFromUtf8("10");
        store.Write(1, v1.ToByteArray());

        var service = new SaveService(store) { FormatVersion = 3 };
        var score = new StringContributor("score");
        service.Register(score);

        // 缺迁移器时拒绝
        Assert.Throws<InvalidDataException>(() => service.TryLoad(1));

        service.RegisterMigrator(new StepMigrator(1, 2, src =>
        {
            var next = src.Clone();
            next.FormatVersion = 2;
            next.Sections["score"] = ByteString.CopyFromUtf8(src.Sections["score"].ToStringUtf8() + "+v2");
            return next;
        }));
        service.RegisterMigrator(new StepMigrator(2, 3, src =>
        {
            var next = src.Clone();
            next.FormatVersion = 3;
            next.Sections["score"] = ByteString.CopyFromUtf8(src.Sections["score"].ToStringUtf8() + "+v3");
            return next;
        }));

        Assert.True(service.TryLoad(1));
        Assert.Equal("10+v2+v3", score.Value);

        // 高于当前版本拒绝
        var future = new SaveSlot { FormatVersion = 9, DisplayName = "future" };
        Assert.Throws<InvalidDataException>(() => service.Apply(future.ToByteArray()));

        // format_version <= 0 拒绝
        var broken = new SaveSlot { FormatVersion = 0, DisplayName = "zero" };
        Assert.Throws<InvalidDataException>(() => service.Apply(broken.ToByteArray()));
    }

    [Fact]
    public void SlotManagement_EnumeratesDeletesAndValidatesBounds()
    {
        var store = new MemorySaveStore();
        var service = new SaveService(store) { MaxSlots = 4 };
        service.Save(0, "s0");
        service.Save(3, "s3");

        Assert.True(service.SlotExists(0));
        Assert.False(service.SlotExists(1));
        Assert.Equal(new[] { 0, 3 }, service.EnumerateOccupiedSlots());
        Assert.True(service.TryDeleteSlot(0));
        Assert.False(service.SlotExists(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => service.Save(-1, "bad"));
        Assert.Throws<ArgumentOutOfRangeException>(() => service.Save(4, "bad"));
        Assert.Throws<ArgumentOutOfRangeException>(() => service.MaxSlots = 0);
        Assert.Throws<ArgumentOutOfRangeException>(() => service.MaxSlots = -3);
    }
}
