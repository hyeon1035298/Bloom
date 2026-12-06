using System.Collections.Concurrent;
using System.IO;
using System.Reflection;

namespace Bloom.Lab;

/// The instructions an experiment gives the AI: `Assets\Lab\<name>.md`, embedded in the assembly, read once.
internal static class LabPrompts
{
    private static readonly ConcurrentDictionary<string, string> cache = new();

    /// The prompt named `name` (its file name without .md, e.g. "image-prompt").
    public static string Get(string name) => cache.GetOrAdd(name, static n =>
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Bloom.Lab.Prompts." + n + ".md")
            ?? throw new FileNotFoundException("Lab prompt not embedded", n + ".md");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    });
}
