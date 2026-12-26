// The test host of the screens: ASP.NET Core with interactive server components, on 127.0.0.1 only.
//   --public=DIR   the demo data of the application (default: public/ of the repository)
//   --cache=DIR    keep downloads in this folder (default: in memory, gone when the host stops)
using Fs.App;
using Fs.Scenario.Data;
using Fs.Web.Components;

var builder = WebApplication.CreateBuilder(args);
var port = builder.Configuration.GetValue("port", 4180);
builder.WebHost.UseUrls($"http://127.0.0.1:{port}");
builder.WebHost.UseStaticWebAssets(); // the files of Fs.App and Fs.Map, also outside the Development environment
// Test host only, never shipped: in the test browser the 3-D picture is drawn by software, and the page can stand still for
// 80 to 90 s. With the 30 s of SignalR the connection was dropped and the console said so. App.razor gives the page the same 3 min.
builder.Services.AddRazorComponents().AddInteractiveServerComponents()
    .AddHubOptions(o => o.ClientTimeoutInterval = TimeSpan.FromMinutes(3));
builder.Services.AddFireSimApp();
var data = Path.GetFullPath(builder.Configuration["public"] ?? Path.Combine(builder.Environment.ContentRootPath, "..", "..", "public"));
Assets.SetNodePublicDir(data);
Cache.SetCacheFolder(builder.Configuration["cache"]);
var store = new Fs.Web.TestStore(Cache.OpenCache());
Cache.SetDefaultCache(store);
builder.Services.AddScoped(s => Fs.Web.ShortLinkScript.For(s.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>())!);
builder.Services.AddSingleton<Fs.Web.RunShelf>(); // the pages under /dev/

var app = builder.Build();
app.UseAntiforgery();
app.MapStaticAssets();
Fs.Web.TestDoors.MapTestDoors(app, store);
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
app.Run();
