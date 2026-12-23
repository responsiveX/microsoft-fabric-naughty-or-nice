namespace NorthPole.Hotline.Web.Api.Endpoints;

/// <summary>The body of <c>PUT /api/background/rate</c>. A missing field keeps its current value.</summary>
public sealed record SetBackgroundRateRequest(int? MinDelayMilliseconds, int? MaxDelayMilliseconds);
