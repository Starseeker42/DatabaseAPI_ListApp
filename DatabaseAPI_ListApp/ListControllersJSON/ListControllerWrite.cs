using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using System.Collections.Generic;
using System.Data;
using System.Text.Json;

// For more information on enabling Web API for empty projects, visit https://go.microsoft.com/fwlink/?LinkID=397860

namespace DatabaseAPI_ListApp.ListControllersJSON.ListControllerWrite
{
    [Route("api/tables/json")]
    [ApiController]
    public class ListControllerWrite : ControllerBase
    {
        private readonly IConfiguration _configuration;

        public ListControllerWrite(IConfiguration configuration)
        {
            _configuration = configuration;
        }


        //2 Aufrufe: mit FileName für ändern, ohne für neu anlegen
        //Config-Version
        [HttpPost("WriteList")]
        [HttpPost("{filename}/WriteList")]
        public async Task<IActionResult> WriteList([FromBody] List request, [FromRoute] string? filename = null)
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
                    if (request.Liste.Contains('/') || request.Liste.Contains('\\'))
                    {
                        return BadRequest("Der Listenname enthält ein nicht erlaubtes Zeichen.");
                    }
                }
                else
                {
                    if (filename.Contains('/'))
                    {
                        return BadRequest("Der Listenname enthält ein nicht erlaubtes Zeichen.");
                    }
                }
                if (request.Liste.Contains('/') || request.Liste.Contains('\\'))
                {
                    return BadRequest("Der Listenname enthält ein nicht erlaubtes Zeichen.");
                }

                if (request.Sichtbarkeit is not ("public" or "private"))
                {
                    return BadRequest("Ungültige Sichtbarkeit.");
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

                try
                {
                    List List = new List();
                    List.Liste = request.Liste;
                    List.Schema = request.Schema;
                    List.Tabelle = request.Tabelle;
                    List.Besitzer = User.Identity!.Name!;
                    List.Sichtbarkeit = request.Sichtbarkeit;

                    foreach (var spalte in request.Spalten)
                    {
                        ListField column = new ListField();
                        column.Spalte = spalte.Spalte;
                        column.Titel = spalte.Titel;
                        column.Datentyp = spalte.Datentyp;
                        column.Spaltennummer = spalte.Spaltennummer;
                        column.Orientierung = spalte.Orientierung;
                        column.Breite = spalte.Breite;
                        List.Spalten.Add(column);
                    }

                    var optionen = new JsonSerializerOptions
                    {
                        WriteIndented = true // Lesbare Formatierung mit Einrückungen
                    };

                    string ordner = @"C:\ListApp\Config";

                    string json = JsonSerializer.Serialize(List, optionen);
                    
                    Directory.CreateDirectory(ordner);

                    string dateipfadNeu = Path.Combine(ordner, $"{List.Sichtbarkeit}_{benutzer}_{List.Liste}.json");

                    //Benutzerprüfung 
                    string? dateipfadOriginal = null;

                    // Nur beim Ändern gibt es eine bestehende Definition.
                    if (!string.IsNullOrWhiteSpace(filename))
                    {
                        dateipfadOriginal = Path.Combine(
                            ordner,
                            filename + ".json"
                        );

                        if (!System.IO.File.Exists(dateipfadOriginal))
                        {
                            return NotFound("Die Liste wurde nicht gefunden.");
                        }

                        string jsonCheck =
                            await System.IO.File.ReadAllTextAsync(dateipfadOriginal);

                        var optionenCheck = new JsonSerializerOptions
                        {
                            PropertyNameCaseInsensitive = true
                        };

                        List? original = JsonSerializer.Deserialize<List>(
                            jsonCheck,
                            optionenCheck
                        );

                        if (original == null)
                        {
                            return BadRequest(
                                "Die bestehende Listendefinition ist ungültig.");
                        }

                        bool istBesitzer = string.Equals(
                            original.Besitzer,
                            benutzer,
                            StringComparison.OrdinalIgnoreCase
                        );

                        if (!istBesitzer)
                        {
                            return Forbid();
                        }
                    }

                    bool gleicheDatei =
                        dateipfadOriginal != null &&
                        string.Equals(
                            Path.GetFullPath(dateipfadOriginal),
                            Path.GetFullPath(dateipfadNeu),
                            StringComparison.OrdinalIgnoreCase
                        );

                    try
                    {
                        await SaveDefinitionAsync(
                            dateipfadNeu,
                            dateipfadOriginal,
                            json
                        );
                    }
                    catch (IOException) when (
                        !gleicheDatei &&
                        System.IO.File.Exists(dateipfadNeu))
                    {
                        return Conflict(new
                        {
                            message = "Eine Liste mit diesem Dateinamen existiert bereits."
                        });
                    }

                    return Ok(new
                    {
                        message = "Die Liste wurde erfolgreich erstellt.",
                        fileName = Path.GetFileNameWithoutExtension(dateipfadNeu)
                    });
                }
                catch
                {
                    return StatusCode(StatusCodes.Status500InternalServerError,
                        new
                        {
                            message = "Die Liste konnte nicht erstellt werden."
                        });
                }
            }
            catch (Exception)
            {
                return BadRequest("Die Liste komnnte nicht gespeichert werden");
            }
            
        }

        private static async Task SaveDefinitionAsync(
            string dateipfadNeu,
            string? dateipfadOriginal,
            string json)
        {
            bool gleicheDatei =
                dateipfadOriginal != null &&
                string.Equals(
                    Path.GetFullPath(dateipfadOriginal),
                    Path.GetFullPath(dateipfadNeu),
                    StringComparison.OrdinalIgnoreCase
                );

            string ordner = Path.GetDirectoryName(dateipfadNeu)
                ?? throw new InvalidOperationException(
                    "Das Zielverzeichnis fehlt.");

            string tempDatei = Path.Combine(
                ordner,
                $".{Guid.NewGuid():N}.tmp"
            );

            try
            {
                // Erst vollständig in eine neue temporäre Datei schreiben.
                await using (var stream = new FileStream(
                    tempDatei,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None))
                await using (var writer = new StreamWriter(stream))
                {
                    await writer.WriteAsync(json);
                }

                // Überschreiben ausschließlich beim unveränderten Dateipfad.
                System.IO.File.Move(
                    tempDatei,
                    dateipfadNeu,
                    overwrite: gleicheDatei
                );

                // Bei Umbenennung das Original erst danach entfernen.
                if (dateipfadOriginal != null && !gleicheDatei)
                {
                    System.IO.File.Delete(dateipfadOriginal);
                }
            }
            finally
            {
                // Eventuell zurückgebliebene temporäre Datei entfernen.
                if (System.IO.File.Exists(tempDatei))
                {
                    System.IO.File.Delete(tempDatei);
                }
            }
        }

        public class List
        {
            public string Liste { get; set; } = "";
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
