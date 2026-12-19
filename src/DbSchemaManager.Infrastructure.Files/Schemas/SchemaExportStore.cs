using System.Security.Cryptography;
using System.Text;
using DbSchemaManager.Application.Schemas;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Infrastructure.Files.Schemas;

/// <summary>
/// 匯出檔：未加密時是純 YAML 文字；加密時是
/// <c>"DBSMENC1" ‖ salt(16) ‖ nonce(12) ‖ tag(16) ‖ ciphertext</c>，
/// 以 PBKDF2-SHA256（600,000 次）從密碼產生金鑰，AES-256-GCM 加密整個 YAML，標頭（magic、salt）列為驗證資料。
/// </summary>
public sealed class SchemaExportStore : ISchemaExportStore
{
    private static readonly byte[] Magic = "DBSMENC1"u8.ToArray();
    private const int SaltSize = 16;
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private const int Iterations = 600_000;
    private const int KeySize = 32;

    public void Write(string path, DatabaseSchema schema, string? password)
    {
        var yaml = Encoding.UTF8.GetBytes(SchemaYaml.Serializer.Serialize(ToDto(schema)));
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (directory is not null)
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllBytes(path, string.IsNullOrEmpty(password) ? yaml : Encrypt(yaml, password));
    }

    public bool IsEncrypted(string path)
    {
        using var stream = File.OpenRead(path);
        var head = new byte[Magic.Length];
        return stream.Read(head) == Magic.Length && head.AsSpan().SequenceEqual(Magic);
    }

    public DatabaseSchema Read(string path, string? password)
    {
        var bytes = File.ReadAllBytes(path);
        if (bytes.AsSpan().StartsWith(Magic))
        {
            if (string.IsNullOrEmpty(password))
            {
                throw new PasswordRequiredException();
            }

            bytes = Decrypt(bytes, password);
        }

        return FromDto(SchemaYaml.Deserializer.Deserialize<ExportDto>(Encoding.UTF8.GetString(bytes)));
    }

    private static byte[] Encrypt(byte[] plain, string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var cipher = new byte[plain.Length];
        var tag = new byte[TagSize];
        using (var aes = new AesGcm(DeriveKey(password, salt), TagSize))
        {
            aes.Encrypt(nonce, plain, cipher, tag, Header(salt));
        }

        return [.. Header(salt), .. nonce, .. tag, .. cipher];
    }

    private static byte[] Decrypt(byte[] file, string password)
    {
        if (file.Length < Magic.Length + SaltSize + NonceSize + TagSize)
        {
            throw new WrongPasswordException();
        }

        var salt = file[Magic.Length..(Magic.Length + SaltSize)];
        var offset = Magic.Length + SaltSize;
        var nonce = file[offset..(offset + NonceSize)];
        var tag = file[(offset + NonceSize)..(offset + NonceSize + TagSize)];
        var cipher = file[(offset + NonceSize + TagSize)..];
        var plain = new byte[cipher.Length];
        try
        {
            using var aes = new AesGcm(DeriveKey(password, salt), TagSize);
            aes.Decrypt(nonce, cipher, tag, plain, Header(salt));
        }
        catch (CryptographicException)
        {
            throw new WrongPasswordException();
        }

        return plain;
    }

    private static byte[] Header(byte[] salt) => [.. Magic, .. salt];

    private static byte[] DeriveKey(string password, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, KeySize);

    private static ExportDto ToDto(DatabaseSchema schema) => new()
    {
        DbKind = SchemaYaml.CamelCase(schema.Kind),
        Tables = schema.Tables.Select(SchemaYaml.ToDto).ToList(),
        Views = schema.Views.Select(o => SchemaYaml.ToDto(o.Name, o.Definition)).ToList(),
        Procedures = schema.Procedures.Select(o => SchemaYaml.ToDto(o.Name, o.Definition)).ToList(),
        Functions = schema.Functions.Select(o => SchemaYaml.ToDto(o.Name, o.Definition)).ToList(),
        Triggers = schema.Triggers.Select(o => SchemaYaml.ToDto(o.Name, o.Definition)).ToList(),
        Types = schema.Types.Select(o => SchemaYaml.ToDto(o.Name, o.Definition)).ToList(),
    };

    private static DatabaseSchema FromDto(ExportDto dto) => new(
        Enum.Parse<DatabaseKind>(dto.DbKind, ignoreCase: true),
        Tables: dto.Tables.Select(SchemaYaml.FromDto).ToList(),
        Views: dto.Views.Select(d => new View(d.Name, d.Definition)).ToList(),
        Procedures: dto.Procedures.Select(d => new StoredProcedure(d.Name, d.Definition)).ToList(),
        Functions: dto.Functions.Select(d => new Function(d.Name, d.Definition)).ToList(),
        Triggers: dto.Triggers.Select(d => new Trigger(d.Name, d.Definition)).ToList(),
        Types: dto.Types.Select(d => new UserType(d.Name, d.Definition)).ToList());
}
