using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseWindowsService();

//Kennwort für API-User holen
//Verschlüsseltes Kennwort des API-User aus der abgelegter Datei lesen, Datei über Powershell erstellt und befüllt
string encryptedPassword = File.ReadAllText(@"C:\ListApp\Secrets\sql-password.txt").Trim();
byte[] encryptedBytes = Convert.FromHexString(encryptedPassword);
// Entschlüsseln unter dem aktuellen Windows-Benutzer
byte[] passwordBytes = ProtectedData.Unprotect(
    encryptedBytes,
    optionalEntropy: null,
    scope: DataProtectionScope.CurrentUser
);

try
{
    var sqlBuilder = new SqlConnectionStringBuilder(
        builder.Configuration.GetConnectionString("SqlServer") 
        ?? throw new InvalidOperationException("ConnectionString SqlServer fehlt.")
    );

    sqlBuilder.Password = Encoding.Unicode.GetString(passwordBytes);

    builder.Configuration["ConnectionStrings:SqlServer"] = sqlBuilder.ConnectionString;
}
finally
{
    CryptographicOperations.ZeroMemory(passwordBytes);
}

builder.Services.AddScoped<
    IPasswordHasher<IdentityUser>,
    PasswordHasher<IdentityUser>>();

// Controller aktivieren
builder.Services.AddControllers();



// DPAPI-geschützten Signaturschlüssel laden
string encryptedJwtKey = File.ReadAllText(
    @"C:\ListApp\Secrets\jwt-key.txt"
).Trim();

byte[] encryptedJwtBytes =
    Convert.FromBase64String(encryptedJwtKey);

byte[] decryptedJwtBytes = ProtectedData.Unprotect(
    encryptedJwtBytes,
    optionalEntropy: null,
    scope: DataProtectionScope.CurrentUser
);

try
{
    builder.Configuration["Jwt:Key"] =
        Convert.ToBase64String(decryptedJwtBytes);
}
finally
{
    CryptographicOperations.ZeroMemory(decryptedJwtBytes);
}

// JWT-Authentifizierung konfigurieren
string jwtIssuer = builder.Configuration["Jwt:Issuer"] ?? throw new InvalidOperationException("Jwt:Issuer fehlt.");

string jwtAudience = builder.Configuration["Jwt:Audience"] ?? throw new InvalidOperationException("Jwt:Audience fehlt.");

string jwtKey = builder.Configuration["Jwt:Key"] ?? throw new InvalidOperationException("Jwt:Key fehlt.");

byte[] signingKeyBytes = Convert.FromBase64String(jwtKey);

if (signingKeyBytes.Length < 32)
{
    throw new InvalidOperationException("Der JWT-Schlüssel muss mindestens 32 Bytes enthalten.");
}

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;

        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtIssuer,

            ValidateAudience = true,
            ValidAudience = jwtAudience,

            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(signingKeyBytes),

            ValidateLifetime = true,
            RequireExpirationTime = true,
            ClockSkew = TimeSpan.FromSeconds(30),

            NameClaimType = "name",
            ValidAlgorithms = new[]
            {
                SecurityAlgorithms.HmacSha256
            }
        };
    });

builder.Services.AddAuthorization(options =>
{
    // Alle Endpunkte benötigen standardmäßig eine Anmeldung.
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
});

builder.Services.AddSingleton<
    DatabaseAPI_ListApp.Security.TokenService>();

var app = builder.Build();

app.UseAuthentication();
app.UseAuthorization();

// Controller-Routen aktivieren
app.MapControllers();

app.Run();
