using System;
using System.Globalization;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Board.A2ui;

namespace Bloom.Ui.Board;

/// Words, pictures and gauges: Text, Icon, Image, Video and AudioPlayer, Progress and ColorSwatch. A picture shows only
/// when the owner has it stored for its URL (the renderer never fetches one); a video or a sound is a row with its name
/// and 열기, which opens an http or https link in the default browser.
internal sealed partial class A2uiControls
{
    /// Heights of an Image by variant (the icon and avatar are square); a picture with no variant is at most this tall.
    private const double IconSide = 24, AvatarSide = 40, SmallFeature = 72, MediumFeature = 140, LargeFeature = 200, HeaderHeight = 120, MaxPictureHeight = 260;

    /// An Icon's side, and a media row's icon.
    private const double IconSize = 18, MediaIconSize = 16;

    private FrameworkElement Text(A2uiNode node)
    {
        var block = Theme.T("", BodySize, Theme.P.Text, Theme.Regular, false);
        block.TextWrapping = TextWrapping.Wrap;
        block.VerticalAlignment = VerticalAlignment.Top;
        bool caption = Str(node, "variant") == "caption";
        SetText(block, Str(node, "text") ?? "", caption);
        OnUpdate(node, n => SetText(block, Str(n, "text") ?? "", caption));
        return block;
    }

    private FrameworkElement Icon(A2uiNode node)
    {
        var box = IconBox(IconShape(node), IconSize, Theme.P.TextDim);
        box.HorizontalAlignment = HorizontalAlignment.Left;
        OnUpdate(node, n => SetIcon(box, IconShape(n)));
        return box;
    }

    /// A name from the icon table, or the agent's own path ({"svgPath": ...}).
    private Geometry? IconShape(A2uiNode node) =>
        Str(node, "name") is { } name ? kit.Icon(name)
        : node.Props["name"] is JsonObject own && A2uiJson.AsString(own["svgPath"]) is { } path ? A2uiKit.PathOf(path)
        : null;

    private FrameworkElement Image(A2uiNode node)
    {
        string? url = Str(node, "url");
        var picture = url is null ? null : view.ImageFor(url);
        string variant = Str(node, "variant") ?? "";
        var frame = new SmoothBorder
        {
            Background = picture is null ? Theme.P.Well : null,
            CornerRadius = variant == "avatar" ? new CornerRadius(AvatarSide / 2) : Radii.Card(8),
            ClipToBounds = true,
            HorizontalAlignment = variant is "icon" or "avatar" ? HorizontalAlignment.Left : HorizontalAlignment.Stretch,
        };
        switch (variant)
        {
            case "icon":
                frame.Width = frame.Height = IconSide;
                break;
            case "avatar":
                frame.Width = frame.Height = AvatarSide;
                break;
            case "smallFeature":
                frame.Height = SmallFeature;
                break;
            case "mediumFeature":
                frame.Height = MediumFeature;
                break;
            case "largeFeature":
                frame.Height = LargeFeature;
                break;
            case "header":
                frame.Height = HeaderHeight;
                break;
            default:
                if (picture is null) frame.Height = HeaderHeight;
                else frame.MaxHeight = MaxPictureHeight;
                break;
        }
        if (picture is not null)
        {
            string? fit = Str(node, "fit");
            frame.Child = new System.Windows.Controls.Image
            {
                Source = picture,
                Stretch = fit switch { "cover" => Stretch.UniformToFill, "fill" => Stretch.Fill, "none" => Stretch.None, _ => Stretch.Uniform },
                StretchDirection = fit == "scaleDown" ? StretchDirection.DownOnly : StretchDirection.Both,
            };
            RenderOptions.SetBitmapScalingMode(frame.Child, BitmapScalingMode.HighQuality);
        }
        else
        {
            // a picture this PC has not stored (or one it may not load) is an empty frame, never fetched from here
            var mark = IconBox(kit.Icon("photo"), variant is "icon" or "avatar" ? 14 : 22, Theme.P.TextFaint);
            mark.HorizontalAlignment = HorizontalAlignment.Center;
            frame.Child = mark;
        }
        if (Str(node, "description") is { Length: > 0 } about)
        {
            frame.ToolTip = about;
            AutomationProperties.SetName(frame, about);
        }
        return frame;
    }

    /// A video or a sound as a row: its icon, its name (the description, else the file's name in the URL) and 열기 for
    /// an http or https link.
    private FrameworkElement Media(A2uiNode node, bool audio)
    {
        string? url = Str(node, "url");
        string name = Str(node, "description") is { Length: > 0 } about ? about : NameIn(url) ?? (audio ? Tr("오디오", "Audio") : Tr("영상", "Video"));
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var mark = IconBox(kit.Icon(audio ? "volumeUp" : "play"), MediaIconSize, Theme.P.TextDim);
        mark.Margin = new Thickness(0, 0, 8, 0);
        row.Children.Add(mark);
        var words = Theme.T(name, BodySize, Theme.P.Text, Theme.Regular);
        words.ToolTip = url;
        Grid.SetColumn(words, 1);
        row.Children.Add(words);
        if (A2uiUrls.Link(url) is { } link)
        {
            var open = Theme.T(Tr("열기", "Open"), LabelSize + 0.5, Theme.P.AccentText, Theme.Medium, false);
            open.Cursor = Cursors.Hand;
            open.Margin = new Thickness(10, 0, 2, 0);
            open.ToolTip = link;
            AutomationProperties.SetName(open, Tr("열기", "Open") + " " + name);
            Pressable(open, () => kit.Shell.OpenLink(link));
            Grid.SetColumn(open, 2);
            row.Children.Add(open);
        }
        return new SmoothBorder
        {
            Role = () => Radii.Control(8),
            Background = Theme.P.Well,
            Padding = new Thickness(10, 7, 10, 7),
            Child = row,
        };
    }

    /// The last part of a URL's path, as a file name reads; null when it has none.
    private static string? NameIn(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme == "data") return null;
        string last = Uri.UnescapeDataString(uri.AbsolutePath.TrimEnd('/'));
        int slash = last.LastIndexOf('/');
        last = slash >= 0 ? last[(slash + 1)..] : last;
        return last.Length > 0 ? last : uri.Host.Length > 0 ? uri.Host : null;
    }

    /// A bar from 0 to 100 percent (the core turned value and max into that) with its label and the percent above it.
    private FrameworkElement Progress(A2uiNode node)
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
        void Show(A2uiNode n)
        {
            double value = Math.Clamp(Num(n, "value") ?? 0, 0, 100);
            label.Text = Str(n, "label") ?? "";
            percent.Text = Math.Round(value).ToString(CultureInfo.CurrentCulture) + "%";
            done.Width = new GridLength(value, GridUnitType.Star);
            left.Width = new GridLength(100 - value, GridUnitType.Star);
            AutomationProperties.SetName(panel, (label.Text.Length > 0 ? label.Text + " " : "") + percent.Text);
        }
        Show(node);
        OnUpdate(node, Show);
        return panel;
    }

    /// A colour chip with its hex code and name; pressing it copies the hex code (the core's action for it).
    private FrameworkElement Swatch(A2uiNode node)
    {
        string id = node.Id;
        var chip = new SmoothBorder
        {
            Width = 28,
            Height = 28,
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
        var face = Pressable(new InvokeBorder(() => view.Press(id))
        {
            Child = row,
            Padding = new Thickness(4),
            Margin = new Thickness(-4),
            CornerRadius = Radii.Row(8),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            HorizontalAlignment = HorizontalAlignment.Left,
            ToolTip = Tr("HEX 복사", "Copy HEX"),
        }, () => view.Press(id));
        face.MouseEnter += (_, _) => face.Background = Theme.P.Hover;
        face.MouseLeave += (_, _) => face.Background = Brushes.Transparent;
        void Show(A2uiNode n)
        {
            string code = Str(n, "hex") ?? "";
            hex.Text = code;
            name.Text = Str(n, "name") ?? "";
            name.Visibility = name.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            chip.Background = BoardPanelKit.Frozen(BoardPaintKit.Parse(code, Colors.Transparent));
            AutomationProperties.SetName(face, Tr("HEX 복사", "Copy HEX") + " " + code);
        }
        Show(node);
        OnUpdate(node, Show);
        return face;
    }
}
