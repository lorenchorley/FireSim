// What the desktop application gives the screen: where surfaces are kept, the depth network, and the `claude` program. A shell
// that does not register this has no "cliffs from photos": the phone and a plain web page never do.
using Fs.App.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace Fs.Cliffs.App;

/// <summary>The surfaces on the disk, one for each area.</summary>
public interface ICliffStore
{
    byte[]? Load(string area);
    void Save(string area, byte[] file);
    void Remove(string area);
}

public interface ICliffShell
{
    ICliffStore Store { get; }
    /// <summary>The reader of photos, or null when the program for it is not on this computer.</summary>
    IPhotoReader? Reader();
    /// <summary>The depth network when its files are here, else null. The caller disposes it.</summary>
    IDepthNetwork? Network();
    /// <summary>What fetching the network would take, or null when there is nothing to fetch.</summary>
    DownloadQuestion? NetworkOffer();
    /// <summary>Fetches it after <paramref name="agree"/> has said yes.</summary>
    Task FetchNetwork(Func<DownloadQuestion, Task<bool>> agree, IProgress<double> progress, CancellationToken stop);
}

public sealed class FolderCliffStore(string folder) : ICliffStore
{
    private string PathOf(string area) => Path.Combine(folder, string.Concat(area.Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' ? c : '_')) + CliffFile.Extension);

    public byte[]? Load(string area) => File.Exists(PathOf(area)) ? File.ReadAllBytes(PathOf(area)) : null;

    public void Save(string area, byte[] file)
    {
        Directory.CreateDirectory(folder);
        var part = PathOf(area) + ".part";
        File.WriteAllBytes(part, file);
        File.Move(part, PathOf(area), true);
    }

    public void Remove(string area) => File.Delete(PathOf(area));
}

public sealed class DesktopCliffShell(string dataFolder) : ICliffShell
{
    private static readonly HttpClient Http = new();
    private readonly ModelStore _models = new(Path.Combine(dataFolder, "models"), Http);

    public ICliffStore Store { get; } = new FolderCliffStore(Path.Combine(dataFolder, "cliffs"));

    public IPhotoReader? Reader() => ClaudeOptions.FindProgram() is { } program ? new ClaudeReader(new(program)) : null;

    public IDepthNetwork? Network() => _models.Find(DepthModel.Default) is { } path ? new OnnxDepthNetwork(DepthModel.Default, path) : null;

    public DownloadQuestion? NetworkOffer()
    {
        var m = DepthModel.Default;
        return _models.Find(m) is null ? new(m.Id, m.Licence, m.TotalBytes, m.Files[0].Source.Host, [.. m.Files.Select(f => f.Source)]) : null;
    }

    public Task FetchNetwork(Func<DownloadQuestion, Task<bool>> agree, IProgress<double> progress, CancellationToken stop) =>
        _models.GetAsync(DepthModel.Default, agree, progress, stop);
}

public sealed class CliffFeature : ICliffFeature
{
    public Type Panel => typeof(CliffPanel);
}

public static class CliffServices
{
    /// <summary>Adds "cliffs from photos" to a desktop application. On a phone or in a browser it adds nothing.</summary>
    public static IServiceCollection AddDesktopCliffs(this IServiceCollection services, string dataFolder)
    {
        if (OperatingSystem.IsAndroid() || OperatingSystem.IsIOS() || OperatingSystem.IsBrowser()) return services;
        services.AddSingleton<ICliffShell>(new DesktopCliffShell(dataFolder));
        services.AddSingleton<ICliffFeature, CliffFeature>();
        return services;
    }
}
