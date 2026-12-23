namespace NorthPole.Hotline.Web.Api.Endpoints;

/// <summary>The child pool size, and when it was loaded (<see langword="null"/> before the first load).</summary>
public sealed record PoolStatus(int ChildCount, DateTimeOffset? Loaded);
