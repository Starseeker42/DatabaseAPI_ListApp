using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Text.Json;
using System.Transactions;

// For more information on enabling Web API for empty projects, visit https://go.microsoft.com/fwlink/?LinkID=397860

namespace DatabaseAPI_ListApp.ListControllersJSON.TablesControllerDelete
{
    [Route("api/tables/json")]
    [ApiController]
    public class ListControllerDelete : ControllerBase
    {
        private readonly IConfiguration _configuration;

        public ListControllerDelete(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        [HttpPost("{filename}/DeleteList")]
        public async Task<IActionResult> DeleteList(string filename)
        {
            try
            {
                string? benutzer = User.Identity?.Name;

                if (string.IsNullOrWhiteSpace(benutzer))
                {
                    return Unauthorized();
                }

                if (string.IsNullOrWhiteSpace(filename))
                {
                    return BadRequest("Es wurde keine Listenname übergeben");
                }

                if (filename.Contains('/') || filename.Contains('\\'))
                {
                    return BadRequest("Der Listenname enthält und nicht erlaubtes Zaichen.");
                }


                string ordner = @"C:\ListApp\Config";
                string dateipfad = Path.Combine(ordner, $"{filename}.json");

                //Benutzerprüfung
                string json = await System.IO.File.ReadAllTextAsync(dateipfad);

                var optionen = new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                };
                List? list = JsonSerializer.Deserialize<List>(json, optionen);
                if (list == null)
                {
                    return BadRequest("Die Listendefinition ist ungültig.");
                }
                bool istBesitzer = string.Equals(
                    list.Besitzer,
                    User.Identity!.Name,
                    StringComparison.OrdinalIgnoreCase
                );

                if (!istBesitzer)
                {
                    return Forbid();
                }


                Directory.CreateDirectory(ordner);
                try
                {
                    System.IO.File.Delete(dateipfad);

                    return Ok(new
                    {
                        message = "Die Liste wurde erfolgreich gelöscht.",
                    });
                }
                catch
                {
                    return StatusCode(StatusCodes.Status500InternalServerError,
                       new
                       {
                           message = "Die Liste konnte nicht gelöscht werden."
                       });
                }
            }
            catch (Exception)
            {
                return BadRequest("Die Liste konnte nicht gelöscht werden.");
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
}
