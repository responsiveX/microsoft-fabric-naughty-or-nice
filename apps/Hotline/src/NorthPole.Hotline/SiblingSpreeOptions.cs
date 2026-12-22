using System.ComponentModel.DataAnnotations;

namespace NorthPole.Hotline;

/// <summary>Settings for the sibling spree scenario (<c>Hotline__SiblingSpree__*</c>).</summary>
public sealed class SiblingSpreeOptions
{
    [Range(1, 10_000)]
    public int ReportCount { get; set; } = 214;

    [Range(0, 1_440)]
    public int DurationMinutes { get; set; } = 20;
}
