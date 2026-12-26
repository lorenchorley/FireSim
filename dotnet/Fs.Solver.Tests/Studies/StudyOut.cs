// Studies: runs that write a table and do not judge it. They run only when FS_STUDY_OUT names a folder.
using System.Globalization;
using System.Text;

namespace Fs.Solver.Tests.Studies;

internal static class StudyOut
{
    /// <summary>The folder for the tables; the test ends as inconclusive without one.</summary>
    public static string Folder()
    {
        if (Environment.GetEnvironmentVariable("FS_STUDY_OUT") is not { Length: > 0 } root) Assert.Inconclusive("A study: set FS_STUDY_OUT to a folder.");
        string folder = Environment.GetEnvironmentVariable("FS_STUDY_OUT")!;
        Directory.CreateDirectory(folder);
        return folder;
    }

    /// <summary>Runs only the rows that FS_STUDY_ONLY names (separated by ;), so that a long study fits in several jobs. All of them without it.</summary>
    public static void Only(string row)
    {
        if (Environment.GetEnvironmentVariable("FS_STUDY_ONLY") is { Length: > 0 } only && !only.Split(';').Contains(row)) Assert.Inconclusive($"{row} is not in FS_STUDY_ONLY.");
    }

    public static void Write(string name, IEnumerable<string> lines) =>
        File.WriteAllText(Path.Combine(Folder(), name), string.Join('\n', lines) + "\n", new UTF8Encoding(false));

    public static string N(double v, string format = "0.####") => v.ToString(format, CultureInfo.InvariantCulture);

    /// <summary>A file of the repository's studies folder.</summary>
    public static string StudyFile(params string[] path)
    {
        for (DirectoryInfo? d = new(AppContext.BaseDirectory); d != null; d = d.Parent)
        {
            string f = Path.Combine([d.FullName, "studies", .. path]);
            if (File.Exists(f)) return f;
        }
        throw new FileNotFoundException(string.Join('/', path));
    }
}
