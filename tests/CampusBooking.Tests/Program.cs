using CampusBooking.Infrastructure.Entities;
using CampusBooking.Infrastructure.DTOs;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CampusBooking.Tests;

class Program
{
    static int Main(string[] args)
    {
        Console.WriteLine("========================================");
        Console.WriteLine("Running Unit Tests: Equipment Compatibility & Filtering");
        Console.WriteLine("========================================");

        int failed = 0;

        void Run(string name, Action action)
        {
            try
            {
                action();
                Console.WriteLine($"[PASS] {name}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[FAIL] {name}: {ex.Message}");
                failed++;
            }
        }

        // Setup test data
        var complex1 = new ComplexeSportive { Id = 1, Nume = "Complex 1" };
        var complex2 = new ComplexeSportive { Id = 2, Nume = "Complex 2" };

        var terenFotbalC1 = new Teren { Id = 1, ComplexId = 1, Nume = "Teren Fotbal C1", TipSport = "Fotbal" };
        var terenTenisC1 = new Teren { Id = 2, ComplexId = 1, Nume = "Teren Tenis C1", TipSport = "Tenis" };
        var terenFotbalC2 = new Teren { Id = 3, ComplexId = 2, Nume = "Teren Fotbal C2", TipSport = "Fotbal" };

        var racheteTenis = new Echipament { Id = 1, ComplexId = 1, Denumire = "Racheta tenis", TipSport = "Tenis", StocTotal = 10, TarifInchirierePerOra = 10 };
        var mingiFotbal = new Echipament { Id = 2, ComplexId = 1, Denumire = "Minge fotbal", TipSport = "Fotbal", StocTotal = 15, TarifInchirierePerOra = 5 };
        var vestEchipaFotbal = new Echipament { Id = 3, ComplexId = 1, Denumire = "Veste de echipa", TipSport = "fotbal", StocTotal = 30, TarifInchirierePerOra = 2 };
        var echipamentGeneral = new Echipament { Id = 4, ComplexId = 1, Denumire = "Prosop sportiv", TipSport = "GENERAL", StocTotal = 50, TarifInchirierePerOra = 1 };
        var echipamentAltComplex = new Echipament { Id = 5, ComplexId = 2, Denumire = "Minge fotbal C2", TipSport = "Fotbal", StocTotal = 10, TarifInchirierePerOra = 5 };

        var allEquipment = new List<Echipament> { racheteTenis, mingiFotbal, vestEchipaFotbal, echipamentGeneral, echipamentAltComplex };
        var allCourts = new List<Teren> { terenFotbalC1, terenTenisC1, terenFotbalC2 };

        // Helper simulation of GetEchipamenteAsync logic
        IEnumerable<Echipament> FilterEquipment(int? complexId, int? terenId, string? tipSport)
        {
            var targetComplexId = complexId;
            var targetTipSport = tipSport;

            if (terenId.HasValue)
            {
                var court = allCourts.FirstOrDefault(t => t.Id == terenId.Value);
                if (court != null)
                {
                    targetComplexId = court.ComplexId;
                    targetTipSport = court.TipSport;
                }
            }

            var query = allEquipment.AsEnumerable();

            if (targetComplexId.HasValue)
            {
                query = query.Where(e => e.ComplexId == targetComplexId.Value);
            }

            if (!string.IsNullOrWhiteSpace(targetTipSport))
            {
                query = query.Where(e => string.Equals(e.TipSport, targetTipSport, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(e.TipSport, "GENERAL", StringComparison.OrdinalIgnoreCase));
            }

            return query.OrderBy(e => e.TipSport).ThenBy(e => e.Denumire);
        }

        // Test 1: Validation - Tennis racket on Football court is REJECTED
        Run("Validate_TennisRacket_On_FootballCourt_ShouldBeRejected", () =>
        {
            var (isValid, error) = CompatibilityValidator.ValidateEquipmentCompatibility(terenFotbalC1, racheteTenis);
            if (isValid) throw new Exception("Expected tennis racket on football court to be invalid!");
            if (error != "Acest echipament nu este compatibil cu terenul/sportul selectat.")
                throw new Exception($"Unexpected error message: {error}");
        });

        // Test 2: Validation - Football equipment on Football court is ACCEPTED (case-insensitive)
        Run("Validate_FootballVests_On_FootballCourt_ShouldBeAccepted", () =>
        {
            var (isValid, error) = CompatibilityValidator.ValidateEquipmentCompatibility(terenFotbalC1, vestEchipaFotbal);
            if (!isValid) throw new Exception($"Expected football vests on football court to be valid, got: {error}");
        });

        // Test 3: Validation - General equipment on any court is ACCEPTED
        Run("Validate_GeneralEquipment_On_AnyCourt_ShouldBeAccepted", () =>
        {
            var (isValid, error) = CompatibilityValidator.ValidateEquipmentCompatibility(terenFotbalC1, echipamentGeneral);
            if (!isValid) throw new Exception($"Expected general equipment to be accepted, got: {error}");
        });

        // Test 4: Validation - Equipment from different complex is REJECTED even if sport matches
        Run("Validate_DifferentComplexEquipment_ShouldBeRejected", () =>
        {
            var (isValid, error) = CompatibilityValidator.ValidateEquipmentCompatibility(terenFotbalC1, echipamentAltComplex);
            if (isValid) throw new Exception("Expected equipment from different complex to be invalid!");
            if (error != "Acest echipament nu este compatibil cu terenul/sportul selectat.")
                throw new Exception($"Unexpected error message: {error}");
        });

        // Test 5: Filtering - GetEchipamente with terenId (Football court) returns only Football & GENERAL equipment from that complex
        Run("Filter_By_TerenId_FootballCourt_ExcludesTennisRackets", () =>
        {
            var results = FilterEquipment(null, terenFotbalC1.Id, null).ToList();
            if (results.Any(e => e.Id == racheteTenis.Id))
                throw new Exception("Results should NOT contain tennis rackets for a football court!");
            if (!results.Any(e => e.Id == mingiFotbal.Id))
                throw new Exception("Results should contain football balls!");
            if (!results.Any(e => e.Id == vestEchipaFotbal.Id))
                throw new Exception("Results should contain football vests!");
            if (!results.Any(e => e.Id == echipamentGeneral.Id))
                throw new Exception("Results should contain general equipment!");
            if (results.Any(e => e.ComplexId != terenFotbalC1.ComplexId))
                throw new Exception("Results should NOT contain equipment from other complexes!");
        });

        // Test 6: Filtering - GetEchipamente with complexId only preserves backward compatibility
        Run("Filter_By_ComplexId_Only_ReturnsAllComplexEquipment", () =>
        {
            var results = FilterEquipment(1, null, null).ToList();
            if (results.Count != 4)
                throw new Exception($"Expected 4 items for complex 1, got {results.Count}");
            if (!results.Any(e => e.Id == racheteTenis.Id))
                throw new Exception("Expected tennis rackets to be included when filtering only by complexId");
        });

        // Test 7: Filtering - GetEchipamente with tipSport returns only that sport across complex
        Run("Filter_By_TipSport_Tenis_ReturnsOnlyTennis", () =>
        {
            var results = FilterEquipment(null, null, "Tenis").ToList();
            if (results.Any(e => e.TipSport.Equals("Fotbal", StringComparison.OrdinalIgnoreCase)))
                throw new Exception("Results should not contain football equipment when filtered by Tenis");
            if (!results.Any(e => e.Id == racheteTenis.Id))
                throw new Exception("Expected tennis rackets to be present");
        });

        Console.WriteLine("========================================");
        if (failed == 0)
        {
            Console.WriteLine("ALL 7 UNIT TESTS PASSED SUCCESSFULLY!");
            return 0;
        }
        else
        {
            Console.WriteLine($"{failed} TEST(S) FAILED.");
            return 1;
        }
    }
}
