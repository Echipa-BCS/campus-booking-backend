namespace CampusBooking.Infrastructure.DTOs;

public class CreateBlocajRequest
{
    public DateTime DataStart { get; set; }
    public DateTime DataEnd { get; set; }
    public string Motiv { get; set; } = string.Empty;
    public bool ForceCancelExisting { get; set; } = false;
}

public class BlocajDto
{
    public int Id { get; set; }
    public int TerenId { get; set; }
    public string TerenNume { get; set; } = string.Empty;
    public int ComplexId { get; set; }
    public string ComplexNume { get; set; } = string.Empty;
    public DateTime DataStart { get; set; }
    public DateTime DataEnd { get; set; }
    public string Motiv { get; set; } = string.Empty;
    public int CreatedByAdminId { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class AffectedRezervareDto
{
    public int Id { get; set; }
    public string CodRezervare { get; set; } = string.Empty;
    public int UtilizatorId { get; set; }
    public string UtilizatorNume { get; set; } = string.Empty;
    public string UtilizatorEmail { get; set; } = string.Empty;
    public DateTime DataStart { get; set; }
    public DateTime DataEnd { get; set; }
    public string Stare { get; set; } = string.Empty;
    public decimal PretTotal { get; set; }
}

public class CreateBlocajResult
{
    public bool Success { get; set; }
    public int StatusCode { get; set; }
    public string? ErrorMessage { get; set; }
    public BlocajDto? Blocaj { get; set; }
    public IReadOnlyList<AffectedRezervareDto>? AffectedReservations { get; set; }
    public int CancelledReservationsCount { get; set; }
}

public class UpdateTerenRequest
{
    public decimal? TarifOrarStandard { get; set; }
    public int? DurataMinimaOre { get; set; }
    public bool? EsteAcoperit { get; set; }
}

public class AdminTerenDto
{
    public int Id { get; set; }
    public int ComplexId { get; set; }
    public string ComplexNume { get; set; } = string.Empty;
    public string Nume { get; set; } = string.Empty;
    public string TipSport { get; set; } = string.Empty;
    public bool EsteAcoperit { get; set; }
    public decimal TarifOrarStandard { get; set; }
    public int DurataMinimaOre { get; set; }
}

// =========================================================================
// BCS-24: Administrare Rezervări & Echipamente
// =========================================================================

public class AdminRezervareDto
{
    public int Id { get; set; }
    public string CodRezervare { get; set; } = string.Empty;
    public int UtilizatorId { get; set; }
    public string UtilizatorNume { get; set; } = string.Empty;
    public string UtilizatorEmail { get; set; } = string.Empty;
    public string? UtilizatorTelefon { get; set; }
    public int TerenId { get; set; }
    public string TerenNume { get; set; } = string.Empty;
    public string TipSport { get; set; } = string.Empty;
    public int ComplexId { get; set; }
    public string ComplexNume { get; set; } = string.Empty;
    public DateTime DataStart { get; set; }
    public DateTime DataEnd { get; set; }
    public DateTime? DataExpirareBlocaj { get; set; }
    public decimal PretTotal { get; set; }
    public decimal DiscountAplicat { get; set; }
    public string Stare { get; set; } = string.Empty;
    public List<RezervareEchipamentResponse> Echipamente { get; set; } = new();
}

public class PagedRezervariResponse
{
    public IReadOnlyList<AdminRezervareDto> Items { get; set; } = Array.Empty<AdminRezervareDto>();
    public int TotalCount { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
    public int TotalPages { get; set; }
}

public class UpdateRezervareStatusRequest
{
    public string Stare { get; set; } = string.Empty;
}

public class AdminRezervareActionResponse
{
    public string Message { get; set; } = string.Empty;
    public int Id { get; set; }
    public string Stare { get; set; } = string.Empty;
}

public class AdminEchipamentDto
{
    public int Id { get; set; }
    public int ComplexId { get; set; }
    public string ComplexNume { get; set; } = string.Empty;
    public string Denumire { get; set; } = string.Empty;
    public string TipSport { get; set; } = string.Empty;
    public int StocTotal { get; set; }
    public decimal TarifInchirierePerOra { get; set; }
}

public class CreateEchipamentRequest
{
    public int ComplexId { get; set; }
    public string Denumire { get; set; } = string.Empty;
    public string TipSport { get; set; } = string.Empty;
    public int StocTotal { get; set; }
    public decimal TarifInchirierePerOra { get; set; }
}

public class UpdateEchipamentRequest
{
    public string? Denumire { get; set; }
    public string? TipSport { get; set; }
    public int? StocTotal { get; set; }
    public decimal? TarifInchirierePerOra { get; set; }
}