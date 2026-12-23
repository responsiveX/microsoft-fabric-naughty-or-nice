using System.ComponentModel.DataAnnotations;

namespace NorthPole.Hotline;

/// <summary>Settings for the bubble flip scenario (<c>Hotline__BubbleFlip__*</c>).</summary>
public sealed class BubbleFlipOptions
{
    [Range(0, 1_440)]
    public int FlipBackDelayMinutes { get; set; } = 2;
}
