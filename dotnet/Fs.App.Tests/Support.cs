global using Fs.App;
global using Fs.App.Contracts;
global using Fs.App.Core;
global using Fs.App.Mock;
global using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Fs.App.Tests;

internal static class Repo
{
    /// <summary>A file of the repository, found by walking up from the test binaries.</summary>
    public static string Read(string relative)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var path = Path.Combine(dir.FullName, relative);
            if (File.Exists(path)) return File.ReadAllText(path);
        }

        throw new FileNotFoundException(relative);
    }
}

internal sealed class FixedClock(DateTimeOffset now) : IClock
{
    public DateTimeOffset UtcNow => now;
}
