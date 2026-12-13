using System.Net;
using System.Net.Http.Json;
using CampusBooking.Infrastructure;
using CampusBooking.Infrastructure.DTOs;
using CampusBooking.Infrastructure.Entities;
using CampusBooking.Infrastructure.Services;
using CampusBooking.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace CampusBooking.Tests;

/// <summary>
/// xUnit tests ported from Ciornei Alexandra's equipment compatibility and filtering checks,
/// verified directly against <see cref="IRezervareService"/> and the real MySQL schema.
/// </summary>
[Collection(IntegrationTestCollection.Name)]
public sealed class EquipmentCompatibilityTests
{
    private readonly CampusBookingApiFactory _factory;

    public EquipmentCompatibilityTests(CampusBookingApiFactory factory)
    {
        _factory = factory;
    }

    private async Task<(Utilizator User, ComplexeSportive Complex1, ComplexeSportive Complex2, Teren TerenFotbalC1,
        Echipament RacheteTenis, Echipament MingiFotbal, Echipament VesteFotbal, Echipament GeneralEquip, Echipament OtherComplexFotbal)>
        SeedCompatibilityDataAsync()
    {
        await _factory.ResetDatabaseAsync(seed: false);

        using var scope = _factory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var user = new Utilizator
        {
            Nume = "Popescu",
            Prenume = "Alex",
            Email = $"equip.{Guid.NewGuid():N}@student.usv.ro",
            ParolaHash = "hash",
            Rol = RolUtilizator.STUDENT,
            DataInregistrare = DateTime.UtcNow
        };

        var complex1 = new ComplexeSportive
        {
            Nume = "Complex 1",
            Adresa = "Str. Universității 13",
            OraDeschidere = TimeSpan.FromHours(8),
            OraInchidere = TimeSpan.FromHours(22)
        };

        var complex2 = new ComplexeSportive
        {
            Nume = "Complex 2",
            Adresa = "Str. Arena 1",
            OraDeschidere = TimeSpan.FromHours(8),
            OraInchidere = TimeSpan.FromHours(22)
        };

        db.Utilizatori.Add(user);
        db.ComplexeSportive.AddRange(complex1, complex2);
        await db.SaveChangesAsync();

        var terenFotbalC1 = new Teren
        {
            ComplexId = complex1.Id,
            Nume = "Teren Fotbal C1",
            TipSport = "Fotbal",
            EsteAcoperit = false,
            TarifOrarStandard = 60m,
            DurataMinimaOre = 1
        };

        db.Terenuri.Add(terenFotbalC1);
        await db.SaveChangesAsync();

        var racheteTenis = new Echipament { ComplexId = complex1.Id, Denumire = "Rachete Tenis", TipSport = "Tenis", StocTotal = 10, TarifInchirierePerOra = 5m };
        var mingiFotbal = new Echipament { ComplexId = complex1.Id, Denumire = "Minge Fotbal", TipSport = "Fotbal", StocTotal = 20, TarifInchirierePerOra = 3m };
        var vesteFotbal = new Echipament { ComplexId = complex1.Id, Denumire = "Veste Echipă", TipSport = "fotbal", StocTotal = 30, TarifInchirierePerOra = 2m };
        var generalEquip = new Echipament { ComplexId = complex1.Id, Denumire = "Conuri Antrenament", TipSport = "GENERAL", StocTotal = 15, TarifInchirierePerOra = 1m };
        var otherComplexFotbal = new Echipament { ComplexId = complex2.Id, Denumire = "Minge Fotbal C2", TipSport = "Fotbal", StocTotal = 10, TarifInchirierePerOra = 3m };

        db.Echipamente.AddRange(racheteTenis, mingiFotbal, vesteFotbal, generalEquip, otherComplexFotbal);
        await db.SaveChangesAsync();

        return (user, complex1, complex2, terenFotbalC1, racheteTenis, mingiFotbal, vesteFotbal, generalEquip, otherComplexFotbal);
    }

    private async Task<int> CreateTempBookingAsync(int userId, int terenId)
    {
        using var scope = _factory.CreateScope();
        var svc = scope.ServiceProvider.GetRequiredService<IRezervareService>();
        var start = DateTime.UtcNow.Date.AddDays(4).AddHours(10);
        var (ok, res, err) = await svc.ReserveTemporarilyAsync(new TemporaryReservationRequest
        {
            UtilizatorId = userId,
            TerenId = terenId,
            DataStart = start,
            DataEnd = start.AddHours(1)
        });
        Assert.True(ok, err);
        Assert.NotNull(res);
        return res!.Id;
    }

    [Fact]
    public async Task AddEchipament_TennisRacketOnFootballCourt_IsRejected()
    {
        var data = await SeedCompatibilityDataAsync();
        var rezervareId = await CreateTempBookingAsync(data.User.Id, data.TerenFotbalC1.Id);

        using var scope = _factory.CreateScope();
        var svc = scope.ServiceProvider.GetRequiredService<IRezervareService>();
        var (success, _, error) = await svc.AddEchipamentToRezervareAsync(
            rezervareId,
            data.User.Id,
            new RezervareEchipamentRequest { EchipamentId = data.RacheteTenis.Id, Cantitate = 2 });

        Assert.False(success);
        Assert.Equal("Acest echipament nu este compatibil cu terenul/sportul selectat.", error);
    }

    [Fact]
    public async Task AddEchipament_FootballVestsOnFootballCourt_CaseInsensitiveAndOver10_IsAccepted()
    {
        var data = await SeedCompatibilityDataAsync();
        var rezervareId = await CreateTempBookingAsync(data.User.Id, data.TerenFotbalC1.Id);

        using var scope = _factory.CreateScope();
        var svc = scope.ServiceProvider.GetRequiredService<IRezervareService>();
        var (success, equipment, error) = await svc.AddEchipamentToRezervareAsync(
            rezervareId,
            data.User.Id,
            new RezervareEchipamentRequest { EchipamentId = data.VesteFotbal.Id, Cantitate = 22 });

        Assert.True(success, error);
        Assert.NotNull(equipment);
        Assert.Equal(22, equipment!.Cantitate);
    }

    [Fact]
    public async Task AddEchipament_GeneralEquipmentOnAnyCourt_IsAccepted()
    {
        var data = await SeedCompatibilityDataAsync();
        var rezervareId = await CreateTempBookingAsync(data.User.Id, data.TerenFotbalC1.Id);

        using var scope = _factory.CreateScope();
        var svc = scope.ServiceProvider.GetRequiredService<IRezervareService>();
        var (success, equipment, error) = await svc.AddEchipamentToRezervareAsync(
            rezervareId,
            data.User.Id,
            new RezervareEchipamentRequest { EchipamentId = data.GeneralEquip.Id, Cantitate = 4 });

        Assert.True(success, error);
        Assert.NotNull(equipment);
    }

    [Fact]
    public async Task AddEchipament_DifferentComplexSameSport_IsRejected()
    {
        var data = await SeedCompatibilityDataAsync();
        var rezervareId = await CreateTempBookingAsync(data.User.Id, data.TerenFotbalC1.Id);

        using var scope = _factory.CreateScope();
        var svc = scope.ServiceProvider.GetRequiredService<IRezervareService>();
        var (success, _, error) = await svc.AddEchipamentToRezervareAsync(
            rezervareId,
            data.User.Id,
            new RezervareEchipamentRequest { EchipamentId = data.OtherComplexFotbal.Id, Cantitate = 1 });

        Assert.False(success);
        Assert.Equal("Acest echipament nu este compatibil cu terenul/sportul selectat.", error);
    }

    [Fact]
    public async Task GetEchipamente_FilterByTerenId_ReturnsOnlyCompatibleComplexAndGeneralEquipment()
    {
        var data = await SeedCompatibilityDataAsync();

        using var scope = _factory.CreateScope();
        var svc = scope.ServiceProvider.GetRequiredService<IRezervareService>();
        var results = await svc.GetEchipamenteAsync(complexId: null, terenId: data.TerenFotbalC1.Id, tipSport: null);

        Assert.DoesNotContain(results, e => e.Id == data.RacheteTenis.Id);
        Assert.Contains(results, e => e.Id == data.MingiFotbal.Id);
        Assert.Contains(results, e => e.Id == data.VesteFotbal.Id);
        Assert.Contains(results, e => e.Id == data.GeneralEquip.Id);
        Assert.All(results, e => Assert.Equal(data.Complex1.Id, e.ComplexId));
    }

    [Fact]
    public async Task GetEchipamente_FilterByComplexIdOnly_PreservesBackwardCompatibility()
    {
        var data = await SeedCompatibilityDataAsync();

        using var scope = _factory.CreateScope();
        var svc = scope.ServiceProvider.GetRequiredService<IRezervareService>();
        var results = await svc.GetEchipamenteAsync(complexId: data.Complex1.Id);

        Assert.Equal(4, results.Count);
        Assert.Contains(results, e => e.Id == data.RacheteTenis.Id);
    }

    [Fact]
    public async Task GetEchipamente_FilterByTipSport_ReturnsMatchingSportAndGeneral()
    {
        var data = await SeedCompatibilityDataAsync();

        using var scope = _factory.CreateScope();
        var svc = scope.ServiceProvider.GetRequiredService<IRezervareService>();
        var results = await svc.GetEchipamenteAsync(complexId: null, terenId: null, tipSport: "Tenis");

        Assert.Contains(results, e => e.Id == data.RacheteTenis.Id);
        Assert.DoesNotContain(results, e => e.Id == data.MingiFotbal.Id);
    }

    [Fact]
    public async Task GetEchipamente_FilterByNonExistentTerenId_ReturnsEmpty()
    {
        var data = await SeedCompatibilityDataAsync();

        using var scope = _factory.CreateScope();
        var svc = scope.ServiceProvider.GetRequiredService<IRezervareService>();

        var results = await svc.GetEchipamenteAsync(complexId: null, terenId: 999_999, tipSport: null);
        Assert.Empty(results);

        var resultsWithFallbacks = await svc.GetEchipamenteAsync(
            complexId: data.Complex1.Id,
            terenId: 999_999,
            tipSport: "Fotbal");
        Assert.Empty(resultsWithFallbacks);
    }

    [Fact]
    public async Task GetEchipamente_HttpEndpoint_NonExistentTerenId_ReturnsEmptyOk()
    {
        await SeedCompatibilityDataAsync();
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/api/echipamente?terenId=999999");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var payload = await response.Content.ReadFromJsonAsync<List<EchipamentDto>>();
        Assert.NotNull(payload);
        Assert.Empty(payload!);
    }
}
