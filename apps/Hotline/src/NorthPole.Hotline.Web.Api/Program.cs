using Azure.Core;
using Azure.Identity;
using Azure.Monitor.OpenTelemetry.AspNetCore;
using NorthPole.Hotline.Web.Api.Children;
using NorthPole.Hotline.Web.Api.Reports;
using NorthPole.Hotline.Web.Api.Workshop;

var builder = WebApplication.CreateBuilder(args);

// Telemetry goes to Application Insights only when the connection string is set, so a local run
// without it still starts.
if (!string.IsNullOrEmpty(builder.Configuration["APPLICATIONINSIGHTS_CONNECTION_STRING"]))
{
    builder.Services.AddOpenTelemetry().UseAzureMonitor();
}

// In Azure this signs in as the user-assigned identity named by AZURE_CLIENT_ID; locally it uses
// the developer's az login.
builder.Services.AddSingleton<TokenCredential>(new DefaultAzureCredential());

builder.Services
    .AddHotline(builder.Configuration)
    .AddDataSql(builder.Configuration)
    .AddMessagingAzureEventHubs(builder.Configuration);

// WRAP, the Workshop API, runs in the same app. It reads its records from Blob Storage.
builder.Services
    .AddWorkshopRecords()
    .AddDataAzureBlobs(builder.Configuration)
    .AddOptions<WorkshopApiOptions>()
    .Bind(builder.Configuration.GetSection(WorkshopApiOptions.SectionName));

// The pool loader starts first, so the first send usually has children to report on.
builder.Services.AddHostedService<ChildPoolService>();
builder.Services.AddHostedService<BackgroundReportService>();
builder.Services.AddHostedService<ScenarioReportService>();
builder.Services.AddHostedService<WorkshopRecordsService>();

builder.Services.AddProblemDetails();
builder.Services.AddHealthChecks();
builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer((document, _, _) =>
    {
        document.Info.Title = "Ho Ho Hotline and WRAP";
        document.Info.Description =
            "The Ho Ho Hotline control endpoints, and WRAP, the read-only Workshop API.";
        return Task.CompletedTask;
    });
});

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

// The App Service health check calls this.
app.MapHealthChecks("/healthz");
app.MapOpenApi();

// The Swagger page at /swagger shows the document that MapOpenApi serves.
app.UseSwaggerUI(options =>
{
    options.SwaggerEndpoint("/openapi/v1.json", "Ho Ho Hotline and WRAP");
    options.DocumentTitle = "Ho Ho Hotline and WRAP";
});

app.MapHotlineEndpoints();
app.MapWorkshopEndpoints();

await app.RunAsync();
