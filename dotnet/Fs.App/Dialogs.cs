// The confirmation dialog of src/ui/widgets.ts (confirmDialog) as a service; DialogHost draws what is open.
namespace Fs.App;

public sealed record ConfirmOptions(string Title, string Body, string ConfirmLabel)
{
    public string CancelLabel { get; init; } = "Cancel";
    public bool Danger { get; init; }
    public string TestId { get; init; } = "confirm-dialog";
    /// <summary>Shown instead of <see cref="Body"/> when the text needs more than one paragraph.</summary>
    public Microsoft.AspNetCore.Components.RenderFragment? Content { get; init; }
}

public sealed class OpenDialog(ConfirmOptions options, string titleId)
{
    public ConfirmOptions Options { get; } = options;
    public string TitleId { get; } = titleId;
    internal TaskCompletionSource<bool> Result { get; } = new();
    internal Action Remove { get; set; } = () => { };
}

public sealed class Dialogs(BackStack back)
{
    private readonly List<OpenDialog> _open = [];

    public IReadOnlyList<OpenDialog> Open => _open;

    public event Action? Changed;

    /// <summary>True when confirmed; false on cancel, a tap outside, Escape or Back.</summary>
    public Task<bool> Confirm(ConfirmOptions options)
    {
        var dialog = new OpenDialog(options, Primitives.UniqueId("dlg"));
        _open.Add(dialog);
        var remove = back.Push(new BackLayer("confirm", () => Finish(dialog, false)));
        dialog.Remove = remove;
        Changed?.Invoke();
        return dialog.Result.Task;
    }

    public void Finish(OpenDialog dialog, bool confirmed)
    {
        if (!_open.Remove(dialog)) return;
        dialog.Remove();
        Changed?.Invoke();
        dialog.Result.TrySetResult(confirmed);
    }
}
