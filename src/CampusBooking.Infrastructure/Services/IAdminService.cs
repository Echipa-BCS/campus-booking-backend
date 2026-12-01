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

    // BCS-24: Rezervări
    Task<(bool Success, string? ErrorMessage, PagedRezervariResponse? Data)> GetRezervariAsync(
        string? stare = null,
        int? terenId = null,
        int? complexId = null,
        DateTime? from = null,
        DateTime? to = null,
        string? search = null,
        int page = 1,
        int pageSize = 20,
        CancellationToken ct = default);

    Task<(int StatusCode, string? ErrorMessage, AdminRezervareActionResponse? Data)> CancelRezervareAsync(
        int rezervareId,
        CancellationToken ct = default);

    Task<(int StatusCode, string? ErrorMessage, AdminRezervareActionResponse? Data)> UpdateRezervareStatusAsync(
        int rezervareId,
        string stare,
        CancellationToken ct = default);

    // BCS-24: Echipamente
    Task<IReadOnlyList<AdminEchipamentDto>> GetEchipamenteAsync(
        int? complexId = null,
        CancellationToken ct = default);

    Task<(int StatusCode, string? ErrorMessage, AdminEchipamentDto? Data)> CreateEchipamentAsync(
        CreateEchipamentRequest req,
        CancellationToken ct = default);

    Task<(int StatusCode, string? ErrorMessage, AdminEchipamentDto? Data)> UpdateEchipamentAsync(
        int echipamentId,
        UpdateEchipamentRequest req,
        CancellationToken ct = default);

    Task<(int StatusCode, string? ErrorMessage)> DeleteEchipamentAsync(
        int echipamentId,
        CancellationToken ct = default);
}