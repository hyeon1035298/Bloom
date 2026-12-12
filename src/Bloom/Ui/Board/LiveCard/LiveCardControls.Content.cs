using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Board.OpenUi;

namespace Bloom.Ui.Board;

/// The words, pictures and gauges of a live card: TextContent, Image, Progress and ColorSwatch. A picture shows only
/// when the owner has it stored for its URL (the renderer never fetches one); pressing a ColorSwatch copies its hex code.
internal sealed partial class LiveCardControls
{
    /// A large TextContent's size (a heading line of its Markdown has its own).
    private const double LargeSize = 15;

    /// A picture's frame while the picture is missing, and the most a picture is tall.
    private const double EmptyPictureHeight = 120, MaxPictureHeight = 260;

    /// The mark in a picture's empty frame: Segoe Fluent Icons' Photo, at this size.
    private const char PictureGlyph = (char)0xE91B;
    private const double PictureMarkSize = 22;

    /// A colour chip's side.
    private const double ChipSide = 28;

    private TextBlock TextContent(OpenUiNode node)
    {
        var block = Theme.T("", BodySize, Theme.P.Text, Theme.Regular, false);
        block.TextWrapping = TextWrapping.Wrap;
        block.VerticalAlignment = VerticalAlignment.Top;
        string? size = Str(node, "size");
        SetText(block, Words(node, "text"), size);
        OnUpdate(node, n => SetText(block, Words(n, "text"), size));
        return block;
    }

    private SmoothBorder Image(OpenUiNode node)
    {
        string? url = Str(node, "src");
        var picture = url is null ? null : view.ImageFor(url);
        var frame = new SmoothBorder
        {
            Background = picture is null ? Theme.P.Well : null,
            CornerRadius = Radii.Card(8),
            ClipToBounds = true,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        if (picture is not null)
        {
            frame.MaxHeight = MaxPictureHeight;
            frame.Child = new System.Windows.Controls.Image { Source = picture, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(frame.Child, BitmapScalingMode.HighQuality);
        }
        else
        {
            // a picture this PC has not stored (or one it may not load) is an empty frame, never fetched from here
            frame.Height = EmptyPictureHeight;
            var mark = Theme.Glyph(PictureGlyph, PictureMarkSize, Theme.P.TextFaint);
            mark.HorizontalAlignment = HorizontalAlignment.Center;
            mark.VerticalAlignment = VerticalAlignment.Center;
            frame.Child = mark;
        }
        void Show(OpenUiNode n)
        {
            string alt = Words(n, "alt");
            frame.ToolTip = alt.Length > 0 ? alt : null;
            AutomationProperties.SetName(frame, alt);
        }
        Show(node);
        OnUpdate(node, Show);
        return frame;
    }

    /// A bar from 0 to max (100 when none is given) with its label and the percent above it.
    private StackPanel Progress(OpenUiNode node)
    {
        var label = Theme.T("", CaptionSize + 0.5, Theme.P.TextDim, Theme.Regular);
        var percent = Theme.T("", CaptionSize + 0.5, Theme.P.TextFaint, Theme.Medium, false);
        percent.Margin = new Thickness(8, 0, 0, 0);
        var head = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.Children.Add(label);
        Grid.SetColumn(percent, 1);
        head.Children.Add(percent);

        var done = new ColumnDefinition();
        var left = new ColumnDefinition();
        var bar = new Grid { Height = 6 };
        bar.ColumnDefinitions.Add(done);
        bar.ColumnDefinitions.Add(left);
        var track = new Border { Background = Theme.P.Well, CornerRadius = new CornerRadius(3) };
        Grid.SetColumnSpan(track, 2);
        bar.Children.Add(track);
        bar.Children.Add(new Border { Background = Theme.P.Accent, CornerRadius = new CornerRadius(3) });

        var panel = new StackPanel();
        panel.Children.Add(head);
        panel.Children.Add(bar);
        void Show(OpenUiNode n)
        {
            double max = Num(n, "max") is { } m && m > 0 ? m : 100;
            double share = Math.Clamp((Num(n, "value") ?? 0) / max * 100, 0, 100);
            label.Text = Words(n, "label");
            percent.Text = Math.Round(share).ToString(CultureInfo.CurrentCulture) + "%";
            done.Width = new GridLength(share, GridUnitType.Star);
            left.Width = new GridLength(100 - share, GridUnitType.Star);
            AutomationProperties.SetName(panel, (label.Text.Length > 0 ? label.Text + " " : "") + percent.Text);
        }
        Show(node);
        OnUpdate(node, Show);
        return panel;
    }

    /// A colour chip with its hex code and name; pressing it copies the hex code (through the kit's shell, never the
    /// agent).
    private InvokeBorder Swatch(OpenUiNode node)
    {
        var chip = new SmoothBorder
        {
            Width = ChipSide,
            Height = ChipSide,
            CornerRadius = Radii.Row(7),
            BorderBrush = Theme.P.Line,
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 9, 0),
        };
        var hex = Theme.T("", 12, Theme.P.Text, Theme.Medium, false);
        hex.FontFamily = Theme.Mono;
        var name = Theme.T("", CaptionSize, Theme.P.TextDim, Theme.Regular);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(hex);
        words.Children.Add(name);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(chip);
        row.Children.Add(words);
        string code = "";
        var face = Pressable(new InvokeBorder(() => view.Copy(code))
        {
            Child = row,
            Padding = new Thickness(4),
            Margin = new Thickness(-4),
            CornerRadius = Radii.Row(8),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            HorizontalAlignment = HorizontalAlignment.Left,
            ToolTip = Tr("HEX 복사", "Copy HEX"),
        }, () => view.Copy(code));
        face.MouseEnter += (_, _) => face.Background = Theme.P.Hover;
        face.MouseLeave += (_, _) => face.Background = Brushes.Transparent;
        void Show(OpenUiNode n)
        {
            code = Words(n, "hex");
            hex.Text = code;
            name.Text = Words(n, "name");
            name.Visibility = name.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            chip.Background = BoardPanelKit.Frozen(BoardPaintKit.Parse(code, Colors.Transparent));
            AutomationProperties.SetName(face, Tr("HEX 복사", "Copy HEX") + " " + code);
        }
        Show(node);
        OnUpdate(node, Show);
        return face;
    }
}
