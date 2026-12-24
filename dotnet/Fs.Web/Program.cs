// The test host of the screens: ASP.NET Core with interactive server components, on 127.0.0.1 only.
using Fs.App;
using Fs.Web.Components;

var builder = WebApplication.CreateBuilder(args);
var port = builder.Configuration.GetValue("port", 4180);
builder.WebHost.UseUrls($"http://127.0.0.1:{port}");
builder.WebHost.UseStaticWebAssets(); // the files of Fs.App and Fs.Map, also outside the Development environment
builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddFireSimApp();
builder.Services.AddSingleton<Fs.Web.RunShelf>(); // the pages under /dev/

var app = builder.Build();
app.UseAntiforgery();
app.MapStaticAssets();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
app.Run();
