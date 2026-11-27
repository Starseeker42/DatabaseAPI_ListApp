using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.Reflection.PortableExecutable;

// For more information on enabling Web API for empty projects, visit https://go.microsoft.com/fwlink/?LinkID=397860

namespace DatabaseAPI_ListApp.ListControllersJSON.ListController
{
    [Route("api/tables/json")]
    [ApiController]
    public class ListController_JSON : ControllerBase
    {
        private readonly IConfiguration _configuration;

        public ListController_JSON(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        [HttpGet("Lists")]
        public IActionResult GetLists()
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
                Measure("Start JSON");
                if (string.IsNullOrWhiteSpace(benutzer))
                {
                    return BadRequest("Es wurde kein Benutzer übergeben");
                }

                if (benutzer.Contains('/') || benutzer.Contains('\\'))
                {
                    return BadRequest("Der Benutzer darf kein '/' enthalten.");
                }

                //Holt Auflistung aller Listen aus dem Ordner C:\ListApp\Config
                //Dateien haben haben folgende Benennung: Besitzer_Sichtbarkeit_Dateiname.json
                string ordner = @"C:\ListApp\Config";

                var listen = new List<object>();

                foreach (string dateipfad in Directory.GetFiles(ordner, "*.json"))
                {
                    string[] dateinameSplit = Path.GetFileNameWithoutExtension(dateipfad).Split(new[] { '_' }, 3);

                    //Format prüfen, wenn ungültig dann mit nächster Datei weitermachen
                    if (dateinameSplit.Length != 3 || dateinameSplit.Any(string.IsNullOrWhiteSpace) || dateinameSplit[0] is not ("public" or "private"))
                    {
                        continue;
                    }

                    string listenNameGanz = Path.GetFileNameWithoutExtension(dateipfad); //statt ID
                    string sichtbarkeit = dateinameSplit[0];
                    string besitzer = dateinameSplit[1];
                    string liste = dateinameSplit[2];

                    if (besitzer.Equals(benutzer, StringComparison.OrdinalIgnoreCase) || sichtbarkeit.Equals("public", StringComparison.OrdinalIgnoreCase))
                    {
                        listen.Add(new
                        {
                            listenNameGanz = listenNameGanz,
                            liste = liste,
                            besitzer = besitzer,
                            sichtbarkeit = sichtbarkeit
                        });
                    }
                }

                var returnvalue = Ok(listen);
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

