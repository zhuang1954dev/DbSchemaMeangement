using System.Text;
using DbSchemaManager.Application.Sql;

namespace DbSchemaManager.Infrastructure.Files;

/// <summary>以含 BOM 的 UTF-8 寫出，SSMS、SQL Developer 開啟時中文註解不會變成亂碼。</summary>
public sealed class SqlFileWriter : ISqlFileWriter
{
    public void Write(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
    }
}
