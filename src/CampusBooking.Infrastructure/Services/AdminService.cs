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
                    RestoreResourcesAndCancel(rez);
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

    // =========================================================================
    // BCS-24: Rezervări
    // =========================================================================

    public async Task<(bool Success, string? ErrorMessage, PagedRezervariResponse? Data)> GetRezervariAsync(
        string? stare = null,
        int? terenId = null,
        int? complexId = null,
        DateTime? from = null,
        DateTime? to = null,
        string? search = null,
        int page = 1,
        int pageSize = 20,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _db.Rezervari
            .AsNoTracking()
            .Include(r => r.Utilizator)
            .Include(r => r.Teren)
                .ThenInclude(t => t.Complex)
            .Include(r => r.RezervareEchipamente)
                .ThenInclude(re => re.Echipament)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(stare))
        {
            if (!Enum.TryParse<StareRezervare>(stare.Trim(), ignoreCase: true, out var parsedStare))
            {
                return (false, $"Stare invalidă: '{stare}'. Valori acceptate: TEMPORAR_BLOCATA, CONFIRMATA, EXPIRATA, ANULATA, FINALIZATA.", null);
            }

            query = query.Where(r => r.Stare == parsedStare);
        }

        if (terenId.HasValue)
        {
            query = query.Where(r => r.TerenId == terenId.Value);
        }

        if (complexId.HasValue)
        {
            query = query.Where(r => r.Teren.ComplexId == complexId.Value);
        }

        if (from.HasValue)
        {
            query = query.Where(r => r.DataEnd > from.Value);
        }

        if (to.HasValue)
        {
            query = query.Where(r => r.DataStart < to.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(r =>
                r.CodRezervare.ToLower().Contains(term) ||
                r.Utilizator.Nume.ToLower().Contains(term) ||
                r.Utilizator.Prenume.ToLower().Contains(term) ||
                r.Utilizator.Email.ToLower().Contains(term) ||
                r.Teren.Nume.ToLower().Contains(term) ||
                r.Teren.Complex.Nume.ToLower().Contains(term));
        }

        var totalCount = await query.CountAsync(ct);
        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)pageSize);

        var items = await query
            .OrderByDescending(r => r.DataStart)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(r => new AdminRezervareDto
            {
                Id = r.Id,
                CodRezervare = r.CodRezervare,
                UtilizatorId = r.UtilizatorId,
                UtilizatorNume = (r.Utilizator.Prenume + " " + r.Utilizator.Nume).Trim(),
                UtilizatorEmail = r.Utilizator.Email,
                UtilizatorTelefon = r.Utilizator.Telefon,
                TerenId = r.TerenId,
                TerenNume = r.Teren.Nume,
                TipSport = r.Teren.TipSport,
                ComplexId = r.Teren.ComplexId,
                ComplexNume = r.Teren.Complex.Nume,
                DataStart = r.DataStart,
                DataEnd = r.DataEnd,
                DataExpirareBlocaj = r.DataExpirareBlocaj,
                PretTotal = r.PretTotal,
                DiscountAplicat = r.DiscountAplicat,
                Stare = r.Stare.ToString(),
                Echipamente = r.RezervareEchipamente.Select(re => new RezervareEchipamentResponse
                {
                    EchipamentId = re.EchipamentId,
                    EchipamentDenumire = re.Echipament != null ? re.Echipament.Denumire : string.Empty,
                    Cantitate = re.Cantitate,
                    SubtotalPret = re.SubtotalPret,
                    PretTotalRezervare = r.PretTotal
                }).ToList()
            })
            .ToListAsync(ct);

        return (true, null, new PagedRezervariResponse
        {
            Items = items,
            TotalCount = totalCount,
            Page = page,
            PageSize = pageSize,
            TotalPages = totalPages
        });
    }

    public async Task<(int StatusCode, string? ErrorMessage, AdminRezervareActionResponse? Data)> CancelRezervareAsync(
        int rezervareId,
        CancellationToken ct = default)
    {
        using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        try
        {
            var rezervare = await _db.Rezervari
                .Include(r => r.RezervareEchipamente)
                    .ThenInclude(re => re.Echipament)
                .Include(r => r.Plati)
                    .ThenInclude(p => p.Abonament)
                .FirstOrDefaultAsync(r => r.Id == rezervareId, ct);

            if (rezervare is null)
            {
                await tx.RollbackAsync(ct);
                return (404, "Rezervarea nu a fost găsită.", null);
            }

            if (rezervare.Stare == StareRezervare.ANULATA ||
                rezervare.Stare == StareRezervare.FINALIZATA ||
                rezervare.Stare == StareRezervare.EXPIRATA)
            {
                await tx.RollbackAsync(ct);
                return (400, "Această rezervare nu poate fi anulată.", null);
            }

            RestoreResourcesAndCancel(rezervare);

            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            return (200, null, new AdminRezervareActionResponse
            {
                Message = "Rezervarea a fost anulată.",
                Id = rezervare.Id,
                Stare = rezervare.Stare.ToString()
            });
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    public async Task<(int StatusCode, string? ErrorMessage, AdminRezervareActionResponse? Data)> UpdateRezervareStatusAsync(
        int rezervareId,
        string stare,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(stare) ||
            !Enum.TryParse<StareRezervare>(stare.Trim(), ignoreCase: true, out var newStare))
        {
            return (400, "Stare invalidă. Valori acceptate: TEMPORAR_BLOCATA, CONFIRMATA, EXPIRATA, ANULATA, FINALIZATA.", null);
        }

        using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        try
        {
            var rezervare = await _db.Rezervari
                .Include(r => r.RezervareEchipamente)
                    .ThenInclude(re => re.Echipament)
                .Include(r => r.Plati)
                    .ThenInclude(p => p.Abonament)
                .FirstOrDefaultAsync(r => r.Id == rezervareId, ct);

            if (rezervare is null)
            {
                await tx.RollbackAsync(ct);
                return (404, "Rezervarea nu a fost găsită.", null);
            }

            if (newStare == StareRezervare.ANULATA &&
                (rezervare.Stare == StareRezervare.TEMPORAR_BLOCATA || rezervare.Stare == StareRezervare.CONFIRMATA))
            {
                RestoreResourcesAndCancel(rezervare);
            }
            else
            {
                rezervare.Stare = newStare;
            }

            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            return (200, null, new AdminRezervareActionResponse
            {
                Message = "Statusul rezervării a fost actualizat.",
                Id = rezervare.Id,
                Stare = rezervare.Stare.ToString()
            });
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    // =========================================================================
    // BCS-24: Echipamente
    // =========================================================================

    public async Task<IReadOnlyList<AdminEchipamentDto>> GetEchipamenteAsync(
        int? complexId = null,
        CancellationToken ct = default)
    {
        var query = _db.Echipamente
            .AsNoTracking()
            .Include(e => e.Complex)
            .AsQueryable();

        if (complexId.HasValue)
        {
            query = query.Where(e => e.ComplexId == complexId.Value);
        }

        return await query
            .OrderBy(e => e.ComplexId)
            .ThenBy(e => e.TipSport)
            .ThenBy(e => e.Denumire)
            .Select(e => new AdminEchipamentDto
            {
                Id = e.Id,
                ComplexId = e.ComplexId,
                ComplexNume = e.Complex.Nume,
                Denumire = e.Denumire,
                TipSport = e.TipSport,
                StocTotal = e.StocTotal,
                TarifInchirierePerOra = e.TarifInchirierePerOra
            })
            .ToListAsync(ct);
    }

    public async Task<(int StatusCode, string? ErrorMessage, AdminEchipamentDto? Data)> CreateEchipamentAsync(
        CreateEchipamentRequest req,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(req.Denumire))
        {
            return (400, "Denumirea echipamentului este obligatorie.", null);
        }

        if (string.IsNullOrWhiteSpace(req.TipSport))
        {
            return (400, "Tipul de sport este obligatoriu.", null);
        }

        if (req.StocTotal < 0)
        {
            return (400, "Stocul total nu poate fi negativ.", null);
        }

        if (req.TarifInchirierePerOra < 0)
        {
            return (400, "Tariful de închiriere per oră nu poate fi negativ.", null);
        }

        var complex = await _db.Set<ComplexeSportive>()
            .FirstOrDefaultAsync(c => c.Id == req.ComplexId, ct);

        if (complex is null)
        {
            return (404, "Complexul sportiv nu a fost găsit.", null);
        }

        var echipament = new Echipament
        {
            ComplexId = req.ComplexId,
            Denumire = req.Denumire.Trim(),
            TipSport = req.TipSport.Trim(),
            StocTotal = req.StocTotal,
            TarifInchirierePerOra = req.TarifInchirierePerOra
        };

        _db.Echipamente.Add(echipament);
        await _db.SaveChangesAsync(ct);

        return (201, null, new AdminEchipamentDto
        {
            Id = echipament.Id,
            ComplexId = echipament.ComplexId,
            ComplexNume = complex.Nume,
            Denumire = echipament.Denumire,
            TipSport = echipament.TipSport,
            StocTotal = echipament.StocTotal,
            TarifInchirierePerOra = echipament.TarifInchirierePerOra
        });
    }

    public async Task<(int StatusCode, string? ErrorMessage, AdminEchipamentDto? Data)> UpdateEchipamentAsync(
        int echipamentId,
        UpdateEchipamentRequest req,
        CancellationToken ct = default)
    {
        if (req.Denumire is not null && string.IsNullOrWhiteSpace(req.Denumire))
        {
            return (400, "Denumirea echipamentului nu poate fi goală.", null);
        }

        if (req.TipSport is not null && string.IsNullOrWhiteSpace(req.TipSport))
        {
            return (400, "Tipul de sport nu poate fi gol.", null);
        }

        if (req.StocTotal.HasValue && req.StocTotal.Value < 0)
        {
            return (400, "Stocul total nu poate fi negativ.", null);
        }

        if (req.TarifInchirierePerOra.HasValue && req.TarifInchirierePerOra.Value < 0)
        {
            return (400, "Tariful de închiriere per oră nu poate fi negativ.", null);
        }

        var echipament = await _db.Echipamente
            .Include(e => e.Complex)
            .FirstOrDefaultAsync(e => e.Id == echipamentId, ct);

        if (echipament is null)
        {
            return (404, "Echipamentul nu a fost găsit.", null);
        }

        if (req.Denumire is not null)
        {
            echipament.Denumire = req.Denumire.Trim();
        }

        if (req.TipSport is not null)
        {
            echipament.TipSport = req.TipSport.Trim();
        }

        if (req.StocTotal.HasValue)
        {
            echipament.StocTotal = req.StocTotal.Value;
        }

        if (req.TarifInchirierePerOra.HasValue)
        {
            echipament.TarifInchirierePerOra = req.TarifInchirierePerOra.Value;
        }

        await _db.SaveChangesAsync(ct);

        return (200, null, new AdminEchipamentDto
        {
            Id = echipament.Id,
            ComplexId = echipament.ComplexId,
            ComplexNume = echipament.Complex.Nume,
            Denumire = echipament.Denumire,
            TipSport = echipament.TipSport,
            StocTotal = echipament.StocTotal,
            TarifInchirierePerOra = echipament.TarifInchirierePerOra
        });
    }

    public async Task<(int StatusCode, string? ErrorMessage)> DeleteEchipamentAsync(
        int echipamentId,
        CancellationToken ct = default)
    {
        var echipament = await _db.Echipamente
            .FirstOrDefaultAsync(e => e.Id == echipamentId, ct);

        if (echipament is null)
        {
            return (404, "Echipamentul nu a fost găsit.");
        }

        var now = DateTime.UtcNow;

        bool hasActiveOrFutureBookings = await _db.RezervareEchipamente
            .AsNoTracking()
            .AnyAsync(re => re.EchipamentId == echipamentId
                && re.Rezervare.Stare != StareRezervare.ANULATA
                && re.Rezervare.Stare != StareRezervare.EXPIRATA
                && re.Rezervare.Stare != StareRezervare.FINALIZATA
                && (re.Rezervare.Stare == StareRezervare.CONFIRMATA
                    || !re.Rezervare.DataExpirareBlocaj.HasValue
                    || re.Rezervare.DataExpirareBlocaj.Value >= now), ct);

        if (hasActiveOrFutureBookings)
        {
            return (409, "Echipamentul nu poate fi șters deoarece este asociat unor rezervări active sau viitoare.");
        }

        _db.Echipamente.Remove(echipament);
        await _db.SaveChangesAsync(ct);
        return (204, null);
    }

    private static void RestoreResourcesAndCancel(Rezervare rezervare)
    {
        foreach (var re in rezervare.RezervareEchipamente)
        {
            if (re.Echipament is not null)
            {
                re.Echipament.StocTotal += re.Cantitate;
            }
        }

        foreach (var plata in rezervare.Plati)
        {
            if (plata.Abonament is not null)
            {
                plata.Abonament.SedinteRamase += 1;
            }
        }

        rezervare.Stare = StareRezervare.ANULATA;
    }
}