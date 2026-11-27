using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

// For more information on enabling Web API for empty projects, visit https://go.microsoft.com/fwlink/?LinkID=397860

namespace DatabaseAPI_ListApp.TableControllers.TableFieldsControllerWrite
{
    [Route("api/tables")]
    [ApiController]
    public class TableFieldsControllerWrite : ControllerBase
    {
        private readonly IConfiguration _configuration;

        public TableFieldsControllerWrite(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        [HttpGet("{schema}/{tableName}/columns")]
        public async Task<IActionResult> GetColumns(string schema, string tableName)
        {
            try
            {
                string? benutzer = User.Identity?.Name;

                if (string.IsNullOrWhiteSpace(benutzer))
                {
                    return Unauthorized();
                }

                if (string.IsNullOrWhiteSpace(schema) || string.IsNullOrWhiteSpace(tableName))
                {
                    return BadRequest("Schema oder Tabellenname fehlen.");
                }
                //Holt die Spalteninformationen für die angegebene Tabelle aus dem Systemkatalog
                var connectionString = _configuration.GetConnectionString("SqlServer");

                var tablefields = new List<object>();

                await using var connection = new SqlConnection(connectionString);

                await connection.OpenAsync();

                const string sql = """
                SELECT
                    c.name AS ColumnName,
                    ty.name AS DataType,
                    c.max_length AS MaxLength,
                    c.is_nullable AS IsNullable
                FROM sys.objects AS o
                INNER JOIN sys.schemas AS s ON o.schema_id = s.schema_id
                INNER JOIN sys.columns AS c ON o.object_id = c.object_id
                INNER JOIN sys.types AS ty ON c.user_type_id = ty.user_type_id
                WHERE o.type IN ('U', 'V')
                    AND o.name = @TableName
                    AND s.name = @schema
                    AND HAS_PERMS_BY_NAME(
                        QUOTENAME(s.name) + '.' + QUOTENAME(o.name),
                        'OBJECT',
                        'SELECT'
                    ) = 1
                ORDER BY c.column_id;
                """;

                await using var command = new SqlCommand(sql, connection);

                command.Parameters.AddWithValue("@TableName", tableName);
                command.Parameters.AddWithValue("@schema", schema);

                await using var reader = await command.ExecuteReaderAsync();

                while (await reader.ReadAsync())
                {
                    tablefields.Add(new
                    {
                        name = reader.GetString(0),
                        dataType = reader.GetString(1),
                        maxLength = reader.GetInt16(2),
                        nullable = reader.GetBoolean(3)
                    });
                }

                return Ok(tablefields);
            }
            catch (Exception)
            {
                return BadRequest("Die Spalteninformationen konnten nicht aus dem Systemkatalog gelesen werden.");
            }
            
        }
    }
}
