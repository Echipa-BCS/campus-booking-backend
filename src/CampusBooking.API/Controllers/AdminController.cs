using CampusBooking.Infrastructure.DTOs;
using CampusBooking.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace CampusBooking.API.Controllers;

/// <summary>
/// Endpoint-uri administrative pentru gestionarea terenurilor și a intervalelor de indisponibilitate.
/// </summary>
[ApiController]
[Route("api/admin")]
[Authorize(Roles = "ADMIN")]
[Produces("application/json")]
public class AdminController : ControllerBase
{
    private readonly IAdminService _adminService;

    public AdminController(IAdminService adminService)
    {
        _adminService = adminService;
    }

    /// <summary>
    /// Returnează lista intervalelor blocate (TerenIndisponibil), filtrabile după teren și interval de timp.
    /// </summary>
    [HttpGet("terenuri/blocaje")]
    [ProducesResponseType(typeof(IReadOnlyList<BlocajDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetBlocaje(
        [FromQuery] int? terenId = null,
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null,
        CancellationToken ct = default)
    {
        var blocaje = await _adminService.GetBlocajeAsync(terenId, from, to, ct);
        return Ok(blocaje);
    }

    /// <summary>
    /// Creează o blocare pe un interval orar pentru un teren.
    /// Dacă există rezervări active suprapuse și forceCancelExisting este false, returnează 409 Conflict cu lista acestora.
    /// </summary>
    [HttpPost("terenuri/{terenId:int}/blocaj")]
    [ProducesResponseType(typeof(BlocajDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateBlocaj(
        int terenId,
        [FromBody] CreateBlocajRequest req,
        CancellationToken ct = default)
    {
        var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (userIdClaim is null || !int.TryParse(userIdClaim, out var adminId))
        {
            return Unauthorized(new { error = "Token invalid sau expirat." });
        }

        var result = await _adminService.CreateBlocajAsync(terenId, adminId, req, ct);

        return result.StatusCode switch
        {
            201 => StatusCode(StatusCodes.Status201Created, new
            {
                blocaj = result.Blocaj,
                cancelledReservationsCount = result.CancelledReservationsCount
            }),
            400 => BadRequest(new { error = result.ErrorMessage }),
            401 => Unauthorized(new { error = result.ErrorMessage }),
            404 => NotFound(new { error = result.ErrorMessage }),
            409 => Conflict(new
            {
                error = result.ErrorMessage,
                affectedReservations = result.AffectedReservations
            }),
            _ => BadRequest(new { error = result.ErrorMessage })
        };
    }

    /// <summary>
    /// Șterge o blocare existentă a unui teren.
    /// </summary>
    [HttpDelete("terenuri/blocaje/{blocajId:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteBlocaj(
        int blocajId,
        CancellationToken ct = default)
    {
        var deleted = await _adminService.DeleteBlocajAsync(blocajId, ct);
        if (!deleted)
        {
            return NotFound(new { error = "Blocarea nu a fost găsită." });
        }

        return NoContent();
    }

    /// <summary>
    /// Actualizează proprietățile unui teren (tarif orar, durată minimă, acoperit).
    /// </summary>
    [HttpPut("terenuri/{terenId:int}")]
    [ProducesResponseType(typeof(AdminTerenDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateTeren(
        int terenId,
        [FromBody] UpdateTerenRequest req,
        CancellationToken ct = default)
    {
        var (found, errorMessage, teren) = await _adminService.UpdateTerenAsync(terenId, req, ct);

        if (!found)
        {
            return NotFound(new { error = errorMessage });
        }

        if (errorMessage is not null)
        {
            return BadRequest(new { error = errorMessage });
        }

        return Ok(teren);
    }
}