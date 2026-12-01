using CampusBooking.Infrastructure.DTOs;

namespace CampusBooking.Infrastructure.Services;

public interface IAdminService
{
    Task<IReadOnlyList<BlocajDto>> GetBlocajeAsync(
        int? terenId = null,
        DateTime? from = null,
        DateTime? to = null,
        CancellationToken ct = default);

    Task<CreateBlocajResult> CreateBlocajAsync(
        int terenId,
        int adminId,
        CreateBlocajRequest req,
        CancellationToken ct = default);

    Task<bool> DeleteBlocajAsync(
        int blocajId,
        CancellationToken ct = default);

    Task<(bool Found, string? ErrorMessage, AdminTerenDto? Teren)> UpdateTerenAsync(
        int terenId,
        UpdateTerenRequest req,
        CancellationToken ct = default);
}