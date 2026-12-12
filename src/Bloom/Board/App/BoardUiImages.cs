using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Board.A2ui;
using Bloom.Board.Core;
using Bloom.Board.Mcp;
using Bloom.Core;

namespace Bloom.Board.App;

/// The pictures of the surfaces one board_ui call writes. Each picture URL the surface shows (an Image's url, a Video's
/// poster, after bindings and templates resolve) is fetched once by this PC through BoardWebImageFetcher's guard (HTTPS
/// on 443, public addresses, 3 redirects, 20 MB, PNG, JPEG, GIF or WebP) or decoded from a base64 data: URL of those four
/// kinds, and stored as a board asset: the table maps the URL to the asset's file name. The renderer and the share's
/// guests show only what the table lists and never open a URL themselves. A picture that fails stays out of the table
/// (an empty frame) and is listed in Errors for the agent. One instance per call.
internal sealed class BoardUiImages
{
    /// Downloads in one call; data: URLs do not count.
    public const int MaxFetches = BoardMcpPolicy.MaxWebImagesPerCall;

    /// How much of a URL an error repeats (a data: URL can be long).
    private const int MaxUrlInError = 120;

    private const string DataScheme = "data:";
    private const string HttpsScheme = "https:";
    private const string Base64Marker = ";base64";

    /// The components whose resolved property is a picture to show.
    private static readonly (string Type, string Property)[] Pictures = [("Image", "url"), ("Video", "posterUrl")];

    private readonly string boardDir;
    private readonly BoardImageDownloader download;
    private readonly Dictionary<string, string?> done = new(StringComparer.Ordinal); // URL → asset name; null: it failed
    private int fetches;

    public BoardUiImages(string boardDir, BoardImageDownloader download)
    {
        ArgumentException.ThrowIfNullOrEmpty(boardDir);
        ArgumentNullException.ThrowIfNull(download);
        this.boardDir = boardDir;
        this.download = download;
    }

    public List<BoardMcpUiImageError> Errors { get; } = [];

    /// The picture table for `state`: what `kept` (the surface's table so far) has for a URL still shown, else fetched now.
    public async Task<Dictionary<string, string>> TableAsync(A2uiSurfaceState state, IReadOnlyDictionary<string, string>? kept, A2uiCatalogSet catalogs, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(state);
        var table = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string url in UrlsOf(state, catalogs))
        {
            if (A2uiJson.IsForbiddenKey(url)) continue; // never a key of the table: a guest's viewer reads it as a JS object
            if (kept is not null && kept.TryGetValue(url, out var name) && BoardAssets.IsAssetName(name) && File.Exists(Path.Combine(BoardAssets.AssetsDir(boardDir), name)))
            {
                table[url] = name;
                continue;
            }
            if (await AssetAsync(state.SurfaceId, url, ct).ConfigureAwait(false) is { } asset) table[url] = asset;
        }
        return table;
    }

    /// The picture URLs the surface shows, each once, as the tree resolved them.
    public static List<string> UrlsOf(A2uiSurfaceState state, A2uiCatalogSet catalogs)
    {
        ArgumentNullException.ThrowIfNull(state);
        var urls = new List<string>();
        foreach (var node in state.Resolve(catalogs).Nodes)
        {
            foreach (var (type, property) in Pictures)
            {
                if (node.Type == type && A2uiJson.AsString(node.Props[property]) is { Length: > 0 } url && !urls.Contains(url)) urls.Add(url);
            }
        }
        return urls;
    }

    /// `bytes` stored in the board's assets under their SHA-256 (once) → the asset's file name. Throws BoardMcpException
    /// for what is not a PNG, JPEG, GIF or WebP of a safe size.
    public static string Save(string boardDir, byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        if (bytes.LongLength > BoardWebImageFetcher.MaxWebImageBytes) throw new BoardMcpException("The picture is larger than 20 MB.");
        string ext = BoardWebImageFetcher.SniffImageExtension(bytes) ?? throw new BoardMcpException("The picture is not a PNG, JPEG, GIF or WebP image.");
        if (!BoardWebImageFetcher.TryReadSafeDimensions(bytes, ext, out _, out _)) throw new BoardMcpException("The picture's size is invalid or too large.");
        string sha = Convert.ToHexStringLower(SHA256.HashData(bytes));
        string file = BoardAssets.AssetPath(boardDir, sha, ext);
        if (!File.Exists(file))
        {
            Directory.CreateDirectory(BoardAssets.AssetsDir(boardDir));
            AtomicFile.WriteBytes(file, bytes, durable: false);
        }
        return BoardAssets.AssetName(sha, ext);
    }

    private async Task<string?> AssetAsync(string surfaceId, string url, CancellationToken ct)
    {
        if (done.TryGetValue(url, out var known)) return known; // a failure is reported once
        string? name = null;
        try
        {
            if (url.StartsWith(DataScheme, StringComparison.OrdinalIgnoreCase)) name = Save(boardDir, Decode(url));
            else if (!url.StartsWith(HttpsScheme, StringComparison.OrdinalIgnoreCase)) throw new BoardMcpException("Only https and data: pictures are shown.");
            else
            {
                if (fetches >= MaxFetches) throw new BoardMcpException($"More than {MaxFetches} pictures to fetch in one call.");
                fetches++;
                var (bytes, sniffed) = await download(url, ct).ConfigureAwait(false);
                if (!string.Equals(BoardWebImageFetcher.SniffImageExtension(bytes), sniffed, StringComparison.Ordinal))
                    throw new BoardMcpException("The URL did not return a PNG, JPEG, GIF or WebP image.");
                name = Save(boardDir, bytes);
            }
        }
        catch (BoardMcpException e)
        {
            Errors.Add(new BoardMcpUiImageError(surfaceId, Short(url), e.Message));
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            Log.Error("board ui picture", e); // its message may name this PC's network: logged, not sent
            Errors.Add(new BoardMcpUiImageError(surfaceId, Short(url), "The picture could not be fetched."));
        }
        done[url] = name;
        return name;
    }

    /// A base64 data: URL's bytes.
    private static byte[] Decode(string url)
    {
        int comma = url.IndexOf(',', StringComparison.Ordinal);
        if (comma < 0 || !url.AsSpan(0, comma).EndsWith(Base64Marker, StringComparison.OrdinalIgnoreCase))
            throw new BoardMcpException("A data: picture must be base64.");
        try
        {
            return Convert.FromBase64String(url[(comma + 1)..]);
        }
        catch (FormatException)
        {
            throw new BoardMcpException("A data: picture is not valid base64.");
        }
    }

    private static string Short(string url) => BoardAiCoordinator.Clip(url, MaxUrlInError);
}
