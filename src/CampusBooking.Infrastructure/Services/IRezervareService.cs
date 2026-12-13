using System.Collections.Generic;
using CampusBooking.Infrastructure.DTOs;

namespace CampusBooking.Infrastructure.Services;

/// <summary>
/// Defines operations for reserving sports court slots with concurrency-safe temporary locking.
/// </summary>
public interface IRezervareService
{
    /// <summary>
    /// Attempts to temporarily reserve a court for the requested time interval.
    /// </summary>
    /// <param name="req">The reservation request containing user, court, and time interval.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// A tuple where <see cref="IsAvailable"/> indicates whether the slot was free,
    /// <see cref="Reservation"/> holds the created temporary reservation when available,
    /// and <see cref="ErrorMessage"/> describes why the slot is unavailable.
    /// </returns>
    Task<(bool IsAvailable, TemporaryReservationResponse? Reservation, string? ErrorMessage)> ReserveTemporarilyAsync(
        TemporaryReservationRequest req,
        CancellationToken ct = default);

    /// <summary>
    /// Adds equipment to an existing temporary reservation, decrementing equipment stock.
    /// </summary>
    Task<(bool Success, RezervareEchipamentResponse? Equipment, string? ErrorMessage)> AddEchipamentToRezervareAsync(
        int rezervareId,
        int utilizatorId,
        RezervareEchipamentRequest req,
        CancellationToken ct = default);

    /// <summary>
    /// Returns all occupied or temporarily locked slots for a given date (and optional court).
    /// </summary>
    Task<IReadOnlyList<OccupiedSlotDto>> GetOccupiedSlotsAsync(
        DateTime date,
        int? terenId = null,
        CancellationToken ct = default);

    /// <summary>
    /// Returns all available sports equipment items, optionally filtered by complex, court, or sport type.
    /// Returns an empty list when <paramref name="terenId"/> is provided for a non-existent court.
    /// </summary>
    Task<IReadOnlyList<EchipamentDto>> GetEchipamenteAsync(
        int? complexId = null,
        int? terenId = null,
        string? tipSport = null,
        CancellationToken ct = default);
}
