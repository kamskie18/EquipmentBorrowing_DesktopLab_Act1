using EquipmentBorrowing.Domain;
using EquipmentBorrowing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EquipmentBorrowing.IntegrationTests;

/// <summary>
/// Deterministic Lab 6 test fixtures: S1-S4 students, E1-E7 equipment,
/// and controlled date D for reproducible scenarios.
///
/// Fixture layout (relative to D):
///   S1: ST-100 Ada,  eligible,  E1 active + E3 returned
///   S2: ST-200 Ben,  ineligible, no active borrowing
///   S3: ST-300 Cara, eligible,  E4 + E5 active
///   S4: ST-400 Dani, eligible,  no borrowings
///
///   E1: EQ-001 Camera     unavailable  (S1 active,  borrowed D-9, expected D-1)
///   E2: EQ-002 Laptop     available
///   E3: EQ-003 Projector  available    (S1 returned D-2, borrowed D-8, expected D+2)
///   E4: EQ-004 Tablet     unavailable  (S3 active,  borrowed D-7, expected D+2)
///   E5: EQ-005 Microphone unavailable  (S3 active,  borrowed D-7, expected D+2)
///   E6: EQ-006 Tripod     available
///   E7: EQ-007 Speaker    available
/// </summary>
public static class Lab6Fixtures
{
    /// <summary>
    /// Documented local calendar date D (resolved to current DateTime.Today so
    /// D+2 and D-k offsets remain valid on any grading date).
    /// </summary>
    public static DateTime D => DateTime.Today;

    public static string DStr => D.ToString("yyyy-MM-dd");
    public static string FutureDate(int days) => D.AddDays(days).ToString("yyyy-MM-dd");
    public static string PastDate(int days) => D.AddDays(-days).ToString("yyyy-MM-dd");

    /// <summary>
    /// Clears all data and seeds the deterministic S1-S4 / E1-E7 fixture set.
    /// Must be called with a fresh context for each test scenario.
    /// </summary>
    public static async Task SeedAsync(EquipmentBorrowingDbContext db)
    {
        // Clear all existing data in correct order (borrowings first due to FKs)
        db.Borrowings.RemoveRange(await db.Borrowings.ToListAsync());
        db.Equipment.RemoveRange(await db.Equipment.ToListAsync());
        db.Students.RemoveRange(await db.Students.ToListAsync());
        await db.SaveChangesAsync();

        // --- Students ---
        var s1 = new Student(0, "ST-100", "Ada", "ada@test.edu", isAllowedToBorrow: true);
        var s2 = new Student(0, "ST-200", "Ben", "ben@test.edu", isAllowedToBorrow: false);
        var s3 = new Student(0, "ST-300", "Cara", "cara@test.edu", isAllowedToBorrow: true);
        var s4 = new Student(0, "ST-400", "Dani", "dani@test.edu", isAllowedToBorrow: true);

        db.Students.AddRange(s1, s2, s3, s4);
        await db.SaveChangesAsync();

        // --- Equipment ---
        var e1 = new Equipment(0, "EQ-001", "Camera", "DSLR Camera", isAvailable: false);
        var e2 = new Equipment(0, "EQ-002", "Laptop", "Windows Laptop", isAvailable: true);
        var e3 = new Equipment(0, "EQ-003", "Projector", "HD Projector", isAvailable: true);
        var e4 = new Equipment(0, "EQ-004", "Tablet", "Android Tablet", isAvailable: false);
        var e5 = new Equipment(0, "EQ-005", "Microphone", "USB Microphone", isAvailable: false);
        var e6 = new Equipment(0, "EQ-006", "Tripod", "Aluminum Tripod", isAvailable: true);
        var e7 = new Equipment(0, "EQ-007", "Speaker", "Bluetooth Speaker", isAvailable: true);

        db.Equipment.AddRange(e1, e2, e3, e4, e5, e6, e7);
        await db.SaveChangesAsync();

        // --- Borrowings ---
        // E1: S1 active, borrowed D-9, expected D-1
        var b1 = new Borrowing(0, s1.Id, e1.Id, D.AddDays(-9), D.AddDays(-1));
        // b1 stays Active by default

        // E3: S1 returned D-2, borrowed D-8, expected D+2
        var b2 = new Borrowing(0, s1.Id, e3.Id, D.AddDays(-8), D.AddDays(2));
        b2.MarkAsReturned(D.AddDays(-2));

        // E4: S3 active, borrowed D-7, expected D+2
        var b3 = new Borrowing(0, s3.Id, e4.Id, D.AddDays(-7), D.AddDays(2));

        // E5: S3 active, borrowed D-7, expected D+2
        var b4 = new Borrowing(0, s3.Id, e5.Id, D.AddDays(-7), D.AddDays(2));

        db.Borrowings.AddRange(b1, b2, b3, b4);
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Returns resolved IDs from the seeded database.
    /// Call after SeedAsync to get actual auto-generated IDs.
    /// </summary>
    public static async Task<FixtureIds> GetIdsAsync(EquipmentBorrowingDbContext db)
    {
        var students = await db.Students
            .OrderBy(s => s.StudentNumber)
            .ToListAsync();
        var equipment = await db.Equipment
            .OrderBy(e => e.EquipmentIdentifier)
            .ToListAsync();
        var borrowings = await db.Borrowings
            .OrderBy(b => b.Id)
            .ToListAsync();

        return new FixtureIds
        {
            S1 = students.First(s => s.StudentNumber == "ST-100").Id,
            S2 = students.First(s => s.StudentNumber == "ST-200").Id,
            S3 = students.First(s => s.StudentNumber == "ST-300").Id,
            S4 = students.First(s => s.StudentNumber == "ST-400").Id,
            E1 = equipment.First(e => e.EquipmentIdentifier == "EQ-001").Id,
            E2 = equipment.First(e => e.EquipmentIdentifier == "EQ-002").Id,
            E3 = equipment.First(e => e.EquipmentIdentifier == "EQ-003").Id,
            E4 = equipment.First(e => e.EquipmentIdentifier == "EQ-004").Id,
            E5 = equipment.First(e => e.EquipmentIdentifier == "EQ-005").Id,
            E6 = equipment.First(e => e.EquipmentIdentifier == "EQ-006").Id,
            E7 = equipment.First(e => e.EquipmentIdentifier == "EQ-007").Id,
            B_S1_E1 = borrowings.First(b => b.StudentId == students.First(s => s.StudentNumber == "ST-100").Id
                && b.EquipmentId == equipment.First(e => e.EquipmentIdentifier == "EQ-001").Id).Id,
            B_S1_E3 = borrowings.First(b => b.StudentId == students.First(s => s.StudentNumber == "ST-100").Id
                && b.EquipmentId == equipment.First(e => e.EquipmentIdentifier == "EQ-003").Id).Id,
            B_S3_E4 = borrowings.First(b => b.StudentId == students.First(s => s.StudentNumber == "ST-300").Id
                && b.EquipmentId == equipment.First(e => e.EquipmentIdentifier == "EQ-004").Id).Id,
            B_S3_E5 = borrowings.First(b => b.StudentId == students.First(s => s.StudentNumber == "ST-300").Id
                && b.EquipmentId == equipment.First(e => e.EquipmentIdentifier == "EQ-005").Id).Id,
        };
    }
}

public class FixtureIds
{
    public int S1 { get; set; }
    public int S2 { get; set; }
    public int S3 { get; set; }
    public int S4 { get; set; }
    public int E1 { get; set; }
    public int E2 { get; set; }
    public int E3 { get; set; }
    public int E4 { get; set; }
    public int E5 { get; set; }
    public int E6 { get; set; }
    public int E7 { get; set; }
    public int B_S1_E1 { get; set; }
    public int B_S1_E3 { get; set; }
    public int B_S3_E4 { get; set; }
    public int B_S3_E5 { get; set; }
}
