using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Reflection.PortableExecutable;
using System.Text.Json;

// For more information on enabling Web API for empty projects, visit https://go.microsoft.com/fwlink/?LinkID=397860

namespace DatabaseAPI_ListApp.ListControllersJSON.ListFieldsController
{
    [Route("api/tables/json")]
    [ApiController]
    public class ListFieldsController_JSON : ControllerBase
    {
        private readonly IConfiguration _configuration;

        public ListFieldsController_JSON(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        [HttpGet("{filename}/ListFields")]
        public async Task<IActionResult> GetListFields(string filename)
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

                if(filename.Contains('/') || filename.Contains('\\'))
                {
                    return BadRequest("Der Listenname enthält und nicht erlaubtes Zaichen.");
                }

                string ordner = @"C:\ListApp\Config";
                string dateipfad = Path.Combine(ordner, $"{filename}.json");

                if (!System.IO.File.Exists(dateipfad))
                {
                    return NotFound("Die Datei wurde nicht gefunden.");
                }

                string json = await System.IO.File.ReadAllTextAsync(dateipfad);

                var optionen = new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                };

                // Gesamtes Objekt inklusive der enthaltenen Spalten laden
                List? list = JsonSerializer.Deserialize<List>(json, optionen);

                if (list == null)
                {
                    return BadRequest("Die JSON-Datei enthält keine Konfiguration.");
                }

                //Benutzerprüfung
                bool istBesitzer = string.Equals(
                    list.Besitzer,
                    User.Identity!.Name,
                    StringComparison.OrdinalIgnoreCase
                );

                bool istOeffentlich = string.Equals(
                    list.Sichtbarkeit,
                    "public",
                    StringComparison.OrdinalIgnoreCase
                );

                if (!istBesitzer && !istOeffentlich)
                {
                    return Forbid();
                }

                // Nur die Spalten für diesen Endpunkt zurückgeben
                return Ok(list);
            }
            catch (Exception)
            {
                return BadRequest("Die Listeninformationen konnten nicht ermittelt werden");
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
