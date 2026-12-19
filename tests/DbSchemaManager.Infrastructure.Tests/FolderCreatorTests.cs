using DbSchemaManager.Infrastructure.Files;

namespace DbSchemaManager.Infrastructure.Tests;

public sealed class FolderCreatorTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, true);
        }
    }

    [Fact]
    public void EnsureExists_creates_missing_nested_folders()
    {
        var path = Path.Combine(_dir, "a", "b");

        new FolderCreator().EnsureExists(path);

        Assert.True(Directory.Exists(path));
    }

    [Fact]
    public void EnsureExists_keeps_existing_folder_contents()
    {
        Directory.CreateDirectory(_dir);
        var file = Path.Combine(_dir, "database.yaml");
        File.WriteAllText(file, "x");

        new FolderCreator().EnsureExists(_dir);

        Assert.True(File.Exists(file));
    }
}
