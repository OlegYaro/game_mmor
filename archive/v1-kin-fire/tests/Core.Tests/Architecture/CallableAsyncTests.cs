using System.Text.RegularExpressions;
using Core.Tests.Content;

namespace Core.Tests.Architecture;

/// <summary>
/// No <c>Callable.From</c> gets an async delegate (crash report of 27.11.2026, a new game on a 2048 map): a lambda or method that returns
/// a <see cref="Task"/> binds to <c>Callable.From&lt;TResult&gt;</c>, and when Godot calls it the Task cannot become a Variant —
/// <c>InvalidOperationException</c>, the game closes. A deferred async call is written <c>Callable.From(() =&gt; { _ = RunAsync(); })</c>.
/// </summary>
public sealed partial class CallableAsyncTests
{
    [GeneratedRegex(@"Callable\.From\(\s*(?:async\b|\(\)\s*=>\s*(?:await\s+)?[\w.]*Async\s*\(|[\w.]*Async\s*\))")]
    private static partial Regex AsyncCallable();

    [Fact]
    public void NoCallableIsMadeOfAnAsyncDelegate()
    {
        string game = Path.Combine(TestPaths.Root, "src", "Game");
        string[] found =
        [
            .. Directory.EnumerateFiles(game, "*.cs", SearchOption.AllDirectories)
                .Where(f => !f.Contains(Path.DirectorySeparatorChar + ".godot" + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                .SelectMany(f => File.ReadLines(f).Select((line, i) => (File: f, Line: i + 1, Text: line)))
                .Where(l => AsyncCallable().IsMatch(l.Text))
                .Select(l => $"{Path.GetRelativePath(TestPaths.Root, l.File)}:{l.Line}"),
        ];
        Assert.True(found.Length == 0, "Callable.From with an async delegate (its Task cannot become a Variant): " + string.Join(", ", found));
        Assert.Matches(AsyncCallable(), "Callable.From(() => StartNewAsync(options)).CallDeferred();");
        Assert.DoesNotMatch(AsyncCallable(), "Callable.From(() => { _ = RunAsync(); }).CallDeferred();");
    }
}
