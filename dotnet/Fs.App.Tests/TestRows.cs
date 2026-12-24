// The display name of a data row: its first value says which case it is.
using System.Reflection;

namespace Fs.App.Tests;

public static class TestRows
{
    public static string Name(MethodInfo method, object?[] data)
    {
        var first = data[0]?.ToString() ?? "";
        return $"{method.Name}: {(first.Length > 60 ? first[..60] : first)}";
    }
}
