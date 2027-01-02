// The seams of Fs.App/Contracts for Windows: preferences in a file, the clipboard and the save dialog of Windows.
using System.Text.Json;
using Fs.App;
using Fs.App.Contracts;

namespace Fs.Desktop;

/// <summary>
/// Preferences in one JSON file. The page keeps a copy (localStorage), read only by boot.js, which must know the theme before
/// the first paint and before .NET answers.
/// </summary>
public sealed class FilePreferences : MemoryPreferenceStore
{
    private readonly string _file;
    private Page? _page;

    public FilePreferences(string file)
    {
        _file = file;
        try
        {
            if (!File.Exists(file)) return;
            foreach (var (key, value) in JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file)) ?? []) Values[key] = value;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            Console.Error.WriteLine($"The preferences could not be read, the defaults are used: {e.Message}");
        }
    }

    /// <summary>The page that gets the copy. Its scope is made after this object.</summary>
    public FilePreferences With(Page page)
    {
        _page = page;
        return this;
    }

    public override async Task Load()
    {
        if (_page is null) return;
        foreach (var (key, value) in Values.ToArray()) await _page.Invoke("setPref", key, value);
    }

    public override void Set(string key, string value)
    {
        base.Set(key, value);
        _ = _page?.Invoke("setPref", key, value);
        Save();
    }

    public override void Remove(string key)
    {
        base.Remove(key);
        _ = _page?.Invoke("removePref", key);
        Save();
    }

    private void Save()
    {
        try
        {
            // A program that ends while it writes must not leave half a file.
            var next = _file + ".new";
            File.WriteAllText(next, JsonSerializer.Serialize(Values));
            File.Move(next, _file, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"The preferences could not be saved: {e.Message}");
        }
    }
}

public sealed class WindowsClipboard(MainWindow window) : IClipboardReader
{
    public Task<bool> CopyText(string text) => window.Later(() =>
    {
        try
        {
            Clipboard.SetDataObject(text, copy: true, retryTimes: 5, retryDelay: 50); // another program may hold it for a moment
            return true;
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            return false;
        }
    });

    public Task<ClipboardRead> ReadText() => window.Later(() =>
    {
        try
        {
            return Location.FromClipboard(true, Clipboard.ContainsText() ? Clipboard.GetText() : "");
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            return Location.FromClipboard(false, null);
        }
    });
}

public sealed class WindowsFileSave(MainWindow window) : IFileSave
{
    public async Task Save(string fileName, string mimeType, byte[] content)
    {
        var chosen = await window.Later(() =>
        {
            var extension = Path.GetExtension(fileName).TrimStart('.');
            using var dialog = new SaveFileDialog
            {
                FileName = fileName,
                DefaultExt = extension,
                Filter = extension.Length > 0 ? $"{extension.ToUpperInvariant()} file|*.{extension}|All files|*.*" : "All files|*.*",
            };
            return dialog.ShowDialog(window) == DialogResult.OK ? dialog.FileName : null;
        });
        if (chosen is not null) await File.WriteAllBytesAsync(chosen, content);
    }
}
