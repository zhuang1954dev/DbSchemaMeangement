using DbSchemaManager.Application.Projects;

namespace DbSchemaManager.Infrastructure.Files;

public sealed class FolderCreator : IFolderCreator
{
    public void EnsureExists(string path) => Directory.CreateDirectory(path);
}
