using CampusBooking.Infrastructure.DTOs;
using CampusBooking.Infrastructure.Entities;
using Microsoft.EntityFrameworkCore;
using System.Data;

namespace CampusBooking.Infrastructure.Services;

/// <summary>
/// Implements the booking and concurrency engine using EF Core transactions with
/// <see cref="IsolationLevel.Serializable"/> to prevent double-booking race conditions.
/// </summary>
public class RezervareService : IRezervareService
{
    private const string UnavailableMessage = "The time slot is no longer available";

    private readonly AppDbContext _db;

    public RezervareService(AppDbContext db)
    {
        _db = db;
    }

    /// <summary>
    /// Attempts to temporarily reserve a court for the requested time interval.
    ///
    /// Workflow (all inside a <see cref="IsolationLevel.Serializable"/> transaction):
    /// <list type="number">
    /// <item><description>Capture <see cref="DateTime.UtcNow"/> as the reference timestamp.</description></item>
    /// <item><description>Check availability: a conflict exists when another reservation for the same
    /// <see cref="Entities.Teren"/> overlaps the requested interval and is not already free.
    /// Overlap: existing.DataStart &lt; req.DataEnd && existing.DataEnd &gt; req.DataStart.
    /// Conflicting statuses: <see cref="StareRezervare.TEMPORAR_BLOCATA"/> (not yet expired) and
    /// <see cref="StareRezervare.CONFIRMATA"/>. Expired temporary locks
    /// (<see cref="Rezervare.DataExpirareBlocaj"/> &lt; now) are treated as free.</description></item>
    /// <item><description>If a conflict exists, return unavailable without committing (transaction rolls back).</description></item>
    /// <item><description>Otherwise, insert a new <see cref="Rezervare"/> with status
    /// <see cref="StareRezervare.TEMPORAR_BLOCATA"/> and <see cref="Rezervare.DataExpirareBlocaj"/> = now + 10 minutes.</description></item>
    /// <item><description>Save changes and commit the transaction.</description></item>
    /// </list>
    /// </summary>
    /// <param name="req">The reservation request containing user, court, and time interval.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <see langword="true"/> with the mapped response when the slot was available;
    /// otherwise <see langword="false"/> with <see cref="UnavailableMessage"/>.
    /// </returns>
    public async Task<(bool IsAvailable, TemporaryReservationResponse? Reservation, string? ErrorMessage)> ReserveTemporarilyAsync(
        TemporaryReservationRequest req,
        CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;

        if (req.DataEnd <= req.DataStart)
        {
            return (false, null, "Intervalul orar selectat este invalid (ora de sfârșit trebuie să fie după ora de început).");
        }

        // Prevent booking in the past (compare against UTC if request is UTC, otherwise local time with 5-minute grace)
        var referenceNow = req.DataStart.Kind == DateTimeKind.Utc
            ? DateTime.UtcNow.AddMinutes(-5)
            : DateTime.Now.AddMinutes(-5);

        if (req.DataStart < referenceNow)
        {
            return (false, null, "Nu puteți efectua o rezervare în trecut. Alegeți o dată și un interval orar viitor.");
        }

        await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        try
        {
            bool hasConflict = await _db.Rezervari
                .AsNoTracking()
                .AnyAsync(r => r.TerenId == req.TerenId
                    && r.DataStart < req.DataEnd
                    && r.DataEnd > req.DataStart
                    && (r.Stare == StareRezervare.TEMPORAR_BLOCATA || r.Stare == StareRezervare.CONFIRMATA)
                    && !(r.DataExpirareBlocaj.HasValue && r.DataExpirareBlocaj.Value < now), ct);

            if (hasConflict)
            {
                await tx.RollbackAsync(ct);
                return (false, null, UnavailableMessage);
            }

            var blocajActiv = await _db.TerenuriIndisponibile
                .AsNoTracking()
                .FirstOrDefaultAsync(b => b.TerenId == req.TerenId
                    && b.DataStart < req.DataEnd
                    && b.DataEnd > req.DataStart, ct);

            if (blocajActiv is not null)
            {
                await tx.RollbackAsync(ct);
                return (false, null, $"Terenul este indisponibil în intervalul selectat: {blocajActiv.Motiv}");
            }

            var utilizator = await _db.Utilizatori
                .FirstOrDefaultAsync(u => u.Id == req.UtilizatorId, ct);

            var teren = await _db.Terenuri
                .FirstOrDefaultAsync(t => t.Id == req.TerenId, ct);

            if (utilizator is null || teren is null)
            {
                await tx.RollbackAsync(ct);
                return (false, null, "User or court not found.");
            }

            // -----------------------------------------------------------------
            // Pricing & Role Discounts (§3 of Skills/backendengine.md)
            // Base price = court hourly rate × booking duration (hours).
            // Discount: STUDENT 40%, PROFESOR 20%, USER 0%.
            // -----------------------------------------------------------------
            var durationHours = (req.DataEnd - req.DataStart).TotalHours;
            var basePrice = (decimal)durationHours * teren.TarifOrarStandard;

            var discountRate = utilizator.Rol switch
            {
                RolUtilizator.STUDENT => 0.40m,
                RolUtilizator.PROFESOR => 0.20m,
                _ => 0m // RolUtilizator.USER and any other role
            };

            var discountAplicat = Math.Round(basePrice * discountRate, 2);
            var pretTotal = Math.Round(basePrice - discountAplicat, 2);

            var rezervare = new Rezervare
            {
                UtilizatorId = req.UtilizatorId,
                TerenId = req.TerenId,
                CodRezervare = Guid.NewGuid().ToString("N"),
                DataStart = req.DataStart,
                DataEnd = req.DataEnd,
                DataExpirareBlocaj = now.AddMinutes(10),
                PretTotal = pretTotal,
                DiscountAplicat = discountAplicat,
                Stare = StareRezervare.TEMPORAR_BLOCATA
            };

            _db.Rezervari.Add(rezervare);
            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync();

            return (true, MapToResponse(rezervare), null);
        }
        catch (Exception ex) when (ConcurrencyExceptionHelper.IsConcurrencyConflict(ex))
        {
            // Concurrency conflict / deadlock: roll back (via disposal) and report the slot as unavailable.
            return (false, null, UnavailableMessage);
        }
        catch
        {
            // Transaction rolls back via disposal; propagate unexpected errors.
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<(bool Success, RezervareEchipamentResponse? Equipment, string? ErrorMessage)> AddEchipamentToRezervareAsync(
        int rezervareId,
        int utilizatorId,
        RezervareEchipamentRequest req,
        CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;

        await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        try
        {
            // Step 1: load the reservation belonging to the requesting user.
            var rezervare = await _db.Rezervari
                .Include(r => r.Teren)
                .Include(r => r.RezervareEchipamente)
                .FirstOrDefaultAsync(r => r.Id == rezervareId && r.UtilizatorId == utilizatorId, ct);

            if (rezervare is null)
            {
                await tx.RollbackAsync(ct);
                return (false, null, "Rezervarea nu a fost găsit sau nu vă aparține.");
            }

            // Step 2: only temporary reservations can have equipment added.
            if (rezervare.Stare != StareRezervare.TEMPORAR_BLOCATA)
            {
                await tx.RollbackAsync(ct);
                return (false, null, "Echipamentul poate fi adăugat doar unei rezervări temporare.");
            }

            // Step 3: reject expired temporary locks.
            if (rezervare.DataExpirareBlocaj.HasValue && rezervare.DataExpirareBlocaj.Value < now)
            {
                await tx.RollbackAsync(ct);
                return (false, null, "Rezervarea temporară a expirat.");
            }

            // Step 4: load the equipment and check compatibility and stock.
            var echipament = await _db.Echipamente
                .FirstOrDefaultAsync(e => e.Id == req.EchipamentId, ct);

            if (echipament is null)
            {
                await tx.RollbackAsync(ct);
                return (false, null, "Echipamentul nu a fost găsit.");
            }

            // Compatibility validation between equipment and court/sport
            if (rezervare.Teren is not null)
            {
                var isSportCompatible = string.Equals(echipament.TipSport, "GENERAL", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(echipament.TipSport, rezervare.Teren.TipSport, StringComparison.OrdinalIgnoreCase);

                if (echipament.ComplexId != rezervare.Teren.ComplexId || !isSportCompatible)
                {
                    await tx.RollbackAsync(ct);
                    return (false, null, "Acest echipament nu este compatibil cu terenul/sportul selectat.");
                }
            }

            var existingEntry = rezervare.RezervareEchipamente
                .FirstOrDefault(re => re.EchipamentId == req.EchipamentId);

            if (existingEntry is not null)
            {
                // Restore previous stock before applying new quantity
                echipament.StocTotal += existingEntry.Cantitate;
            }

            if (req.Cantitate <= 0)
            {
                if (existingEntry is not null)
                {
                    _db.RezervareEchipamente.Remove(existingEntry);
                    rezervare.RezervareEchipamente.Remove(existingEntry);
                }
            }
            else
            {
                if (echipament.StocTotal < req.Cantitate)
                {
                    await tx.RollbackAsync(ct);
                    return (false, null, "Stoc insuficient pentru acest echipament.");
                }

                var durationHours = Math.Max(1m, (decimal)(rezervare.DataEnd - rezervare.DataStart).TotalHours);
                var subtotal = Math.Round(echipament.TarifInchirierePerOra * req.Cantitate * durationHours, 2);

                if (existingEntry is not null)
                {
                    existingEntry.Cantitate = req.Cantitate;
                    existingEntry.SubtotalPret = subtotal;
                }
                else
                {
                    var rezervareEchipament = new RezervareEchipament
                    {
                        RezervareId = rezervareId,
                        EchipamentId = req.EchipamentId,
                        Cantitate = req.Cantitate,
                        SubtotalPret = subtotal,
                    };
                    _db.RezervareEchipamente.Add(rezervareEchipament);
                    rezervare.RezervareEchipamente.Add(rezervareEchipament);
                }

                echipament.StocTotal -= req.Cantitate;
            }

            // Recalculate reservation total price (court net + all equipment subtotals)
            var courtDurationHours = Math.Max(1m, (decimal)(rezervare.DataEnd - rezervare.DataStart).TotalHours);
            var courtBasePrice = courtDurationHours * (rezervare.Teren?.TarifOrarStandard ?? 0m);
            var courtNetPrice = Math.Max(0m, Math.Round(courtBasePrice - rezervare.DiscountAplicat, 2));
            var equipmentSum = rezervare.RezervareEchipamente.Sum(re => re.SubtotalPret);
            rezervare.PretTotal = Math.Round(courtNetPrice + equipmentSum, 2);

            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            var finalSubtotal = rezervare.RezervareEchipamente
                .FirstOrDefault(re => re.EchipamentId == req.EchipamentId)?.SubtotalPret ?? 0m;

            return (
                true,
                new RezervareEchipamentResponse
                {
                    EchipamentId = echipament.Id,
                    EchipamentDenumire = echipament.Denumire,
                    Cantitate = Math.Max(0, req.Cantitate),
                    SubtotalPret = finalSubtotal,
                    PretTotalRezervare = rezervare.PretTotal,
                },
                null);
        }
        catch (Exception ex) when (ConcurrencyExceptionHelper.IsConcurrencyConflict(ex))
        {
            return (false, null, "Stocul echipamentului a fost actualizat concurent. Vă rugăm să reîncercați.");
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<OccupiedSlotDto>> GetOccupiedSlotsAsync(
        DateTime date,
        int? terenId = null,
        CancellationToken ct = default)
    {
        var dayStart = date.Date;
        var dayEnd = dayStart.AddDays(1);
        var now = DateTime.UtcNow;

        var query = _db.Rezervari
            .AsNoTracking()
            .Where(r => r.DataStart < dayEnd
                && r.DataEnd > dayStart
                && (r.Stare == StareRezervare.CONFIRMATA
                    || (r.Stare == StareRezervare.TEMPORAR_BLOCATA
                        && (!r.DataExpirareBlocaj.HasValue || r.DataExpirareBlocaj.Value > now))));

        if (terenId.HasValue)
        {
            query = query.Where(r => r.TerenId == terenId.Value);
        }

        var rezervariSlots = await query
            .Select(r => new OccupiedSlotDto
            {
                Id = r.Id,
                TerenId = r.TerenId,
                UtilizatorId = r.UtilizatorId,
                DataStart = r.DataStart,
                DataEnd = r.DataEnd,
                Stare = r.Stare.ToString(),
                DataExpirareBlocaj = r.DataExpirareBlocaj,
            })
            .ToListAsync(ct);

        var blocajeQuery = _db.TerenuriIndisponibile
            .AsNoTracking()
            .Where(b => b.DataStart < dayEnd && b.DataEnd > dayStart);

        if (terenId.HasValue)
        {
            blocajeQuery = blocajeQuery.Where(b => b.TerenId == terenId.Value);
        }

        var blocajeSlots = await blocajeQuery
            .Select(b => new OccupiedSlotDto
            {
                Id = -b.Id,
                TerenId = b.TerenId,
                UtilizatorId = b.CreatedByAdminId,
                DataStart = b.DataStart,
                DataEnd = b.DataEnd,
                Stare = "INDISPONIBIL",
                DataExpirareBlocaj = null,
            })
            .ToListAsync(ct);

        return rezervariSlots
            .Concat(blocajeSlots)
            .OrderBy(s => s.DataStart)
            .ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<EchipamentDto>> GetEchipamenteAsync(
        int? complexId = null,
        int? terenId = null,
        string? tipSport = null,
        CancellationToken ct = default)
    {
        var targetComplexId = complexId;
        var targetTipSport = tipSport;

        if (terenId.HasValue)
        {
            var teren = await _db.Terenuri.AsNoTracking().FirstOrDefaultAsync(t => t.Id == terenId.Value, ct);
            if (teren is null)
            {
                return Array.Empty<EchipamentDto>();
            }

            targetComplexId = teren.ComplexId;
            targetTipSport = teren.TipSport;
        }

        var query = _db.Echipamente.AsNoTracking();
        if (targetComplexId.HasValue)
        {
            query = query.Where(e => e.ComplexId == targetComplexId.Value);
        }

        if (!string.IsNullOrWhiteSpace(targetTipSport))
        {
            query = query.Where(e => EF.Functions.Like(e.TipSport, targetTipSport)
                || EF.Functions.Like(e.TipSport, "GENERAL"));
        }

        return await query
            .OrderBy(e => e.TipSport)
            .ThenBy(e => e.Denumire)
            .Select(e => new EchipamentDto
            {
                Id = e.Id,
                ComplexId = e.ComplexId,
                Denumire = e.Denumire,
                TipSport = e.TipSport,
                StocTotal = e.StocTotal,
                TarifInchirierePerOra = e.TarifInchirierePerOra,
            })
            .ToListAsync(ct);
    }

    private static TemporaryReservationResponse MapToResponse(Rezervare r) => new()
    {
        Id = r.Id,
        CodRezervare = r.CodRezervare,
        TerenId = r.TerenId,
        DataStart = r.DataStart,
        DataEnd = r.DataEnd,
        Stare = r.Stare.ToString(),
        DataExpirareBlocaj = r.DataExpirareBlocaj ?? DateTime.UtcNow,
        PretTotal = r.PretTotal,
        DiscountAplicat = r.DiscountAplicat
    };
}
