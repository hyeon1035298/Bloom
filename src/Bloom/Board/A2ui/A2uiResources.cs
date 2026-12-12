using System.IO;
using System.IO.Compression;
using System.Text.Json.Nodes;

namespace Bloom.Board.A2ui;

/// The catalogs and the icon table built into the dll (Bloom.csproj, Board\A2ui\Catalogs). They go in gzipped; a build
/// without that step puts them in as they are, so the first two bytes decide (1F 8B is gzip). Read on each call: the
/// caller keeps what it reads for as long as it needs it.
internal static class A2uiResources
{
    public const string BasicCatalog = "basic-v1.catalog";
    public const string BoardCatalog = "bloom-board-v1.catalog";
    public const string Icons = "icons";

    /// The JSON file `name` (without ".json") from Board\A2ui\Catalogs.
    public static JsonObject Read(string name)
    {
        string logicalName = "Bloom.Board.A2ui.Catalogs." + name + ".json";
        using var stream = typeof(A2uiResources).Assembly.GetManifestResourceStream(logicalName)
            ?? throw new FileNotFoundException("The build has no embedded " + logicalName + ".");
        int a = stream.ReadByte(), b = stream.ReadByte();
        stream.Position = 0;
        using Stream body = a == 0x1F && b == 0x8B ? new GZipStream(stream, CompressionMode.Decompress) : stream;
        return JsonNode.Parse(body)!.AsObject();
    }

    /// The basic catalog's icon names mapped to SVG path data (a 24 by 24 box, nonzero fill).
    public static JsonObject IconPaths() => Read(Icons)["icons"]!.AsObject();
}
