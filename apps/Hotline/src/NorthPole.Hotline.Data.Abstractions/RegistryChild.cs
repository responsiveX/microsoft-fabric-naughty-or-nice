namespace NorthPole.Hotline.Data.Abstractions;

/// <summary>A child from the Children's Registry, with the IDs that reporter IDs are built from.</summary>
/// <param name="Id">The child's <c>ChildId</c>.</param>
/// <param name="HouseholdId">The household. Children with the same household are siblings.</param>
/// <param name="CityId">The household's city. Teacher and Scout Elf IDs use it.</param>
public sealed record RegistryChild(Guid Id, Guid HouseholdId, Guid CityId);
