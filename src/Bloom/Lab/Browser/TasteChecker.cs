using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Bloom.Lab;

/// The gate a taste canvas (an index.html of templates, Assets\Lab\taste) passes before it is done: the page-side check
/// finds what reviewers kept finding by eye, then each piece is shot alone at 2x, and the folder is checked for pictures
/// that do not belong. The orchestration of extract-taste's measure.mjs `check` (MIT, Copyright (c) 2026 Julien Thibeaut).
internal static class TasteChecker
{
    private const int CanvasWidth = 1440, ViewportHeight = 900, MinItemWidth = 320;

    /// The pieces' shots are drawn this many times larger than the canvas's pixels.
    public const double ItemScale = 2;
    private const int SoloSettleMs = 900, ResizeSettleMs = 300;

    private static readonly Regex Picture = new(@"\.(png|jpe?g|webp|gif|avif|heic|tiff?|bmp|mp4|mov|webm)$", RegexOptions.IgnoreCase);
    private static readonly Regex OwnSource = new(@"^source\.[a-z0-9]+$", RegexOptions.IgnoreCase);
    private static readonly Regex IgnoresSource = new(@"source\.\*|source\.");
    private static readonly Regex Templates = new(@"<template\b[^>]*\bid=""([^""]+)""[^>]*\bdata-name=""([^""]*)""[^>]*>([\s\S]*?)</template>");
    private static readonly Regex Scripts = new(@"<script\b[^>]*>([\s\S]*?)</script>");
    private static readonly Regex References = new(@"(?:src=|url\()\s*[""']?([^""')\s>]+)|['""]([^'""\s]+\.(?:png|jpe?g|webp|gif|avif))['""]", RegexOptions.IgnoreCase);
    private static readonly Regex Remote = new(@"^(https?:|data:)");
    private static readonly Regex Unsafe = new(@"[^\w.-]");

    public static async Task<TasteCheck> Run(BrowserPage page, string indexHtml, string outDir)
    {
        Directory.CreateDirectory(outDir);
        string file = Path.GetFullPath(indexHtml);
        string url = BrowserUrl.Normalize(file);
        await page.Viewport(CanvasWidth, ViewportHeight);
        await page.Navigate(url + "?check");
        var found = await page.Evaluate(BrowserScripts.Load("check"));
        var problems = Strings(found, "problems");
        var warnings = Strings(found, "warnings");
        string title = found.TryGetProperty("title", out var t) ? t.GetString() ?? "" : "";
        var shots = new List<string>();
        foreach (var item in found.GetProperty("items").EnumerateArray())
        {
            string id = item.GetProperty("id").GetString() ?? "";
            int width = Math.Max((int)item.GetProperty("w").GetDouble(), MinItemWidth);
            await page.Viewport(width, ViewportHeight, scale: ItemScale);
            await page.Navigate($"{url}?solo={Uri.EscapeDataString(id)}");
            await page.Delay(SoloSettleMs);
            var box = await FrameBox(page);
            if (box.Height > ViewportHeight)
            {
                // a tall item gets a viewport as tall as itself, so nothing is cut at the fold
                await page.Viewport(width, (int)box.Height, scale: ItemScale);
                await page.Delay(ResizeSettleMs);
                box = await FrameBox(page);
            }
            string shot = Path.Combine(outDir, ShotName(id));
            await page.Screenshot(shot, box);
            shots.Add(shot);
        }
        var console = page.Errors.Distinct().ToList();
        problems.AddRange(console.Select(e => "Console: " + e));
        FolderProblems(file, problems);
        return new TasteCheck(title, shots.Count, problems, warnings, console, shots);
    }

    /// The file a piece's shot is saved as in the check folder.
    public static string ShotName(string id) => Unsafe.Replace(id, "_") + ".png";

    private static async Task<PageClip> FrameBox(BrowserPage page)
    {
        var r = await page.Evaluate("(() => { const r = document.querySelector('.tc-frame').getBoundingClientRect(); return { x: r.x, y: r.y, width: Math.ceil(r.width), height: Math.ceil(r.height) } })()");
        return new PageClip(r.GetProperty("x").GetDouble(), r.GetProperty("y").GetDouble(), r.GetProperty("width").GetDouble(), r.GetProperty("height").GetDouble());
    }

    private static List<string> Strings(JsonElement o, string name) =>
        o.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array ? list.EnumerateArray().Select(i => i.GetString() ?? "").ToList() : [];

    /// The source may sit beside the canvas as source.<ext>, shown whole in one Source piece only; no other piece uses it or
    /// a crop of it, and no other picture file ships.
    private static void FolderProblems(string indexHtml, List<string> problems)
    {
        string dir = Path.GetDirectoryName(indexHtml)!;
        string html = File.ReadAllText(indexHtml);
        var names = Directory.EnumerateFileSystemEntries(dir).Select(Path.GetFileName).OfType<string>().ToList();
        var extra = names.Where(n => Picture.IsMatch(n) && !OwnSource.IsMatch(n)).ToList();
        bool kept = names.Any(n => OwnSource.IsMatch(n));
        string ignore = Path.Combine(dir, ".gitignore");
        if (kept && !(File.Exists(ignore) && IgnoresSource.IsMatch(File.ReadAllText(ignore))))
            problems.Add("Add a .gitignore beside the canvas with “source.*”: the source is someone else’s work, kept for comparison, never committed.");
        if (extra.Count > 0)
            problems.Add($"Picture files beside the canvas ({string.Join(", ", extra)}): crops and other pictures stay in <tmp>; every picture in a piece is drawn.");
        foreach (Match m in Templates.Matches(html))
        {
            var refs = Used(m.Groups[3].Value);
            if (refs.Count > 0 && !Regex.IsMatch(m.Groups[2].Value, @"^Source\b", RegexOptions.IgnoreCase))
                problems.Add($"{m.Groups[1].Value} uses {string.Join(", ", refs)}: only the “Source · …” piece shows the source, whole; other pieces draw their pictures.");
        }
        foreach (Match m in Scripts.Matches(html))
            foreach (string u in Used(m.Groups[1].Value))
                problems.Add($"A script loads {u}: pieces draw their pictures; never crop the source.");
    }

    /// The local picture files a piece's markup or script points at.
    private static List<string> Used(string text) =>
        References.Matches(text).Select(m => m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value)
            .Where(u => u.Length > 0 && Picture.IsMatch(u) && !Remote.IsMatch(u)).ToList();
}
