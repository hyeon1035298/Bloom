using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using Bloom.Core;

namespace Bloom.Lab;

/// Measures a site so a taste is built from numbers: the page's screens at desktop and phone width, how its first-screen
/// actions look hovered, and a digest of what it renders. The orchestration of extract-taste's measure.mjs `site`
/// (MIT, Copyright (c) 2026 Julien Thibeaut); the page-side scripts are its own, unchanged.
internal static class SiteMeasure
{
    private const int DesktopWidth = 1440, DesktopSlice = 900, MaxDesktopSlices = 8;
    private const int PhoneWidth = 390, PhoneSlice = 844, MaxPhoneSlices = 2;
    private const double PhoneScale = 2;
    private const int SettleMs = 2500, ConsentMs = 800, HoverRestMs = 500, HoverMs = 700, ScrollTopMs = 300;
    private const int HoverPad = 24;
    private const double HoverScale = 2;

    public static async Task<SiteDigest> Run(BrowserPage page, string url, string outDir)
    {
        Directory.CreateDirectory(outDir);
        string address = BrowserUrl.Normalize(url);
        await page.Viewport(DesktopWidth, DesktopSlice);
        await page.Navigate(address);
        await page.Delay(SettleMs);
        string? consent = (await page.Evaluate(BrowserScripts.Load("consent"))).GetStringOrNull();
        if (!string.IsNullOrEmpty(consent))
        {
            await page.Delay(ConsentMs);
            await page.Evaluate("document.activeElement?.blur?.()"); // a closed banner hands focus to the page: no stray ring in the shots
        }
        int height = (await page.Evaluate(BrowserScripts.Load("settle"))).GetInt32OrZero();
        var desktop = new List<string>();
        int slices = Math.Min(MaxDesktopSlices, (int)Math.Ceiling(height / (double)DesktopSlice));
        for (int i = 0; i < slices; i++)
        {
            string file = Path.Combine(outDir, $"desktop-{i + 1}.png");
            await page.Screenshot(file, new PageClip(0, i * DesktopSlice, DesktopWidth, Math.Min(DesktopSlice, height - i * DesktopSlice)));
            desktop.Add(file);
        }
        var hovers = await HoverShots(page, outDir);
        var digest = await page.Evaluate(BrowserScripts.Load("digest"));
        string jsonPath = Path.Combine(outDir, "digest.json"), markdownPath = Path.Combine(outDir, "digest.md");
        string text = DigestMarkdown.Build(digest);
        AtomicFile.WriteText(jsonPath, JsonSerializer.Serialize(digest, Json.Options), durable: false);
        AtomicFile.WriteText(markdownPath, text, durable: false);

        await page.Viewport(PhoneWidth, PhoneSlice, mobile: true, scale: PhoneScale);
        await page.Navigate(address);
        await page.Delay(SettleMs);
        int phoneHeight = (await page.Evaluate(BrowserScripts.Load("settle"))).GetInt32OrZero();
        var phone = new List<string>();
        for (int i = 0; i < Math.Min(MaxPhoneSlices, (int)Math.Ceiling(phoneHeight / (double)PhoneSlice)); i++)
        {
            string file = Path.Combine(outDir, $"phone-{i + 1}.png");
            await page.Screenshot(file, new PageClip(0, i * PhoneSlice, PhoneWidth, Math.Min(PhoneSlice, phoneHeight - i * PhoneSlice)));
            phone.Add(file);
        }
        return new SiteDigest(address, height, desktop, phone, hovers, jsonPath, markdownPath, text, string.IsNullOrEmpty(consent) ? null : consent);
    }

    /// The first screen's actions, at rest and hovered: states the digest can only list.
    private static async Task<IReadOnlyList<HoverShot>> HoverShots(BrowserPage page, string outDir)
    {
        await page.Evaluate("scrollTo(0, 0)");
        await page.Delay(ScrollTopMs);
        var targets = await page.Evaluate(BrowserScripts.Load("hover-targets"));
        var shots = new List<HoverShot>();
        if (targets.ValueKind != JsonValueKind.Array) return shots;
        int n = 0;
        foreach (var t in targets.EnumerateArray())
        {
            n++;
            double x = t.GetProperty("x").GetDouble(), y = t.GetProperty("y").GetDouble(), w = t.GetProperty("w").GetDouble(), h = t.GetProperty("h").GetDouble();
            var clip = new PageClip(Math.Max(0, x - HoverPad), Math.Max(0, y - HoverPad), w + HoverPad * 2, h + HoverPad * 2);
            await page.MoveMouse(2, 2);
            await page.Delay(HoverRestMs);
            string rest = Path.Combine(outDir, $"hover-{n}-rest.png"), hover = Path.Combine(outDir, $"hover-{n}-hover.png");
            await page.Screenshot(rest, clip, HoverScale);
            await page.MoveMouse(x + w / 2, y + h / 2);
            await page.Delay(HoverMs);
            await page.Screenshot(hover, clip, HoverScale);
            shots.Add(new HoverShot(rest, hover, t.GetProperty("label").GetString() ?? "", t.GetProperty("transition").GetString() ?? ""));
        }
        await page.MoveMouse(2, 2);
        return shots;
    }
}
