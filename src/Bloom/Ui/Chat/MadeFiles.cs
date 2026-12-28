using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ui;

/// What an answer made: the first picture large at the left with two of the files as cards beside it, the rest in rows
/// under them; without a picture every file is a card in a row. Where there is no room beside the picture the cards go
/// under it.
internal sealed class MadeFiles : Panel
{
    /// The share of the width the picture takes, how tall it gets at most, and the least width with cards beside it.
    private const double PictureTallest = 360, BesideLeast = 540;
    private static double PictureShare => 0.588;

    private const double Gap = 12, CardLeast = 240, BesideTallest = 150;

    /// The most a large picture takes: its share of a conversation across the widest launcher.
    private static readonly Size PictureMost = new(680, PictureTallest);

    private const int Beside = 2;

    private readonly IReadOnlyList<string> files;
    private readonly MadePictures pictures;
    private readonly HashSet<string> broken = new(); // pictures that turned out not to decode: shown as other files are
    private readonly List<MadePlace> places = new();
    private SmoothBorder? picture;
    private readonly List<MadeFileCard> beside = new();
    private readonly CardRows rows = new(CardLeast, Gap) { Most = 3, Fewest = 3 };

    public MadeFiles(IReadOnlyList<string> files, MadePictures pictures)
    {
        this.files = files;
        this.pictures = pictures;
        Fill();
    }

    /// The pictures near what the conversation shows are decoded and the others let go. False when one did not decode:
    /// the files are laid out again without it, so others may be near.
    public bool Look()
    {
        foreach (var place in places)
        {
            if (place.Look(pictures)) continue;
            broken.Add(place.Path);
            Fill();
            return false;
        }
        return true;
    }

    private void Fill()
    {
        Children.Clear();
        rows.Children.Clear();
        beside.Clear();
        places.Clear();
        picture = null;
        string? shown = null;
        foreach (string file in files)
        {
            var read = broken.Contains(file) ? null : MadePicture.Of(file);
            if (read is not null && shown is null)
            {
                shown = file;
                picture = Large(file, read);
                Children.Add(picture);
            }
            var card = new MadeFileCard(file, read);
            beside.Add(card);
            if (card.Place is { } small) places.Add(small);
        }
        foreach (var place in places) place.Start(pictures);
        // the file whose picture is shown stands beside it, after another one
        int kept = picture is null ? 0 : Math.Min(Beside, beside.Count);
        if (kept > 0 && files.TakeWhile(f => f != shown).Count() is var at && at >= kept)
        {
            var own = beside[at];
            beside.RemoveAt(at);
            beside.Insert(kept - 1, own);
        }
        foreach (var card in beside.Skip(kept)) rows.Children.Add(card);
        beside.RemoveRange(kept, beside.Count - kept);
        foreach (var card in beside) Children.Add(card);
        Children.Add(rows);
    }

    private static CornerRadius Corner() => Radii.Block;

    private SmoothBorder Large(string path, MadePicture picture)
    {
        var view = new RoundImage(null, Corner) { MaxHeight = PictureTallest, Own = picture.Own };
        places.Add(new MadePlace(view, picture, PictureMost, covers: false, pixels => view.Source = pixels));
        var box = new SmoothBorder { Role = Corner, Background = Theme.P.Pane, Child = view, Cursor = Cursors.Hand, ToolTip = Path.GetFileName(path) };
        box.MouseLeftButtonUp += (_, e) =>
        {
            ChatView.OpenMade(path);
            e.Handled = true;
        };
        return box;
    }

    private double left, right, top; // the picture's width, a card's beside or under it, and how tall what stands over the rows is
    private double cardTall;
    private bool under;

    protected override Size MeasureOverride(Size available)
    {
        double wide = double.IsFinite(available.Width) ? available.Width : 2 * BesideLeast;
        top = 0;
        if (picture is not null)
        {
            under = wide < BesideLeast;
            left = under ? wide : Math.Round((wide - Gap) * PictureShare);
            right = under ? (wide - Gap * (beside.Count - 1)) / beside.Count : wide - Gap - left;
            picture.Measure(new Size(left, PictureTallest));
            foreach (var card in beside) card.Measure(new Size(right, double.PositiveInfinity));
            double tall = picture.DesiredSize.Height, least = beside.Max(c => c.DesiredSize.Height);
            if (under)
            {
                cardTall = least;
                top = tall + Gap + least;
            }
            else
            {
                cardTall = Math.Clamp((tall - Gap * (beside.Count - 1)) / beside.Count, least, Math.Max(least, BesideTallest));
                top = Math.Max(tall, cardTall * beside.Count + Gap * (beside.Count - 1));
            }
        }
        rows.Measure(new Size(wide, double.PositiveInfinity));
        return new Size(wide, top + (rows.Children.Count > 0 ? rows.DesiredSize.Height + (top > 0 ? Gap : 0) : 0));
    }

    protected override Size ArrangeOverride(Size final)
    {
        if (picture is not null)
        {
            picture.Arrange(new Rect(0, 0, left, under ? picture.DesiredSize.Height : top));
            for (int i = 0; i < beside.Count; i++)
                beside[i].Arrange(under ? new Rect(i * (right + Gap), top - cardTall, right, cardTall) : new Rect(left + Gap, i * (cardTall + Gap), right, cardTall));
        }
        double y = top > 0 ? top + Gap : 0;
        rows.Arrange(new Rect(0, y, final.Width, Math.Max(0, final.Height - y)));
        return final;
    }
}
