using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using System.Collections.Generic;
using System.Data;
using System.Reflection.PortableExecutable;

// For more information on enabling Web API for empty projects, visit https://go.microsoft.com/fwlink/?LinkID=397860

namespace DatabaseAPI_ListApp.ListControllersTabellen.ListFieldsController
{
    [Route("api/tables")]
    [ApiController]
    public class ListFieldsController_JSON : ControllerBase
    {
        private readonly IConfiguration _configuration;

        public ListFieldsController_JSON(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        [HttpGet("{listID}/ListFields")]
        public async Task<IActionResult> GetListFields(int listID)
        {
            try
            {
                string? benutzer = User.Identity?.Name;

                if (string.IsNullOrWhiteSpace(benutzer))
                {
                    return Unauthorized();
                }

                if (listID == 0)
                {
                    return BadRequest("Es wurde keine ListenID übergeben");
                }

                //Holt Informationen zu Listenspalten aus der Tabelle UIListenHelper_Detail
                var connectionString = _configuration.GetConnectionString("SqlServer");

                await using var connection = new SqlConnection(connectionString);

                await connection.OpenAsync();

                //Tabelle holen
                string listTable;

                const string sql1 = """
                SELECT Liste, Tabelle, Besitzer, Sichtbarkeit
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

                    listTable = reader1.GetString("Tabelle");
                }
                else
                {
                    return NotFound($"Die übergebene ListenID wurde nicht gefunden.");
                }

                await reader1.DisposeAsync();

                //Felder holen
                var listFields = new List<object>();

                const string sql2 = """
                SELECT Id, ListenId, Spalte,Titel,Datentyp,
                Spaltennummer,Orientierung,Breite
                FROM UIListenHelper_Detail
                Where ListenID = @Id
                """;

                await using var command2 = new SqlCommand(sql2, connection);

                command2.Parameters.AddWithValue("@Id", listID);

                await using var reader2 = await command2.ExecuteReaderAsync();

                while (await reader2.ReadAsync())
                {
                    listFields.Add(new
                    {
                        id = reader2.GetInt32(0),
                        listenId = reader2.GetInt32(1),
                        spalte = reader2.GetString(2),
                        titel = reader2.GetString(3),
                        datentyp = reader2.GetString(4),
                        spaltennummer = reader2.GetInt32(5),
                        orientierung = reader2.GetString(6),
                        breite = reader2.GetInt32(7)
                    });
                }

                return Ok(listFields);
            }
            catch (Exception)
            {
                return BadRequest("Die Listeninformationen konnten nicht ermittelt werden");
            }
            
        }
    }
}
