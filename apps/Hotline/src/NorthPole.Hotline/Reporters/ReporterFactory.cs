using NorthPole.Hotline.Messaging.Abstractions;

namespace NorthPole.Hotline.Reporters;

/// <summary>
/// Creates reporters with the fixed reporter ID patterns. The patterns make a reporter table
/// unnecessary: the ID says which city, household, or child the reporter belongs to.
/// </summary>
public static class ReporterFactory
{
    public const int ScoutElvesPerCity = 10;

    public const int TeachersPerCity = 40;

    public const int ParentsPerHousehold = 2;

    public const int GrandparentsPerHousehold = 4;

    /// <summary>Creates Scout Elf <c>ELF-{CityId}-{number}</c>, where number is 1 to 10.</summary>
    public static Reporter CreateScoutElf(Guid cityId, int number) =>
        Create(ReporterType.ScoutElf, "ELF", cityId, number, ScoutElvesPerCity);

    /// <summary>Creates teacher <c>TCH-{CityId}-{number}</c>, where number is 1 to 40.</summary>
    public static Reporter CreateTeacher(Guid cityId, int number) =>
        Create(ReporterType.Teacher, "TCH", cityId, number, TeachersPerCity);

    /// <summary>Creates parent <c>PAR-{HouseholdId}-{number}</c>, where number is 1 or 2.</summary>
    public static Reporter CreateParent(Guid householdId, int number) =>
        Create(ReporterType.Parent, "PAR", householdId, number, ParentsPerHousehold);

    /// <summary>Creates grandparent <c>GPA-{HouseholdId}-{number}</c>, where number is 1 to 4.</summary>
    public static Reporter CreateGrandparent(Guid householdId, int number) =>
        Create(ReporterType.Grandparent, "GPA", householdId, number, GrandparentsPerHousehold);

    /// <summary>Creates sibling <c>SIB-{ChildId}</c> from the reporting child's own ID.</summary>
    public static Reporter CreateSibling(Guid reporterChildId) =>
        new()
        {
            Type = ReporterType.Sibling,
            Id = $"SIB-{reporterChildId}",
            ChildId = reporterChildId,
        };

    /// <summary>Creates self-reporter <c>SELF-{ChildId}</c>.</summary>
    public static Reporter CreateSelf(Guid childId) =>
        new()
        {
            Type = ReporterType.Self,
            Id = $"SELF-{childId}",
            ChildId = childId,
        };

    private static Reporter Create(ReporterType type, string prefix, Guid ownerId, int number, int maxNumber)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(number, maxNumber);

        return new Reporter
        {
            Type = type,
            Id = $"{prefix}-{ownerId}-{number}",
        };
    }
}
