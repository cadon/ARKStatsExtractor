using System;
using System.IO;
using ASB.Application;
using ASB.DevHost;
using ASB.Infrastructure;
using ASB.UI.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

// usage: ASB.DevHost [--port 47832] [--data folder] [--samples number of creatures]
var builder = WebApplication.CreateBuilder(args);
var data = builder.Configuration["data"] ?? Path.Combine(Path.GetTempPath(), "ASB.DevHost");
Directory.CreateDirectory(data);

// only this computer has access, because the pages can open files
builder.WebHost.UseUrls("http://127.0.0.1:" + (builder.Configuration["port"] ?? "47832"));
builder.WebHost.UseStaticWebAssets();
builder.Logging.SetMinimumLevel(LogLevel.Warning);
builder.Services.AddRazorComponents().AddInteractiveServerComponents()
    .AddHubOptions(o => o.MaximumReceiveMessageSize = 64 * 1024 * 1024);
builder.Services.AddAsbUi(Path.Combine(data, "preferences.json"));
var desktop = new DevDesktop(data);
builder.Services.AddSingleton<IDesktop>(desktop);
builder.Services.AddSingleton<IGameScreen>(new DevGameScreen(data));

var app = builder.Build();
if (builder.Configuration["samples"] is { } samples && !File.Exists(desktop.DefaultLibraryPath))
    Samples.Create(app.Services.GetRequiredService<LibraryService>(), app.Services.GetRequiredService<PreferencesStore>(), desktop.DefaultLibraryPath, data, int.Parse(samples));

app.UseAntiforgery();
app.MapStaticAssets();
app.MapRazorComponents<Host>().AddInteractiveServerRenderMode();
app.Run();
