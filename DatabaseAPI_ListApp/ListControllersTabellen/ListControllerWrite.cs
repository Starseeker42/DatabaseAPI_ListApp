using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using System.Collections.Generic;
using System.Data;
using System.Text.Json;

// For more information on enabling Web API for empty projects, visit https://go.microsoft.com/fwlink/?LinkID=397860

namespace DatabaseAPI_ListApp.ListControllersTabellen.ListControllerWrite
{
    [Route("api/tables")]
    [ApiController]
    public class AuthControllerWrite : ControllerBase
    {
        private readonly IConfiguration _configuration;

        public AuthControllerWrite(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        [HttpPost("WriteList")]
        public async Task<IActionResult> WriteList([FromBody] CreateTableRequest request)
        {
            try
            {
                string? benutzer = User.Identity?.Name;

                if (string.IsNullOrWhiteSpace(benutzer))
                {
                    return Unauthorized();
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


                //Schreibt die Liste und deren Tabelle in die Hilfstabelle UIListenHelper_Main
                var connectionString = _configuration.GetConnectionString("SqlServer");

                await using var connection = new SqlConnection(connectionString);

                await connection.OpenAsync();
                await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();

                try
                {
                    const string listIdSql = """
                    SELECT ISNULL(MAX(ID), 0)
                    FROM dbo.UIListenHelper_Main WITH (UPDLOCK, HOLDLOCK);
                    """;

                    int id;

                    await using (var command = new SqlCommand(listIdSql, connection, transaction))
                    {
                        id = checked(Convert.ToInt32(await command.ExecuteScalarAsync()) + 1);
                    }

                    //Listen-Eintrag anlegen
                    const string listSql = """
                    INSERT INTO dbo.UIListenHelper_Main (ID, Liste, [Schema], Tabelle, Besitzer, Sichtbarkeit)
                    VALUES (@Id, @Liste, @Schema, @Tabelle, @Besitzer, @Sichtbarkeit);
                    """;

                    await using (var command = new SqlCommand(listSql, connection, transaction))
                    {
                        command.Parameters.AddWithValue("@Id", id);
                        command.Parameters.AddWithValue("@Liste", request.Liste.Trim());
                        command.Parameters.AddWithValue("@Schema", request.Schema.Trim());
                        command.Parameters.AddWithValue("@Tabelle", request.Tabelle.Trim());
                        command.Parameters.AddWithValue("@Besitzer", User.Identity!.Name);
                        command.Parameters.AddWithValue("@Sichtbarkeit", request.Sichtbarkeit.Trim());

                        await command.ExecuteNonQueryAsync();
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
                        command.Parameters.AddWithValue("@ListenID", id);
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
                        id,
                        spalten = request.Spalten.Count
                    });
                }
                catch
                {
                    await transaction.RollbackAsync();
                    return StatusCode(StatusCodes.Status500InternalServerError,
                       new
                       {
                           message = "Die Liste konnte nicht erstellt werden."
                       });
                }
            }
            catch (Exception)
            {
                return BadRequest("Die Liste komnnte nicht angelegt werden");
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
