using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using System.Collections.Generic;
using System.Data;
using System.Reflection.PortableExecutable;
using System.Diagnostics;

// For more information on enabling Web API for empty projects, visit https://go.microsoft.com/fwlink/?LinkID=397860

namespace DatabaseAPI_ListApp.ListControllersTabellen.ListContentController
{
    [Route("api/tables")]
    
    [ApiController]
    public class ListContentController_JSON : ControllerBase
    {
        private readonly IConfiguration _configuration;

        public ListContentController_JSON(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        [HttpGet("{listID}/ListContent")]
        
        public async Task<IActionResult> GetListContent(int listID, [FromQuery(Name = "page")] int page = 1, [FromQuery(Name = "sortColumn")] string? sortColumn = null, [FromQuery(Name = "ascending")] bool ascending = true, [FromQuery(Name = "filters")] Dictionary<string, string>? filters = null)
        {
            string? benutzer = User.Identity?.Name;

            if (string.IsNullOrWhiteSpace(benutzer))
            {
                return Unauthorized();

            }

            var timer = Stopwatch.StartNew();
            long previousMs = 0;

            void Measure(string step)
            {
                long currentMs = timer.ElapsedMilliseconds;

                Console.WriteLine(
                    $"Page={page}, {step}: " +
                    $"{currentMs - previousMs} ms, Gesamt={currentMs} ms");

                previousMs = currentMs;
            }

            try
            {
                Measure("Start Table");
                string tableName = "";
                string table, schema;

                if (listID == 0)
                {
                    return BadRequest("Es wurde keine Listen-ID übergeben");
                }

                //Paging
                const int pageSize = 100;
                if (page < 1)
                {
                    return BadRequest("Die Seitennummer muss mindestens 1 sein.");
                }
                long offset = ((long)page - 1) * pageSize;

                //Holt Daten zum Befüllen der Liste aus Datenbank
                var connectionString = _configuration.GetConnectionString("SqlServer");

                await using var connection = new SqlConnection(connectionString);

                await connection.OpenAsync();
                Measure("SQL-Verbindung geöffnet");

                //Tabelle holen
                const string sql1 = """
                SELECT Liste, [Schema], Tabelle, Besitzer, Sichtbarkeit
                FROM UIListenHelper_Main
                WHERE id =  @Id
                """;

                await using var command1 = new SqlCommand(sql1, connection);

                command1.Parameters.AddWithValue("@Id", listID);

                await using var reader1 = await command1.ExecuteReaderAsync();


                if (await reader1.ReadAsync())
                {
                    string besitzer = reader1.GetString(reader1.GetOrdinal("Besitzer"));
                    string sichtbarkeit = reader1.GetString(reader1.GetOrdinal("Sichtbarkeit"));
                    bool istBesitzer = string.Equals(
                        besitzer,
                        User.Identity!.Name,
                        StringComparison.OrdinalIgnoreCase
                    );

                    bool istOeffentlich = string.Equals(
                        sichtbarkeit,
                        "public",
                        StringComparison.OrdinalIgnoreCase
                    );
                    if (!istBesitzer && !istOeffentlich)
                    {
                        return Forbid();
                    }

                    table = reader1.GetString("Tabelle");
                    schema = reader1.GetString("Schema");
                }
                else
                {
                    return NotFound($"Für die List ID {listID} wurde keine Tabelle gefunden");
                }
                await reader1.CloseAsync();
                Measure("Listenkopf geladen");

                //Tabelle und Schema prüfen
                tableName = await GetTableNameSafeAsync(schema, table, connection);
                Measure("Tabelle geprüft");

                if (tableName == "")
                {
                    return BadRequest("Die angegebene Tabelle oder Sicht wurde im Schema nicht gefunden.");
                }

                //Felder holen
                var listFields = new List<(string Spalte, int Spaltennummer, string orientierung, int breite, string titel, string datentyp)>();

                const string sql2 = """
                SELECT Spalte, Spaltennummer, Orientierung, Breite, Titel, Datentyp
                FROM UIListenHelper_Detail
                Where ListenID = @Id 
                order by Spaltennummer
                """;

                await using var command2 = new SqlCommand(sql2, connection);

                command2.Parameters.AddWithValue("@Id", listID);

                await using var reader2 = await command2.ExecuteReaderAsync();

                while (await reader2.ReadAsync())
                {
                    listFields.Add((
                        reader2.GetString(0),
                        reader2.GetInt32(1),
                        reader2.GetString(2),
                        reader2.GetInt32(3),
                        reader2.GetString(4),
                        reader2.GetString(5)
                    ));
                }
                await reader2.CloseAsync();
                Measure("Spaltenkonfiguration geladen");

                //Listeninhalt holen
                var rows = new List<object?[]>();
                var fields = listFields.Select(column => $"{column.Spalte}");
                string helper = "";
                List<String> fieldsSafe = new List<string>();

                //Felder prüfen
                foreach (var field in fields)
                {
                    helper = await GetFieldNameSafeAsync(schema, table, field, connection);
                    if (helper != "")
                    {
                        fieldsSafe.Add(helper);
                    }
                    else
                    {
                        return BadRequest("Eines der angegebenen Felder wurde im Schema nicht gefunden.");
                    }
                }
                Measure("Felder geprüft");

                //Filter
                var conditions = new List<string>();
                var filterParameters = new List<SqlParameter>();
                var allowedColumns = listFields
                    .Select(column => column.Spalte)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);

                if (filters != null)
                {
                    foreach (var filter in filters)
                    {
                        if (!allowedColumns.Contains(filter.Key))
                        {
                            return BadRequest($"Die Filterspalte '{filter.Key}' ist nicht zulässig.");
                        }

                        if (string.IsNullOrWhiteSpace(filter.Value))
                        {
                            continue;
                        }

                        string columnName = filter.Key.Replace("]", "]]");
                        string parameterName = $"@Filter{filterParameters.Count}";

                        // LIKE-Sonderzeichen als normalen Suchtext behandeln.
                        string searchValue = filter.Value
                            .Replace("~", "~~")
                            .Replace("%", "~%")
                            .Replace("_", "~_")
                            .Replace("[", "~[");

                        conditions.Add($"CONVERT(nvarchar(max), [{columnName}]) LIKE {parameterName} ESCAPE '~'");

                        filterParameters.Add(
                            new SqlParameter(parameterName, SqlDbType.NVarChar, -1)
                            {
                                Value = $"%{searchValue}%"
                            });
                    }
                }

                //Sortierspalte prüfen
                if (sortColumn != null && !allowedColumns.Contains(sortColumn))
                {
                    return BadRequest($"Die Sortierspalte '{sortColumn}' ist nicht zulässig.");
                }

                string sqlWhere = "";
                if (filterParameters.Count > 0)
                {
                    sqlWhere = "WHERE " + string.Join(" AND ", conditions);
                }

                string sql3 = $"""
                SELECT {string.Join(", ", fieldsSafe)} FROM {tableName} 
                {sqlWhere} 
                ORDER BY {sortColumn ?? fieldsSafe.First()} {(ascending ? "ASC" : "DESC")}
                OFFSET @Offset ROWS
                FETCH NEXT @Fetch ROWS ONLY
                """;

                await using var command3 = new SqlCommand(sql3, connection);
                command3.Parameters.AddRange(filterParameters.ToArray());
                command3.Parameters.Add("@Offset", SqlDbType.BigInt).Value = offset;
                command3.Parameters.Add("@Fetch", SqlDbType.Int).Value = pageSize + 1; //+1 zum prüfen ob weitere Seite existiert
                Measure("Datenabfrage vorbereitet");
                await using var reader3 = await command3.ExecuteReaderAsync();
                Measure("Datenabfrage gestartet");

                while (await reader3.ReadAsync())
                {
                    var row = new object?[reader3.FieldCount];

                    for (int i = 0; i < reader3.FieldCount; i++)
                    {
                        row[i] = reader3.IsDBNull(i) ? null : reader3.GetValue(i);
                    }

                    rows.Add(row);
                }
                Measure("Datenseite vollständig gelesen");

                //Paging
                bool hasMore = rows.Count > pageSize;
                if (hasMore)
                {
                    rows.RemoveAt(pageSize);
                }

                var returnValue = Ok(new
                {
                    columns = listFields.Select(column => new
                    {
                        name = column.Spalte,
                        nummer = column.Spaltennummer,
                        orientierung = column.orientierung,
                        breite = column.breite,
                        titel = column.titel,
                        datentyp = column.datentyp
                    }).ToList(),
                    hasMore,
                    rows
                });
                Measure("Antwort erstellt");

                return returnValue;
            }
            catch (Exception)
            {
                return BadRequest($"Der Listeninhalt konnte nicht ermittelt werden.");
            }
            
        }

        public async Task<string> GetTableNameSafeAsync(string schema, string table, SqlConnection connection)
        {
            try
            {
                const string sql = $"""
                SELECT s.name AS SchemaName, o.name AS Tabellenname
                FROM sys.objects AS o
                INNER JOIN sys.schemas AS s ON s.schema_id = o.schema_id
                WHERE o.type IN ('U', 'V')
                    AND s.name = @Schema
                    AND o.name = @Table
                    AND HAS_PERMS_BY_NAME(
                        QUOTENAME(s.name) + '.' + QUOTENAME(o.name),
                        'OBJECT',
                        'SELECT'
                    ) = 1
                """;
                await using var command = new SqlCommand(sql, connection);
                command.Parameters.AddWithValue("@Schema", schema);
                command.Parameters.AddWithValue("@Table", table);
                await using var reader = await command.ExecuteReaderAsync();

                if (await reader.ReadAsync())
                {
                    string safeSchema = reader.GetString(0).Replace("]", "]]");
                    string safeTable = reader.GetString(1).Replace("]", "]]");

                    return $"[{safeSchema}].[{safeTable}]";
                }
                else
                {
                    return "";
                }
            }
            catch (Exception)
            {
                return "";
            }
        }

        public async Task<string> GetFieldNameSafeAsync(string schema, string table, string field, SqlConnection connection)
        {
            try
            {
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
                    AND c.name = @Field
                    AND HAS_PERMS_BY_NAME(
                        QUOTENAME(s.name) + '.' + QUOTENAME(o.name),
                        'OBJECT',
                        'SELECT'
                    ) = 1
                """;
                await using var command = new SqlCommand(sql, connection);

                command.Parameters.AddWithValue("@TableName", table);
                command.Parameters.AddWithValue("@schema", schema);
                command.Parameters.AddWithValue("@Field", field);

                await using var reader = await command.ExecuteReaderAsync();

                if (await reader.ReadAsync())
                {
                    string safeField = reader.GetString(0).Replace("]", "]]");
                    return safeField;
                }
                else
                {
                    return "";
                }
            }
            catch (Exception)
            {
                return "";
            }
        }
    }
}
