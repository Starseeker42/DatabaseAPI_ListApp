using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Transactions;

// For more information on enabling Web API for empty projects, visit https://go.microsoft.com/fwlink/?LinkID=397860

namespace DatabaseAPI_ListApp.ListControllersTabellen.TablesControllerDelete
{
    [Route("api/tables")]
    [ApiController]
    public class ListControllerDelete : ControllerBase
    {
        private readonly IConfiguration _configuration;

        public ListControllerDelete(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        [HttpPost("{id}/DeleteList")]
        public async Task<IActionResult> DeleteList(int id)
        {
            try
            {
                string? benutzer = User.Identity?.Name;

                if (string.IsNullOrWhiteSpace(benutzer))
                {
                    return Unauthorized();
                }

                if (id == 0)
                {
                    return BadRequest("Es wurde keine Listen-ID übergeben");
                }

                var connectionString = _configuration.GetConnectionString("SqlServer");

                await using var connection = new SqlConnection(connectionString);

                await connection.OpenAsync();
                await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();

                try
                {
                    //Benutzerprüfung
                    const string sqlCheck = """
                        SELECT Besitzer
                        FROM dbo.UIListenHelper_Main WITH (UPDLOCK, HOLDLOCK)
                        WHERE ID = @Id;
                        """;

                    await using (var commandCheck = new SqlCommand(sqlCheck, connection, transaction))
                    {
                        commandCheck.Parameters.Add(
                            "@Id",
                            SqlDbType.Int
                        ).Value = id;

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

                    //Spalten löschen
                    const string columnDeleteSql = """
                    Delete dbo.UIListenHelper_Detail WHERE ListenID = @Id
                    """;

                    await using (var columnDeletecommand = new SqlCommand(columnDeleteSql, connection, transaction))
                    {
                        columnDeletecommand.Parameters.AddWithValue("@Id", id);

                        await columnDeletecommand.ExecuteNonQueryAsync();
                    }

                    //Liste löschen
                    const string listDeleteSql = """
                    Delete dbo.UIListenHelper_Main WHERE ID = @Id
                    """;

                    await using (var listDeletecommand = new SqlCommand(listDeleteSql, connection, transaction))
                    {
                        listDeletecommand.Parameters.AddWithValue("@Id", id);

                        await listDeletecommand.ExecuteNonQueryAsync();
                    }
                    await transaction.CommitAsync();

                    return Ok(1);
                }
                catch
                {
                    await transaction.RollbackAsync();
                    return BadRequest("Die Liste konnte nicht gelöscht werden.");
                }
            }
            catch (Exception)
            {
                return BadRequest("Die Liste konnte nicht gelöscht werden.");
            }
        }
    }
}
