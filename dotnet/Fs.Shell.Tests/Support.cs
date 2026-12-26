global using Fs.App;
global using Fs.App.Contracts;
global using Fs.Solver;
global using Fs.Solver.Core;
global using Fs.Solver.Sim;
global using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Fs.Shell.Tests;

internal static class Repo
{
    /// <summary>A file or folder of the repository, found by walking up from the test binaries.</summary>
    public static string Path(string relative)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var path = System.IO.Path.Combine(dir.FullName, relative);
            if (File.Exists(path) || Directory.Exists(path)) return path;
        }

        throw new FileNotFoundException(relative);
    }

    public static string Read(string relative) => File.ReadAllText(Path(relative));
}

internal sealed class FixedClock(DateTimeOffset now) : IClock
{
    public DateTimeOffset UtcNow => now;
}
