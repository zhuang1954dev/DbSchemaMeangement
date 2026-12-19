using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Domain.Tests;

public class ColumnTypeMapperTests
{
    [Theory]
    [InlineData(DatabaseKind.SqlServer, "int", GenericType.Int)]
    [InlineData(DatabaseKind.SqlServer, "bigint", GenericType.BigInt)]
    [InlineData(DatabaseKind.SqlServer, "bit", GenericType.Boolean)]
    [InlineData(DatabaseKind.SqlServer, "datetime2", GenericType.DateTime)]
    [InlineData(DatabaseKind.SqlServer, "datetimeoffset", GenericType.DateTimeOffset)]
    [InlineData(DatabaseKind.SqlServer, "uniqueidentifier", GenericType.Guid)]
    [InlineData(DatabaseKind.MySql, "mediumint", GenericType.Int)]
    [InlineData(DatabaseKind.MySql, "datetime", GenericType.DateTime)]
    [InlineData(DatabaseKind.MySql, "json", GenericType.Json)]
    [InlineData(DatabaseKind.MySql, "longblob", GenericType.Binary)]
    [InlineData(DatabaseKind.PostgreSql, "integer", GenericType.Int)]
    [InlineData(DatabaseKind.PostgreSql, "double precision", GenericType.Double)]
    [InlineData(DatabaseKind.PostgreSql, "timestamp with time zone", GenericType.DateTimeOffset)]
    [InlineData(DatabaseKind.PostgreSql, "timestamp without time zone", GenericType.DateTime)]
    [InlineData(DatabaseKind.PostgreSql, "jsonb", GenericType.Json)]
    [InlineData(DatabaseKind.PostgreSql, "uuid", GenericType.Guid)]
    [InlineData(DatabaseKind.Oracle, "DATE", GenericType.DateTime)]
    [InlineData(DatabaseKind.Oracle, "TIMESTAMP(6)", GenericType.DateTime)]
    [InlineData(DatabaseKind.Oracle, "TIMESTAMP(6) WITH TIME ZONE", GenericType.DateTimeOffset)]
    [InlineData(DatabaseKind.Oracle, "BLOB", GenericType.Binary)]
    public void Maps_db_type_to_generic_type(DatabaseKind kind, string dbType, GenericType expected)
    {
        var result = ColumnTypeMapper.Map(kind, dbType);

        Assert.Equal(expected, result.Type);
        Assert.Equal(dbType, result.DbType);
    }

    [Theory]
    [InlineData(DatabaseKind.SqlServer, "varchar", false)]
    [InlineData(DatabaseKind.SqlServer, "nvarchar", true)]
    [InlineData(DatabaseKind.Oracle, "VARCHAR2", false)]
    [InlineData(DatabaseKind.Oracle, "NVARCHAR2", true)]
    [InlineData(DatabaseKind.MySql, "varchar", true)]
    [InlineData(DatabaseKind.PostgreSql, "character varying", true)]
    public void String_types_keep_length_and_unicode(DatabaseKind kind, string dbType, bool unicode)
    {
        var result = ColumnTypeMapper.Map(kind, dbType, length: 50, precision: 10, scale: 2);

        Assert.Equal(GenericType.String, result.Type);
        Assert.Equal(50, result.Length);
        Assert.Null(result.Precision);
        Assert.Null(result.Scale);
        Assert.Equal(unicode, result.Unicode);
    }

    [Fact]
    public void Sql_server_max_string_becomes_text_without_length()
    {
        var result = ColumnTypeMapper.Map(DatabaseKind.SqlServer, "nvarchar", length: -1);

        Assert.Equal(GenericType.Text, result.Type);
        Assert.Null(result.Length);
        Assert.True(result.Unicode);
    }

    [Fact]
    public void Sql_server_max_binary_stays_binary_without_length()
    {
        var result = ColumnTypeMapper.Map(DatabaseKind.SqlServer, "varbinary", length: -1);

        Assert.Equal(GenericType.Binary, result.Type);
        Assert.Null(result.Length);
    }

    [Theory]
    [InlineData(DatabaseKind.SqlServer, "decimal")]
    [InlineData(DatabaseKind.MySql, "decimal")]
    [InlineData(DatabaseKind.PostgreSql, "numeric")]
    public void Decimal_types_keep_precision_and_scale(DatabaseKind kind, string dbType)
    {
        var result = ColumnTypeMapper.Map(kind, dbType, length: 9, precision: 18, scale: 4);

        Assert.Equal(GenericType.Decimal, result.Type);
        Assert.Equal(18, result.Precision);
        Assert.Equal(4, result.Scale);
        Assert.Null(result.Length);
    }

    [Theory]
    [InlineData(4, 0, GenericType.SmallInt)]
    [InlineData(9, 0, GenericType.Int)]
    [InlineData(18, null, GenericType.BigInt)]
    [InlineData(19, 0, GenericType.Decimal)]
    [InlineData(10, 2, GenericType.Decimal)]
    [InlineData(null, null, GenericType.Decimal)]
    public void Oracle_number_maps_by_precision_and_scale(int? precision, int? scale, GenericType expected)
    {
        var result = ColumnTypeMapper.Map(DatabaseKind.Oracle, "NUMBER", precision: precision, scale: scale);

        Assert.Equal(expected, result.Type);
        Assert.Equal(precision, result.Precision);
        Assert.Equal(scale, result.Scale);
    }

    [Theory]
    [InlineData(DatabaseKind.SqlServer, "geography")]
    [InlineData(DatabaseKind.MySql, "enum")]
    [InlineData(DatabaseKind.PostgreSql, "tsvector")]
    [InlineData(DatabaseKind.Oracle, "ROWID")]
    public void Unknown_type_maps_to_other(DatabaseKind kind, string dbType)
    {
        var result = ColumnTypeMapper.Map(kind, dbType, length: 10, precision: 5, scale: 1);

        Assert.Equal(GenericType.Other, result.Type);
        Assert.Equal(dbType, result.DbType);
        Assert.Null(result.Length);
        Assert.Null(result.Precision);
        Assert.Null(result.Scale);
        Assert.Null(result.Unicode);
    }

    [Fact]
    public void Matching_ignores_case_and_surrounding_whitespace()
    {
        var result = ColumnTypeMapper.Map(DatabaseKind.SqlServer, "  INT ");

        Assert.Equal(GenericType.Int, result.Type);
    }
}
