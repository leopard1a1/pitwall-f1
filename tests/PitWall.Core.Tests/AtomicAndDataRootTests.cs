using System.Text;
using PitWall.Storage;

namespace PitWall.Core.Tests;

public sealed class AtomicAndDataRootTests
{
    [Fact]
    public void Atomic_write_replaces_content_and_leaves_no_temp_files()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "nested", "value.json");
        var writer = new AtomicFileWriter();

        writer.WriteText(path, "first");
        writer.WriteText(path, "second");

        Assert.Equal("second", File.ReadAllText(path, Encoding.UTF8));
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(path)!, "*.tmp-*", SearchOption.TopDirectoryOnly));
    }

    [Fact]
    public void Failure_before_replace_preserves_the_previously_committed_document()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "value.json");
        new AtomicFileWriter().WriteText(path, "committed");
        var writer = new AtomicFileWriter(new ThrowingInjector(AtomicWritePhase.BeforeReplace));

        Assert.Throws<StorageWriteException>(() => writer.WriteText(path, "uncommitted"));

        Assert.Equal("committed", File.ReadAllText(path));
        Assert.Empty(Directory.GetFiles(temp.Path, "*.tmp-*"));
    }

    [Fact]
    public void Failure_after_replace_reports_error_but_new_document_was_committed()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "value.json");
        var writer = new AtomicFileWriter(new ThrowingInjector(AtomicWritePhase.AfterReplace));

        Assert.Throws<StorageWriteException>(() => writer.WriteText(path, "new"));

        Assert.Equal("new", File.ReadAllText(path));
        Assert.Empty(Directory.GetFiles(temp.Path, "*.tmp-*"));
    }

    [Fact]
    public void Corrupt_json_fails_with_typed_error_and_preserves_original_bytes()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "broken.json");
        var bytes = Encoding.UTF8.GetBytes("{ broken");
        File.WriteAllBytes(path, bytes);
        var store = new JsonFileStore(new AtomicFileWriter());

        Assert.Throws<CorruptDocumentException>(() => store.Read<Dictionary<string, string>>(path));
        Assert.Equal(bytes, File.ReadAllBytes(path));
    }

    [Fact]
    public void Fresh_data_root_gets_version_marker()
    {
        using var temp = new TempDirectory();
        var layout = new DataDirectoryLayout(temp.Path);

        DataRootBootstrapper.InitializeOrValidate(layout);

        Assert.True(File.Exists(layout.VersionFile));
        var marker = new JsonFileStore(new AtomicFileWriter()).Read<DataFormatMarker>(layout.VersionFile);
        Assert.Equal(DataRootBootstrapper.SupportedFormatVersion, marker.DataFormatVersion);
    }

    [Fact]
    public void Newer_format_is_refused_without_modifying_marker()
    {
        using var temp = new TempDirectory();
        var layout = new DataDirectoryLayout(temp.Path);
        var bytes = Encoding.UTF8.GetBytes(
            $$"""{"dataFormatVersion":{{DataRootBootstrapper.SupportedFormatVersion + 1}},"minimumReaderVersion":1,"writerVersion":"9.0"}""");
        File.WriteAllBytes(layout.VersionFile, bytes);

        var error = Assert.Throws<DataFormatException>(() => DataRootBootstrapper.InitializeOrValidate(layout));

        Assert.Equal(DataFormatErrorKind.NewerFormat, error.Kind);
        Assert.Equal(bytes, File.ReadAllBytes(layout.VersionFile));
    }

    [Fact]
    public void Corrupt_marker_is_refused_and_not_rewritten()
    {
        using var temp = new TempDirectory();
        var layout = new DataDirectoryLayout(temp.Path);
        var bytes = Encoding.UTF8.GetBytes("not json");
        File.WriteAllBytes(layout.VersionFile, bytes);

        Assert.Throws<DataFormatException>(() => DataRootBootstrapper.InitializeOrValidate(layout));
        Assert.Equal(bytes, File.ReadAllBytes(layout.VersionFile));
    }

    [Fact]
    public void Data_directory_lock_is_exclusive_until_disposed()
    {
        using var temp = new TempDirectory();
        var layout = new DataDirectoryLayout(temp.Path);

        using (var first = DataDirectoryLock.TryAcquire(layout))
        {
            Assert.NotNull(first);
            Assert.Null(DataDirectoryLock.TryAcquire(layout));
        }

        using var second = DataDirectoryLock.TryAcquire(layout);
        Assert.NotNull(second);
    }

    private sealed class ThrowingInjector(AtomicWritePhase target) : IFileFaultInjector
    {
        public void Before(AtomicWritePhase phase, string targetPath)
        {
            if (phase == target)
            {
                throw new IOException("injected failure");
            }
        }
    }
}

