using Bookaroo.Core.Ai;
using Bookaroo.Core.Jobs;
using Bookaroo.Core.Pipeline;
using Bookaroo.Core.Sources;
using Bookaroo.Web.Components;
using Microsoft.Extensions.FileProviders;

var builder = WebApplication.CreateBuilder(args);

var options = builder.Configuration.GetSection("Bookaroo").Get<BookarooOptions>() ?? new BookarooOptions();
// Anchor a relative papers directory to the app's content root so it doesn't depend on the launch cwd.
if (!Path.IsPathRooted(options.PapersDirectory))
    options.PapersDirectory = Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, options.PapersDirectory));
builder.Services.AddSingleton(options);

builder.Services.AddHttpClient("bookaroo", client =>
{
    client.Timeout = TimeSpan.FromSeconds(30);
    client.DefaultRequestHeaders.UserAgent.ParseAdd("Bookaroo/0.1");
    client.DefaultRequestHeaders.UserAgent.ParseAdd($"(local-research-tool; {options.ContactEmail})");
});

// One polite front for all free services: per-host soft rate limits + exponential backoff.
builder.Services.AddSingleton(sp =>
    new PoliteHttpClient(sp.GetRequiredService<IHttpClientFactory>().CreateClient("bookaroo")));
builder.Services.AddSingleton<IReadOnlyList<ISourceProvider>>(sp =>
{
    var http = sp.GetRequiredService<PoliteHttpClient>();
    return
    [
        new ArxivProvider(http),
        new WikipediaProvider(http),
        new SemanticScholarProvider(http, options.SemanticScholarApiKey),
        new CrossrefProvider(http, options.ContactEmail),
        new GutenbergProvider(http),
    ];
});
builder.Services.AddSingleton(sp => new SnapshotService(sp.GetRequiredService<PoliteHttpClient>()));
builder.Services.AddSingleton(sp => new UnpaywallResolver(sp.GetRequiredService<PoliteHttpClient>(), options.ContactEmail));
builder.Services.AddSingleton<ChatClientFactory>();
builder.Services.AddSingleton<PaperGenerator>();
builder.Services.AddSingleton<JobManager>();

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.UseAntiforgery();

// Serve generated papers (paper.pdf + reference snapshots) directly from the papers folder.
var papersDir = Path.GetFullPath(options.PapersDirectory);
Directory.CreateDirectory(papersDir);
PaperCatalog.CleanupTempDirectories(papersDir, TimeSpan.FromHours(24));
// Self-heal papers generated before unicode-escape normalization existed.
var repaired = PaperMaintenance.RepairEncodings(papersDir, options.DefaultLanguage);
if (repaired > 0)
    app.Logger.LogInformation("Bookaroo: riparata la codifica di {Count} paper esistenti", repaired);
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(papersDir),
    RequestPath = "/papers",
    ServeUnknownFileTypes = true,
});

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
