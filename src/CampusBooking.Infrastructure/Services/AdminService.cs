using CampusBooking.Infrastructure.DTOs;
using CampusBooking.Infrastructure.Entities;
using Microsoft.EntityFrameworkCore;
using System.Data;

namespace CampusBooking.Infrastructure.Services;

public class AdminService : IAdminService
{
    private readonly AppDbContext _db;

    public AdminService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<BlocajDto>> GetBlocajeAsync(
        int? terenId = null,
        DateTime? from = null,
        DateTime? to = null,
        CancellationToken ct = default)
    {
        var query = _db.TerenuriIndisponibile
            .AsNoTracking()
            .Include(b => b.Teren)
                .ThenInclude(t => t.Complex)
            .AsQueryable();

        if (terenId.HasValue)
        {
            query = query.Where(b => b.TerenId == terenId.Value);
        }

        if (from.HasValue)
        {
            query = query.Where(b => b.DataEnd > from.Value);
        }

        if (to.HasValue)
        {
            query = query.Where(b => b.DataStart < to.Value);
        }

        return await query
            .OrderBy(b => b.DataStart)
            .Select(b => new BlocajDto
            {
                Id = b.Id,
                TerenId = b.TerenId,
                TerenNume = b.Teren.Nume,
                ComplexId = b.Teren.ComplexId,
                ComplexNume = b.Teren.Complex.Nume,
                DataStart = b.DataStart,
                DataEnd = b.DataEnd,
                Motiv = b.Motiv,
                CreatedByAdminId = b.CreatedByAdminId,
                CreatedAt = b.CreatedAt
            })
            .ToListAsync(ct);
    }

    public async Task<CreateBlocajResult> CreateBlocajAsync(
        int terenId,
        int adminId,
        CreateBlocajRequest req,
        CancellationToken ct = default)
    {
        if (req.DataEnd <= req.DataStart)
        {
            return new CreateBlocajResult
            {
                Success = false,
                StatusCode = 400,
                ErrorMessage = "Data de sfârșit trebuie să fie după data de început."
            };
        }

        if (string.IsNullOrWhiteSpace(req.Motiv))
        {
            return new CreateBlocajResult
            {
                Success = false,
                StatusCode = 400,
                ErrorMessage = "Motivul blocării este obligatoriu."
            };
        }

        var teren = await _db.Terenuri
            .Include(t => t.Complex)
            .FirstOrDefaultAsync(t => t.Id == terenId, ct);

        if (teren is null)
        {
            return new CreateBlocajResult
            {
                Success = false,
                StatusCode = 404,
                ErrorMessage = "Terenul nu a fost găsit."
            };
        }

        var adminExists = await _db.Utilizatori
            .AnyAsync(u => u.Id == adminId && u.Rol == RolUtilizator.ADMIN, ct);

        if (!adminExists)
        {
            return new CreateBlocajResult
            {
                Success = false,
                StatusCode = 401,
                ErrorMessage = "Contul de administrator nu este valid."
            };
        }

        var now = DateTime.UtcNow;

        using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        try
        {
            var overlappingReservations = await _db.Rezervari
                .Include(r => r.Utilizator)
                .Include(r => r.RezervareEchipamente)
                    .ThenInclude(re => re.Echipament)
                .Include(r => r.Plati)
                    .ThenInclude(p => p.Abonament)
                .Where(r => r.TerenId == terenId
                    && r.DataStart < req.DataEnd
                    && r.DataEnd > req.DataStart
                    && (r.Stare == StareRezervare.CONFIRMATA
                        || (r.Stare == StareRezervare.TEMPORAR_BLOCATA
                            && (!r.DataExpirareBlocaj.HasValue || r.DataExpirareBlocaj.Value >= now))))
                .ToListAsync(ct);

            if (overlappingReservations.Count > 0 && !req.ForceCancelExisting)
            {
                await tx.RollbackAsync(ct);

                var affected = overlappingReservations.Select(r => new AffectedRezervareDto
                {
                    Id = r.Id,
                    CodRezervare = r.CodRezervare,
                    UtilizatorId = r.UtilizatorId,
                    UtilizatorNume = $"{r.Utilizator.Prenume} {r.Utilizator.Nume}".Trim(),
                    UtilizatorEmail = r.Utilizator.Email,
                    DataStart = r.DataStart,
                    DataEnd = r.DataEnd,
                    Stare = r.Stare.ToString(),
                    PretTotal = r.PretTotal
                }).ToList();

                return new CreateBlocajResult
                {
                    Success = false,
                    StatusCode = 409,
                    ErrorMessage = "Există rezervări active care se suprapun cu intervalul selectat.",
                    AffectedReservations = affected
                };
            }

            if (overlappingReservations.Count > 0 && req.ForceCancelExisting)
            {
                foreach (var rez in overlappingReservations)
                {
                    // Restaurare stoc echipamente
                    foreach (var re in rez.RezervareEchipamente)
                    {
                        if (re.Echipament is not null)
                        {
                            re.Echipament.StocTotal += re.Cantitate;
                        }
                    }

                    // Rambursare ședință abonament (dacă rezervarea a fost achitată cu abonament)
                    foreach (var plata in rez.Plati)
                    {
                        if (plata.Abonament is not null)
                        {
                            plata.Abonament.SedinteRamase += 1;
                        }
                    }

                    rez.Stare = StareRezervare.ANULATA;
                }
            }

            var blocaj = new TerenIndisponibil
            {
                TerenId = terenId,
                DataStart = req.DataStart,
                DataEnd = req.DataEnd,
                Motiv = req.Motiv.Trim(),
                CreatedByAdminId = adminId,
                CreatedAt = DateTime.UtcNow
            };

            _db.TerenuriIndisponibile.Add(blocaj);
            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            return new CreateBlocajResult
            {
                Success = true,
                StatusCode = 201,
                CancelledReservationsCount = overlappingReservations.Count,
                Blocaj = new BlocajDto
                {
                    Id = blocaj.Id,
                    TerenId = blocaj.TerenId,
                    TerenNume = teren.Nume,
                    ComplexId = teren.ComplexId,
                    ComplexNume = teren.Complex.Nume,
                    DataStart = blocaj.DataStart,
                    DataEnd = blocaj.DataEnd,
                    Motiv = blocaj.Motiv,
                    CreatedByAdminId = blocaj.CreatedByAdminId,
                    CreatedAt = blocaj.CreatedAt
                }
            };
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    public async Task<bool> DeleteBlocajAsync(int blocajId, CancellationToken ct = default)
    {
        var blocaj = await _db.TerenuriIndisponibile
            .FirstOrDefaultAsync(b => b.Id == blocajId, ct);

        if (blocaj is null)
        {
            return false;
        }

        _db.TerenuriIndisponibile.Remove(blocaj);
        await _db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<(bool Found, string? ErrorMessage, AdminTerenDto? Teren)> UpdateTerenAsync(
        int terenId,
        UpdateTerenRequest req,
        CancellationToken ct = default)
    {
        if (req.TarifOrarStandard.HasValue && req.TarifOrarStandard.Value < 0)
        {
            return (true, "Tariful orar nu poate fi negativ.", null);
        }

        if (req.DurataMinimaOre.HasValue && req.DurataMinimaOre.Value <= 0)
        {
            return (true, "Durata minimă trebuie să fie cel puțin 1 oră.", null);
        }

        var teren = await _db.Terenuri
            .Include(t => t.Complex)
            .FirstOrDefaultAsync(t => t.Id == terenId, ct);

        if (teren is null)
        {
            return (false, "Terenul nu a fost găsit.", null);
        }

        if (req.TarifOrarStandard.HasValue)
        {
            teren.TarifOrarStandard = req.TarifOrarStandard.Value;
        }

        if (req.DurataMinimaOre.HasValue)
        {
            teren.DurataMinimaOre = req.DurataMinimaOre.Value;
        }

        if (req.EsteAcoperit.HasValue)
        {
            teren.EsteAcoperit = req.EsteAcoperit.Value;
        }

        await _db.SaveChangesAsync(ct);

        return (true, null, new AdminTerenDto
        {
            Id = teren.Id,
            ComplexId = teren.ComplexId,
            ComplexNume = teren.Complex.Nume,
            Nume = teren.Nume,
            TipSport = teren.TipSport,
            EsteAcoperit = teren.EsteAcoperit,
            TarifOrarStandard = teren.TarifOrarStandard,
            DurataMinimaOre = teren.DurataMinimaOre
        });
    }
}