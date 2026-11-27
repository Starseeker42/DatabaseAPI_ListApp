using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

// For more information on enabling Web API for empty projects, visit https://go.microsoft.com/fwlink/?LinkID=397860

namespace DatabaseAPI_ListApp.TableControllers.TablesController
{
    [Route("api/tables")]
    [ApiController]
    public class TablesController : ControllerBase
    {
        private readonly IConfiguration _configuration;

        public TablesController(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        [HttpGet]
        public async Task<IActionResult> GetTables()
        {
            try
            {
                string? benutzer = User.Identity?.Name;

                if (string.IsNullOrWhiteSpace(benutzer))
                {
                    return Unauthorized();

                }
                //Holt eine Liste aller vorhandenen Tabellen in der Datenbank
                var connectionString = _configuration.GetConnectionString("SqlServer");

                var tables = new List<object>();

                await using var connection = new SqlConnection(connectionString);

                await connection.OpenAsync();

                const string sql = $"""
                SELECT s.name AS SchemaName, o.name AS Tabellenname
                FROM sys.objects AS o
                INNER JOIN sys.schemas AS s ON s.schema_id = o.schema_id
                WHERE o.type IN ('U', 'V')
                and o.name NOT IN ('UIListenHelper_Auth', 'UIListenHelper_Detail', 'UIListenHelper_Main')
                AND HAS_PERMS_BY_NAME(
                    QUOTENAME(s.name) + '.' + QUOTENAME(o.name),
                    'OBJECT',
                    'SELECT'
                ) = 1
                ORDER BY SchemaName, Tabellenname
                """;

                await using var command = new SqlCommand(sql, connection);

                await using var reader = await command.ExecuteReaderAsync();

                while (await reader.ReadAsync())
                {
                    tables.Add(new
                    {
                        schema = reader.GetString(0),
                        name = reader.GetString(1)
                    });
                }

                return Ok(tables);
            }
            catch (Exception)
            {
                return BadRequest("Die Tabellen konnten nciht aus dem Systemkatalog gelesen werden.");
            }
        }


    }
}
