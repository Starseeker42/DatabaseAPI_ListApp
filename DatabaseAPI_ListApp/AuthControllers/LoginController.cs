using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using System.Data;
using System.Data.Common;
using System.Transactions;
using DatabaseAPI_ListApp.Security;

namespace DatabaseAPI_ListApp.AuthControllers
{
    [Route("api/tables")]
    [ApiController]
    public class LoginController : ControllerBase
    {
        private readonly IConfiguration _configuration;
        private readonly IPasswordHasher<IdentityUser> _passwordHasher;
        private readonly TokenService _tokenService;

        public LoginController(
            IConfiguration configuration,
            IPasswordHasher<IdentityUser> passwordHasher,
            TokenService tokenService)
        {
            _configuration = configuration;
            _passwordHasher = passwordHasher;
            _tokenService = tokenService;
        }


        [AllowAnonymous]
        [HttpPost("Login")]
        public async Task<IActionResult> Login([FromBody] LoginRequest request)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(request.Benutzer) || string.IsNullOrWhiteSpace(request.Kennwort))
                { 
                    return Unauthorized(new
                    {
                        message = "Benutzername oder Kennwort fehlen."
                    });
                }

                string userName = request.Benutzer.Trim();

                if (userName.Contains('/'))
                {
                    return BadRequest("Der Benutzer darf kein '/' enthalten.");
                }

                string normalizedUserName = userName.Normalize().ToUpperInvariant();

                var user = new IdentityUser
                {
                    UserName = userName,
                    NormalizedUserName = normalizedUserName
                };

                //string passwordHash = _passwordHasher.HashPassword(user, request.Kennwort);

                string connectionString = _configuration.GetConnectionString("SqlServer") ?? throw new InvalidOperationException("Die Verbindung SqlServer ist nicht konfiguriert.");

                await using var connection = new SqlConnection(connectionString);

                await connection.OpenAsync();


                const string sql = """
                    SELECT UserId,UserName,NormalizedUserName,PasswordHash
                    FROM dbo.UIListenHelper_Auth 
                    WHERE NormalizedUserName = @NormalizedUserName
                    """;
                await using var command = new SqlCommand(sql, connection);
                command.Parameters.Add("@NormalizedUserName", SqlDbType.VarChar, 256).Value = normalizedUserName;

                await using var reader = await command.ExecuteReaderAsync();

                // Zum ersten Datensatz wechseln
                if (!await reader.ReadAsync())
                {
                    return Unauthorized(new
                    {
                        message = "Benutzername oder Kennwort falsch."
                    });
                }

                int userId = reader.GetInt32(reader.GetOrdinal("UserId"));

                string storedUserName = reader.GetString(reader.GetOrdinal("UserName"));

                // Jetzt können die Werte ausgelesen werden
                string storedPasswordHash = reader.GetString(reader.GetOrdinal("PasswordHash"));

                user.UserName = storedUserName;

                var result = _passwordHasher.VerifyHashedPassword(
                    user,
                    storedPasswordHash,
                    request.Kennwort
                );

                if (result == PasswordVerificationResult.Failed)
                {
                    return Unauthorized(new
                    {
                        message = "Benutzername oder Kennwort falsch."
                    });
                }

                var issuedToken = _tokenService.Create(userId, storedUserName);

                return Ok(new
                {
                    benutzer = storedUserName,
                    token = issuedToken.Token,
                    expiresAtUtc = issuedToken.ExpiresAtUtc
                });
            }
            catch (Exception)
            {
                return Unauthorized(new
                {
                    message = "Die anmeldung ist fehlgeschlagen."
                });
            }
            
        }

        public class LoginRequest
        {
            public string Benutzer { get; set; } = "";
            public string Kennwort { get; set; } = "";
        }
    }
}
