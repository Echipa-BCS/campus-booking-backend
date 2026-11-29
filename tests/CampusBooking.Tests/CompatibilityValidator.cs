using CampusBooking.Infrastructure.Entities;
using System;

namespace CampusBooking.Tests;

public static class CompatibilityValidator
{
    public static (bool IsValid, string? ErrorMessage) ValidateEquipmentCompatibility(Teren? teren, Echipament? echipament)
    {
        if (echipament is null)
        {
            return (false, "Echipamentul nu a fost găsit.");
        }

        if (teren is not null)
        {
            var isSportCompatible = string.Equals(echipament.TipSport, "GENERAL", StringComparison.OrdinalIgnoreCase)
                || string.Equals(echipament.TipSport, teren.TipSport, StringComparison.OrdinalIgnoreCase);

            if (echipament.ComplexId != teren.ComplexId || !isSportCompatible)
            {
                return (false, "Acest echipament nu este compatibil cu terenul/sportul selectat.");
            }
        }

        return (true, null);
    }
}
