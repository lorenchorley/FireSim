// The data shipped in the application (public/), read from the package: the engine's Assets.SetAssetLoader.
using Fs.Scenario.Data;

namespace Fs.Shell;

public static class BundledFiles
{
    /// <summary>Where public/ lies among the assets of the package. The web view serves the same folder as its root.</summary>
    public const string FOLDER = "wwwroot/";

    /// <param name="open">Opens an asset of the package; throws or gives null when there is none.</param>
    public static AssetLoader Loader(Func<string, Stream?> open) => async (path, signal) =>
    {
        // A path that leaves the folder is no bundled file.
        if (path.Split('/', '\\').Contains("..")) return null;
        try
        {
            using var stream = open(FOLDER + path);
            if (stream is null) return null;
            var bytes = new MemoryStream();
            await stream.CopyToAsync(bytes, signal).ConfigureAwait(false);
            return bytes.ToArray();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    };
}
