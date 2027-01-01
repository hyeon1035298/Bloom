using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using Bloom.Core;

namespace Bloom.Lab;

/// A taste canvas's pieces as the gate last shot them: each template of index.html in its order, with its name and the
/// picture of it alone from the latest round that has shots (rounds\rNN\check\<id>.png, TasteChecker.ItemScale times
/// the canvas's pixels). A piece the gate never shot is left out; no canvas or no shots: none.
internal static class TastePieces
{
    private static readonly Regex Template = new(@"<template\b([^>]*)>", RegexOptions.IgnoreCase);
    private static readonly Regex Attribute = new(@"\b(id|data-name)\s*=\s*""([^""]*)""", RegexOptions.IgnoreCase);

    public static List<TastePiece> Read(LabSession s)
    {
        ArgumentNullException.ThrowIfNull(s);
        try
        {
            string canvas = TasteFiles.Canvas(s);
            if (!File.Exists(canvas)) return [];
            var pieces = new List<(string Id, string Name)>();
            foreach (Match m in Template.Matches(File.ReadAllText(canvas)))
            {
                string id = "", name = "";
                foreach (Match a in Attribute.Matches(m.Groups[1].Value))
                {
                    if (a.Groups[1].Value.Equals("id", StringComparison.OrdinalIgnoreCase)) id = a.Groups[2].Value;
                    else name = WebUtility.HtmlDecode(a.Groups[2].Value).Trim();
                }
                if (id.Length > 0) pieces.Add((id, name.Length > 0 ? name : id));
            }
            if (pieces.Count == 0 || LatestShots(s) is not { } check) return [];
            return pieces.Select(p => new TastePiece(p.Id, p.Name, Path.Combine(check, TasteChecker.ShotName(p.Id))))
                .Where(p => File.Exists(p.Shot)).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("taste pieces", e);
            return [];
        }
    }

    /// The check folder of the highest round that has a shot in it, passing over one marked as unfinished.
    private static string? LatestShots(LabSession s)
    {
        string rounds = Path.Combine(s.Folder, LabStore.RoundsDir);
        if (!Directory.Exists(rounds)) return null;
        return Directory.GetDirectories(rounds)
            .Select(d => (Dir: d, Round: RoundOf(Path.GetFileName(d))))
            .Where(r => r.Round >= 0)
            .OrderByDescending(r => r.Round)
            .Select(r => Path.Combine(r.Dir, TasteFiles.CheckDir))
            .FirstOrDefault(c => Directory.Exists(c) && !File.Exists(Path.Combine(c, TasteFiles.UnfinishedMark)) && Directory.EnumerateFiles(c, "*.png").Any());
    }

    /// "r07" → 7; anything else → -1.
    private static int RoundOf(string name) =>
        name.Length > 1 && name[0] == 'r' && int.TryParse(name.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : -1;
}
