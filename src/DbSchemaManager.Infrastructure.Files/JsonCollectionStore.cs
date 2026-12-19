using System.Text.Json;
using System.Text.Json.Serialization;
using DbSchemaManager.Application.Collections;

namespace DbSchemaManager.Infrastructure.Files;

/// <summary>每份暫存清單一個 JSON 檔：<c>&lt;root&gt;/&lt;專案 Id&gt;/collections/&lt;清單 Id&gt;.json</c>。</summary>
public sealed class JsonCollectionStore(string root) : ICollectionStore
{
    private const string NoProject = "no-project";

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string DefaultRoot() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DbSchemaManager", "projects");

    public IReadOnlyList<SavedCollection> List(Guid? projectId)
    {
        var folder = Folder(projectId);
        if (!Directory.Exists(folder))
        {
            return [];
        }

        return Directory.EnumerateFiles(folder, "*.json")
            .Select(Read)
            .OfType<SavedCollection>()
            .OrderByDescending(c => c.SavedAt)
            .ToList();
    }

    public void Save(Guid? projectId, SavedCollection collection)
    {
        var folder = Folder(projectId);
        Directory.CreateDirectory(folder);
        File.WriteAllText(FileOf(folder, collection.Id), JsonSerializer.Serialize(collection, Options));
    }

    public void Delete(Guid? projectId, Guid collectionId)
    {
        var path = FileOf(Folder(projectId), collectionId);
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    private string Folder(Guid? projectId) =>
        Path.Combine(root, projectId?.ToString() ?? NoProject, "collections");

    private static string FileOf(string folder, Guid id) => Path.Combine(folder, id + ".json");

    private static SavedCollection? Read(string path)
    {
        using var stream = File.OpenRead(path);
        return JsonSerializer.Deserialize<SavedCollection>(stream, Options);
    }
}
