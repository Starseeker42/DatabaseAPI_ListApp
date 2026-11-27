using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Reflection.PortableExecutable;
using System.Text.Json;
using System.Diagnostics;

// For more information on enabling Web API for empty projects, visit https://go.microsoft.com/fwlink/?LinkID=397860

namespace DatabaseAPI_ListApp.ListControllersJSON.ListContentController
{
    [Route("api/tables/json")]
    [ApiController]
    public class ListContentController : ControllerBase
    {
        private readonly IConfiguration _configuration;

        public ListContentController(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        [HttpGet("{filename}/ListContent")]
        public async Task<IActionResult> GetListContent(string filename, [FromQuery(Name = "page")] int page = 1, [FromQuery(Name = "sortColumn")] string? sortColumn = null, [FromQuery(Name = "ascending")] bool ascending = true, [FromQuery(Name = "filters")] Dictionary<string, string>? filters = null)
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
                Measure("Start JSON");
                if (string.IsNullOrWhiteSpace(filename))
                {
                    return BadRequest("Es wurde keine Listenname übergeben");
                }

                if (filename.Contains('/') || filename.Contains('\\'))
                {
                    return BadRequest("Der Listenname enthält und nicht erlaubtes Zaichen.");
                }

                //Paging
                const int pageSize = 100;
                if (page < 1)
                {
                    return BadRequest("Die Seitennummer muss mindestens 1 sein.");
                }
                long offset = ((long)page - 1) * pageSize;

                string ordner = @"C:\ListApp\Config";
                string dateipfad = Path.Combine(ordner, $"{filename}.json");

                if (!System.IO.File.Exists(dateipfad))
                {
                    return NotFound("Die Datei wurde nicht gefunden.");
                }

                // JSON-Datei als Text laden
                string json = await System.IO.File.ReadAllTextAsync(dateipfad);
                var optionen = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };

                // Gesamte JSON inklusive Spalten einlesen
                List? geladeneListe = JsonSerializer.Deserialize<List>(json, optionen);


                if (geladeneListe == null)
                {
                    return BadRequest("Die JSON-Datei enthält keine Liste.");
                }

                //Benutzerprüfung
                bool istBesitzer = string.Equals(
                    geladeneListe.Besitzer,
                    User.Identity!.Name,
                    StringComparison.OrdinalIgnoreCase
                );

                bool istOeffentlich = string.Equals(
                    geladeneListe.Sichtbarkeit,
                    "public",
                    StringComparison.OrdinalIgnoreCase
                );

                if (!istBesitzer && !istOeffentlich)
                {
                    return Forbid();
                }

                //Spalten nach Spaltennummer sortieren
                var sortierteSpalten = geladeneListe.Spalten.OrderBy(column => column.Spaltennummer).ToList();
                Measure("JSON-Konfiguration geladen");

                //Holt Daten zum Befüllen der Liste aus Datenbank
                var connectionString = _configuration.GetConnectionString("SqlServer");

                await using var connection = new SqlConnection(connectionString);

                await connection.OpenAsync();
                Measure("SQL-Verbindung geöffnet");
                //Listeninhalt holen
                var rows = new List<object?[]>();

                //Tabelle und Schema prüfen
                string tableName = await GetTableNameSafeAsync(geladeneListe.Schema, geladeneListe.Tabelle, connection);
                Measure("Tabelle geprüft");

                if (tableName == "")
                {
                    return BadRequest("Die angegebene Tabelle oder Sicht wurde im Schema nicht gefunden.");
                }

                var fields = sortierteSpalten.Select(column => $"{column.Spalte}");
                string helper = "";
                List<String> fieldsSafe = new List<string>();

                //Felder prüfen
                foreach (var field in fields)
                {
                    helper = await GetFieldNameSafeAsync(geladeneListe.Schema, geladeneListe.Tabelle, field, connection);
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
                var allowedColumns = sortierteSpalten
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

                var returnvalue = Ok(new
                {
                    columns = sortierteSpalten.Select(column => new
                    {
                        name = column.Spalte,
                        nummer = column.Spaltennummer,
                        orientierung = column.Orientierung,
                        breite = column.Breite,
                        titel = column.Titel,
                        datentyp = column.Datentyp
                    }).ToList(),
                    hasMore,
                    rows
                });
                Measure("Antwort erstellt");

                return returnvalue;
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

   

    public class List
    {
        public string Schema { get; set; } = "";
        public string Tabelle { get; set; } = "";
        public string Besitzer { get; set; } = "";
        public string Sichtbarkeit { get; set; } = "";
        public List<ListField> Spalten { get; set; } = new List<ListField>();
    }

    public class ListField
    {
        public string Spalte { get; set; } = "";
        public string Titel { get; set; } = "";
        public string Datentyp { get; set; } = "";
        public int Spaltennummer { get; set; }
        public string Orientierung { get; set; } = "";
        public int Breite { get; set; }
    }
}
