using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using CampusBooking.Infrastructure;
using CampusBooking.Infrastructure.DTOs;
using CampusBooking.Infrastructure.Entities;
using CampusBooking.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace CampusBooking.Tests;

[Collection(IntegrationTestCollection.Name)]
public sealed class AdminEndpointsTests
{
    private readonly CampusBookingApiFactory _factory;

    public AdminEndpointsTests(CampusBookingApiFactory factory)
    {
        _factory = factory;
    }

    private static string GenerateJwtToken(int userId, string email, string role)
    {
        const string jwtKey = "CampusSportsBookingSuperSecretKey12345!";
        const string issuer = "CampusBooking";
        const string audience = "CampusBookingClient";

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
            new Claim(ClaimTypes.Email, email),
            new Claim(ClaimTypes.Role, role)
        };

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private async Task<(Utilizator Admin, Utilizator Student, ComplexeSportive Complex, Teren Teren)> SeedTestEntitiesAsync()
    {
        await _factory.ResetDatabaseAsync(seed: false);

        using var scope = _factory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var unique = Guid.NewGuid().ToString("N")[..8];

        var admin = new Utilizator
        {
            Nume = "Admin",
            Prenume = "Test",
            Email = $"admin.{unique}@campusbooking.ro",
            ParolaHash = "hash",
            Rol = RolUtilizator.ADMIN,
            DataInregistrare = DateTime.UtcNow
        };

        var student = new Utilizator
        {
            Nume = "Student",
            Prenume = "Test",
            Email = $"student.{unique}@student.usv.ro",
            ParolaHash = "hash",
            Rol = RolUtilizator.STUDENT,
            DataInregistrare = DateTime.UtcNow
        };

        var complex = new ComplexeSportive
        {
            Nume = $"Complex Test {unique}",
            Adresa = "Str. Universității nr. 13",
            OraDeschidere = new TimeSpan(8, 0, 0),
            OraInchidere = new TimeSpan(22, 0, 0)
        };

        db.Utilizatori.AddRange(admin, student);
        db.ComplexeSportive.Add(complex);
        await db.SaveChangesAsync();

        var teren = new Teren
        {
            ComplexId = complex.Id,
            Nume = $"Teren Fotbal {unique}",
            TipSport = "Fotbal",
            EsteAcoperit = false,
            TarifOrarStandard = 100m,
            DurataMinimaOre = 1
        };

        db.Terenuri.Add(teren);
        await db.SaveChangesAsync();

        return (admin, student, complex, teren);
    }

    [Fact]
    public async Task AdminEndpoints_EnforceRoleAuthorization_401_403_200_201()
    {
        var (admin, student, complex, _) = await SeedTestEntitiesAsync();
        using var client = _factory.CreateClient();

        // 1. Neautentificat -> 401 Unauthorized
        var unauthResponse = await client.GetAsync("/api/admin/rezervari");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthResponse.StatusCode);

        // 2. Autentificat ca STUDENT -> 403 Forbidden
        var studentToken = GenerateJwtToken(student.Id, student.Email, RolUtilizator.STUDENT.ToString());
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);

        var forbiddenGet = await client.GetAsync("/api/admin/rezervari");
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenGet.StatusCode);

        var forbiddenPost = await client.PostAsJsonAsync("/api/admin/echipamente", new CreateEchipamentRequest
        {
            ComplexId = complex.Id,
            Denumire = "Minge Test",
            TipSport = "Fotbal",
            StocTotal = 5,
            TarifInchirierePerOra = 10m
        });
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenPost.StatusCode);

        // 3. Autentificat ca ADMIN -> 200 OK & 201 Created
        var adminToken = GenerateJwtToken(admin.Id, admin.Email, RolUtilizator.ADMIN.ToString());
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var okGet = await client.GetAsync("/api/admin/rezervari");
        Assert.Equal(HttpStatusCode.OK, okGet.StatusCode);

        var createdPost = await client.PostAsJsonAsync("/api/admin/echipamente", new CreateEchipamentRequest
        {
            ComplexId = complex.Id,
            Denumire = "Rachetă Tenis Pro",
            TipSport = "Tenis",
            StocTotal = 8,
            TarifInchirierePerOra = 15m
        });
        Assert.Equal(HttpStatusCode.Created, createdPost.StatusCode);
    }

    [Fact]
    public async Task CreateBlocaj_MarksAvailabilityOccupied_And_Returns409OnTemporaryReservation()
    {
        var (admin, student, _, teren) = await SeedTestEntitiesAsync();
        using var client = _factory.CreateClient();

        var adminToken = GenerateJwtToken(admin.Id, admin.Email, RolUtilizator.ADMIN.ToString());
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var targetDate = DateTime.UtcNow.Date.AddDays(3);
        var slotStart = targetDate.AddHours(10);
        var slotEnd = targetDate.AddHours(12);

        // 1. Admin blochează intervalul 10:00 - 12:00
        var blocajResp = await client.PostAsJsonAsync(
            $"/api/admin/terenuri/{teren.Id}/blocaj",
            new CreateBlocajRequest
            {
                DataStart = slotStart,
                DataEnd = slotEnd,
                Motiv = "Mentenanță suprafață",
                ForceCancelExisting = false
            });
        Assert.Equal(HttpStatusCode.Created, blocajResp.StatusCode);

        // 2. GET /api/rezervari/availability marchează intervalul indisponibil
        var dateQuery = targetDate.ToString("yyyy-MM-dd");
        var availabilityResp = await client.GetAsync(
            $"/api/rezervari/availability?date={dateQuery}&terenId={teren.Id}");
        Assert.Equal(HttpStatusCode.OK, availabilityResp.StatusCode);

        var occupiedSlots = await availabilityResp.Content.ReadFromJsonAsync<List<OccupiedSlotDto>>();
        Assert.NotNull(occupiedSlots);
        Assert.Contains(occupiedSlots, s =>
            s.TerenId == teren.Id &&
            s.DataStart == slotStart &&
            s.DataEnd == slotEnd &&
            s.Stare == "INDISPONIBIL");

        // 3. POST /api/rezervari/temporary pe același interval returnează 409 Conflict
        var tempResResp = await client.PostAsJsonAsync(
            "/api/rezervari/temporary",
            new TemporaryReservationRequest
            {
                UtilizatorId = student.Id,
                TerenId = teren.Id,
                DataStart = slotStart,
                DataEnd = slotEnd
            });
        Assert.Equal(HttpStatusCode.Conflict, tempResResp.StatusCode);
    }

    [Fact]
    public async Task AdminCancelRezervare_RestoresAbonamentSedinteRamase_And_EquipmentStock()
    {
        var (admin, student, complex, teren) = await SeedTestEntitiesAsync();

        int rezervareId;
        int abonamentId;
        int echipamentId;

        using (var scope = _factory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var abonament = new Abonament
            {
                UtilizatorId = student.Id,
                Tip = TipAbonament.GENERAL_ACCESS,
                DataStart = DateTime.UtcNow.AddDays(-5),
                DataExpirare = DateTime.UtcNow.AddDays(25),
                SedinteRamase = 4,
                Activ = true
            };

            var echipament = new Echipament
            {
                ComplexId = complex.Id,
                Denumire = "Minge Oficială",
                TipSport = "Fotbal",
                StocTotal = 9,
                TarifInchirierePerOra = 10m
            };

            db.Abonamente.Add(abonament);
            db.Echipamente.Add(echipament);
            await db.SaveChangesAsync();

            var rezervare = new Rezervare
            {
                UtilizatorId = student.Id,
                TerenId = teren.Id,
                CodRezervare = $"REZ-{Guid.NewGuid():N}"[..12].ToUpperInvariant(),
                DataStart = DateTime.UtcNow.Date.AddDays(2).AddHours(14),
                DataEnd = DateTime.UtcNow.Date.AddDays(2).AddHours(15),
                PretTotal = 10m,
                DiscountAplicat = 40m,
                Stare = StareRezervare.CONFIRMATA
            };

            db.Rezervari.Add(rezervare);
            await db.SaveChangesAsync();

            db.RezervareEchipamente.Add(new RezervareEchipament
            {
                RezervareId = rezervare.Id,
                EchipamentId = echipament.Id,
                Cantitate = 2,
                SubtotalPret = 10m
            });

            db.Plati.Add(new Plata
            {
                UtilizatorId = student.Id,
                RezervareId = rezervare.Id,
                AbonamentId = abonament.Id,
                StripeSessionId = $"sub_{Guid.NewGuid():N}",
                Suma = 0m,
                DataPlata = DateTime.UtcNow,
                Stare = "PLATITA",
                MetodaPlata = "ABONAMENT"
            });

            await db.SaveChangesAsync();

            rezervareId = rezervare.Id;
            abonamentId = abonament.Id;
            echipamentId = echipament.Id;
        }

        using var client = _factory.CreateClient();
        var adminToken = GenerateJwtToken(admin.Id, admin.Email, RolUtilizator.ADMIN.ToString());
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var cancelResp = await client.PutAsync($"/api/admin/rezervari/{rezervareId}/cancel", null);
        Assert.Equal(HttpStatusCode.OK, cancelResp.StatusCode);

        using var verifyScope = _factory.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();

        var updatedRezervare = await verifyDb.Rezervari
            .AsNoTracking()
            .FirstAsync(r => r.Id == rezervareId);
        var updatedAbonament = await verifyDb.Abonamente
            .AsNoTracking()
            .FirstAsync(a => a.Id == abonamentId);
        var updatedEchipament = await verifyDb.Echipamente
            .AsNoTracking()
            .FirstAsync(e => e.Id == echipamentId);

        Assert.Equal(StareRezervare.ANULATA, updatedRezervare.Stare);
        Assert.Equal(5, updatedAbonament.SedinteRamase);
        Assert.Equal(11, updatedEchipament.StocTotal);
    }
}
