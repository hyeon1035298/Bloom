using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Bloom.Core;

namespace Bloom.Lab;

/// The JavaScript that runs inside pages (Lab\Browser\Scripts\*.js, built into the dll). The ones from extract-taste are
/// expressions that evaluate to the result; the others are one function that is called with arguments.
internal static class BrowserScripts
{
    private static readonly ConcurrentDictionary<string, string> Cache = new();

    /// The script file `name` (without .js).
    public static string Load(string name) => Cache.GetOrAdd(name, Read);

    /// An expression that calls the function the script `name` holds, with `args` written as JSON.
    public static string Call(string name, params object?[] args) =>
        "(" + Load(name) + "\n)(" + string.Join(", ", args.Select(a => JsonSerializer.Serialize(a))) + ")";

    private static string Read(string name)
    {
        using var stream = EmbeddedFile.Open("Bloom.Lab.Browser." + name + ".js") ?? throw new FileNotFoundException("Built-in script missing: " + name);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
