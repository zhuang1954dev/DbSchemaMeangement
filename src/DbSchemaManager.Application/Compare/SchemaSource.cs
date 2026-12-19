using DbSchemaManager.Application.Settings;

namespace DbSchemaManager.Application.Compare;

/// <summary>比對的來源；基準與目標可任意搭配。</summary>
public abstract record SchemaSource;

/// <summary>實際資料庫；臨時指定的連線不屬於任何專案，也不會存檔。</summary>
public sealed record DatabaseSource(ConnectionSettings Connection) : SchemaSource;

public sealed record FolderSource(string Path) : SchemaSource;

public sealed record GitVersionSource(string Folder, string CommitHash) : SchemaSource;

public sealed record ExportFileSource(string Path) : SchemaSource;
