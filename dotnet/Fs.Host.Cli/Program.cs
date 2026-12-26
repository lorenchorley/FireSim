// `npm run desktop` of the TypeScript: the flags of desktop/cli.ts, plus --dist for the built app.
using Fs.Host;

var rest = new List<string>();
var dist = Path.Join(AppContext.BaseDirectory, "dist");
for (var i = 0; i < args.Length; i++)
{
    if (args[i] == "--dist" && i + 1 < args.Length) dist = Path.GetFullPath(args[++i]);
    else if (args[i].StartsWith("--dist=", StringComparison.Ordinal)) dist = Path.GetFullPath(args[i]["--dist=".Length..]);
    else rest.Add(args[i]);
}

return await HostCommand.RunAsync(rest, new MainEnvironment { DistDir = dist, Engine = SimEngineCore.Create() });
