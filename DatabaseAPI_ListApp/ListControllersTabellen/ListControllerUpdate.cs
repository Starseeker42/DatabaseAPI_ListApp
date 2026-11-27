using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Runtime.CompilerServices;
using System.Transactions;

// For more information on enabling Web API for empty projects, visit https://go.microsoft.com/fwlink/?LinkID=397860

namespace DatabaseAPI_ListApp.ListControllersTabellen.ListControllerUpdate
{
    [Route("api/tables")]
    [ApiController]
    public class ListControllerUpdate : ControllerBase
    {
        private readonly IConfiguration _configuration;

        public ListControllerUpdate(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        [HttpPost("{Id}/UpdateList")]
        public async Task<IActionResult> UpdateList(int Id, [FromBody] CreateTableRequest request)
        {
            try
            {
                string? benutzer = User.Identity?.Name;

                if (string.IsNullOrWhiteSpace(benutzer))
                {
                    return Unauthorized();
                }

                if (Id == 0)
                {
                    return BadRequest("Es wurde keine Listen-ID übergeben");
                }

                //Prüfen ob Daten vollständig sind
                if (string.IsNullOrWhiteSpace(request.Liste) || string.IsNullOrWhiteSpace(request.Schema) || string.IsNullOrWhiteSpace(request.Tabelle))
                {
                    return BadRequest("Liste, Schema und Tabelle müssen angegeben werden.");
                }

                if (request.Spalten == null || request.Spalten.Count == 0)
                {
                    return BadRequest("Mindestens eine Spalte muss angegeben werden.");
                }

                if (request.Sichtbarkeit is not ("public" or "private"))
                {
                    return BadRequest("Ungültige Sichtbarkeit.");
                }

                if (request.Spalten.Any(spalte => spalte == null ||
                    string.IsNullOrWhiteSpace(spalte.Spalte) ||
                    string.IsNullOrWhiteSpace(spalte.Titel) ||
                    string.IsNullOrWhiteSpace(spalte.Datentyp) ||
                    spalte.Spaltennummer <= 0 ||
                    spalte.Breite <= 0 ||
                    spalte.Orientierung is not ("left" or "right" or "center")))
                {
                    return BadRequest("Die Spaltenkonfiguration ist ungültig.");
                }

                if (request.Spalten
                    .GroupBy(spalte => spalte.Spaltennummer)
                    .Any(gruppe => gruppe.Count() > 1))
                {
                    return BadRequest("Feldnummern dürfen nicht doppelt vorkommen.");
                }
                if (request.Spalten.Sum(spalte => (long)spalte.Breite) != 100)
                {
                    return BadRequest("Die Spaltenbreiten müssen zusammen 100 % ergeben.");
                }

                //Schreibt die Liste und deren Tabelle in die Halfstabelle UIListenHelper_Main
                var connectionString = _configuration.GetConnectionString("SqlServer");
                await using var connection = new SqlConnection(connectionString);

                await connection.OpenAsync();

                //Benutzerprüfung
                await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();

              
                const string sqlCheck = """
                    SELECT Besitzer
                    FROM dbo.UIListenHelper_Main WITH (UPDLOCK, HOLDLOCK)
                    WHERE ID = @Id;
                    """;

                await using (var commandCheck = new SqlCommand(
                    sqlCheck,
                    connection,
                    transaction))
                {
                    commandCheck.Parameters.Add("@Id", SqlDbType.Int).Value = Id;

                    await using var readerCheck =
                        await commandCheck.ExecuteReaderAsync();

                    if (!await readerCheck.ReadAsync())
                    {
                        return NotFound("Die Liste wurde nicht gefunden.");
                    }

                    string besitzer = readerCheck.GetString(
                        readerCheck.GetOrdinal("Besitzer"));

                    if (!string.Equals(
                        besitzer,
                        benutzer,
                        StringComparison.OrdinalIgnoreCase))
                    {
                        return Forbid();
                    }
                    }

                try
                {
                    //Listen-Eintrag aktualisieren
                    //Schema und Tabelle werden nicht geändert, nur der Name. 
                    const string listUpdateSql = """
                        UPDATE dbo.UIListenHelper_Main Set Liste = @Liste, Sichtbarkeit = @Sichtbarkeit 
                        WHERE ID = @Id
                        """;

                    await using (var listUpdatecommand = new SqlCommand(listUpdateSql, connection, transaction))
                    {
                        listUpdatecommand.Parameters.AddWithValue("@Id", Id);
                        listUpdatecommand.Parameters.AddWithValue("@Liste", request.Liste.Trim());
                        listUpdatecommand.Parameters.AddWithValue("@Sichtbarkeit", request.Sichtbarkeit.Trim());

                        await listUpdatecommand.ExecuteNonQueryAsync();
                    }

                    //vorhandene Spalten löschen, danach zum neu anlegen
                    const string columnDeleteSql = """
                    Delete dbo.UIListenHelper_Detail WHERE ListenID = @Id
                    """;

                    await using (var columnDeletecommand = new SqlCommand(columnDeleteSql, connection, transaction))
                    {
                        columnDeletecommand.Parameters.AddWithValue("@Id", Id);

                        await columnDeletecommand.ExecuteNonQueryAsync();
                    }


                    int columnId = 1; //SpaltenID fängt für jede ListenId immer bei 1 an

                    // Alle Spalten anlegen.
                    const string columnSql = """
                    INSERT INTO dbo.UIListenHelper_Detail
                        (
                            ID,
                            ListenID,
                            Spalte,
                            Titel,
                            Datentyp,
                            Spaltennummer,
                            Orientierung,
                            Breite
                        )
                    VALUES
                        (
                            @Id,
                            @ListenID,
                            @Spalte,
                            @Titel,
                            @Datentyp,
                            @Spaltennummer,
                            @Orientierung,
                            @Breite
                        );
                    """;

                    foreach (var spalte in request.Spalten)
                    {
                        await using var command = new SqlCommand(
                            columnSql, connection, transaction);

                        command.Parameters.AddWithValue("@Id", columnId);
                        command.Parameters.AddWithValue("@ListenID", Id);
                        command.Parameters.AddWithValue("@Spalte", spalte.Spalte);
                        command.Parameters.AddWithValue("@Titel", spalte.Titel);
                        command.Parameters.AddWithValue("@Datentyp", spalte.Datentyp);
                        command.Parameters.AddWithValue("@Spaltennummer", spalte.Spaltennummer);
                        command.Parameters.AddWithValue("@Orientierung", spalte.Orientierung);
                        command.Parameters.AddWithValue("@Breite", spalte.Breite);

                        await command.ExecuteNonQueryAsync();
                        columnId++;
                    }

                    // Erst bestätigen, wenn sämtliche Inserts erfolgreich waren.
                    await transaction.CommitAsync();

                    return Ok(new
                    {
                        Id,
                        spalten = request.Spalten.Count
                    });
                }
                catch
                {
                    await transaction.RollbackAsync();
                    return StatusCode(StatusCodes.Status500InternalServerError,
                        new
                        {
                            message = "Die Liste konnte nicht geändert werden."
                        });
                }
            }
            catch (Exception ex)
            {
                return BadRequest("Die Liste komnnte nicht geändert werden");
            }
            
        }

        public class CreateTableRequest
        {
            public string Liste { get; set; } = "";
            public string Schema { get; set; } = "";
            public string Tabelle { get; set; } = "";
            public string Besitzer { get; set; } = "";
            public string Sichtbarkeit { get; set; } = "private";
            public List<CreateTableFieldsRequest> Spalten { get; set; } = new List<CreateTableFieldsRequest>();
        }

        public class CreateTableFieldsRequest
        {
            public int ListenID { get; set; }
            public string Spalte { get; set; } = "";
            public string Titel { get; set; } = "";
            public string Datentyp { get; set; } = "";
            public int Spaltennummer { get; set; }
            public string Orientierung { get; set; } = "";
            public int Breite { get; set; }
        }
    }
}
