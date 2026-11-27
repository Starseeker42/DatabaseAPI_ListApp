using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using System.Collections.Generic;
using System.Data;
using System.Reflection.PortableExecutable;
using System.Diagnostics;

// For more information on enabling Web API for empty projects, visit https://go.microsoft.com/fwlink/?LinkID=397860

namespace DatabaseAPI_ListApp.ListControllersTabellen.ListController
{
    [Route("api/tables/")]
    [ApiController]
    public class ListController : ControllerBase
    {
        private readonly IConfiguration _configuration;

        public ListController(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        [HttpGet("Lists")]
        public async Task<IActionResult> GetLists()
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
                    $"{step}: " +
                    $"{currentMs - previousMs} ms, Gesamt={currentMs} ms");

                previousMs = currentMs;
            }

            try
            {
                Measure("Start Table");
                if (string.IsNullOrWhiteSpace(benutzer))
                {
                    return BadRequest("Es wurde kein Benutzer übergeben");
                }

                //Holt Auflistung aller Listen aus der Tabelle UIListenHelper_Main
                var connectionString = _configuration.GetConnectionString("SqlServer");

                await using var connection = new SqlConnection(connectionString);

                await connection.OpenAsync();

                //Tabelle holen
                var lists = new List<object>();

                //Alle Listen die entweder Public sind oder zum angemeldetem Benutzer gehören
                const string sql1 = """
                SELECT Id, Liste, [Schema], Tabelle, Besitzer, Sichtbarkeit
                FROM UIListenHelper_Main
                WHERE Sichtbarkeit = 'public' OR Besitzer = @Besitzer
                """;

                await using var command1 = new SqlCommand(sql1, connection);
                command1.Parameters.AddWithValue("@Besitzer", benutzer);
                await using var reader1 = await command1.ExecuteReaderAsync();

                while (await reader1.ReadAsync())
                {
                    lists.Add(new
                    {
                        id = reader1.GetInt32(0),
                        liste = reader1.GetString(1),
                        schema = reader1.GetString(2),
                        tabelle = reader1.GetString(3),
                        besitzer = reader1.GetString(4),
                        sichtbarkeit = reader1.GetString(5)
                    });
                }

                var returnvalue = Ok(lists);
                Measure("Antwort erstellt");

                return returnvalue;
            }
            catch (Exception)
            {
                return BadRequest("Die Listen konnten nicht geladen werden");
            }
        }
    }
}
