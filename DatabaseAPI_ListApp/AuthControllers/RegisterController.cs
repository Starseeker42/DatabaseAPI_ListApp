using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using System.Data;

[Route("api/tables")]
[ApiController]
public class RegisterController : ControllerBase
{
    private readonly IConfiguration _configuration;
    private readonly IPasswordHasher<IdentityUser> _passwordHasher;

    public RegisterController(
    IConfiguration configuration,
    IPasswordHasher<IdentityUser> passwordHasher)
    {
        _configuration = configuration;
        _passwordHasher = passwordHasher;
    }

    [AllowAnonymous]
    [HttpPost("Register")]
    public async Task<IActionResult> Register([FromBody] RegisterRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Benutzer) || string.IsNullOrWhiteSpace(request.Kennwort))
        {
            return BadRequest("Benutzername oder Kennwort fehlen.");
        }

        string userName = request.Benutzer.Trim();

        if (userName.Length > 256)
        {
            return BadRequest("Der Benutzername darf maximal 256 Zeichen enthalten.");
        }

        if (userName.Contains('/'))
        {
            return BadRequest("Der Benutzer darf kein '/' enthalten.");
        }

        if (userName.Contains('\\'))
        {
            return BadRequest("Der Benutzer darf kein '\\' enthalten.");
        }

        //Diese Einschränkung ist streng genommen nur für die dateibasierte Variante nötig, ist aber der Einfachkeit halber für beide Varianten enthalten
        if (userName.Contains('_'))
        {
            return BadRequest("Der Benutzer darf kein '_' enthalten.");
        }

        // für Testzwecke nur 4 Zeichen Minimum eingestellt, im Live-betrieb müssen es mehr sein
        if (request.Kennwort.Length < 4)
        {
            return BadRequest("Das Kennwort muss mindestens 4 Zeichen enthalten.");
        }

        string normalizedUserName = userName.Normalize().ToUpperInvariant();

        var user = new IdentityUser
        {
            UserName = userName,
            NormalizedUserName = normalizedUserName
        };

        string passwordHash = _passwordHasher.HashPassword(
            user,
            request.Kennwort);

        string connectionString =
            _configuration.GetConnectionString("SqlServer")
            ?? throw new InvalidOperationException(
                "Die Verbindung SqlServer ist nicht konfiguriert.");

        await using var connection =
            new SqlConnection(connectionString);

        await connection.OpenAsync();

        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();

        const string sql = """
            DECLARE @NextUserId int;

            SELECT @NextUserId = ISNULL(MAX(UserId), 0) + 1
            FROM dbo.UIListenHelper_Auth WITH (UPDLOCK, HOLDLOCK);

            INSERT INTO dbo.UIListenHelper_Auth
                (UserId, UserName, NormalizedUserName, PasswordHash)
            VALUES
                (@NextUserId, @UserName, @NormalizedUserName, @PasswordHash);

            SELECT @NextUserId;
            """;

        await using var command =  new SqlCommand(sql, connection, transaction);

        command.Parameters.Add("@UserName", SqlDbType.NVarChar, 256).Value = userName;

        command.Parameters.Add("@NormalizedUserName", SqlDbType.NVarChar, 256).Value = normalizedUserName;

        command.Parameters.Add("@PasswordHash", SqlDbType.NVarChar, -1).Value = passwordHash;

        try
        {
            int userId = Convert.ToInt32(
                await command.ExecuteScalarAsync()
            );

            await transaction.CommitAsync();

            return Ok(new
            {
                userId,
                message = "Benutzer wurde angelegt."
            });
        }
        catch (SqlException error) when (error.Number is 2601 or 2627)
        {
            await transaction.RollbackAsync();

            return Conflict(new
            {
                message = "Benutzername oder Benutzer-ID bereits vorhanden."
            });
        }
    }

    public class RegisterRequest
    {
        public string Benutzer { get; set; } = "";
        public string Kennwort { get; set; } = "";
    }
} 