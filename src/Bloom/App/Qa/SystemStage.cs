using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

/// QA: the inside of a system window in a plain window off the screen, as high as its page is unless given a height.
internal sealed class SystemStage : IDisposable
{
    private const int SettleMs = 150, StepMs = 20, MostMs = 10_000;

    private readonly Window window;
    private readonly Canvas room = new();
    private readonly SmoothBorder frame;
    private readonly SystemView view;

    public SystemStage(MadeUpPc made, SystemPage page, double? high = null)
    {
        Pc = new PcState(made, new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        Pages = new SystemPages(Pc);
        Pages.Show(page);
        view = new SystemView(new SystemContext(Pages, Pc, new PopupMenu(), () => { }, _ => { }, () => { }));
        frame = new SmoothBorder { Child = new AdornerDecorator { Child = view }, Height = high ?? double.NaN }; // the focus rings of the head and the foot are in the picture too
        SheetPaint.Piece(frame, SheetPaint.Alone, Radii.Small);
        room.Children.Add(frame);
        window = new Window { WindowStyle = WindowStyle.None, ShowActivated = false, ShowInTaskbar = false, Left = -32000, Top = -32000, Width = SystemLines.Width, Height = SystemLines.Width, UseLayoutRounding = true, Content = room };
        TextOptions.SetTextFormattingMode(window, TextFormattingMode.Display);
        window.Show();
    }

    public PcState Pc { get; }

    public SystemPages Pages { get; }

    public SystemMenus Menus => view.Menus;

    public FrameworkElement Frame => frame;

    /// What has begun to change is drawn.
    public async Task Settle()
    {
        await Task.Delay(SettleMs);
        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
    }

    public async Task Until(Func<bool> there)
    {
        var since = Stopwatch.StartNew();
        while (!there())
        {
            if (since.ElapsedMilliseconds > MostMs) throw new TimeoutException("the system window's picture waits for something that does not come");
            await Task.Delay(StepMs);
        }
    }

    /// Every `T` in it, from the top.
    public IEnumerable<T> All<T>() where T : DependencyObject => Under(frame).OfType<T>();

    private static IEnumerable<DependencyObject> Under(DependencyObject at)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(at); i++)
        {
            var child = VisualTreeHelper.GetChild(at, i);
            yield return child;
            foreach (var deeper in Under(child)) yield return deeper;
        }
    }

    /// Into the password field that is open.
    public void Type(string text) => All<PasswordBox>().First().Password = text;

    public async Task Take(string file)
    {
        await Settle();
        Shots.Save(frame, file);
    }

    /// A menu of it as it would open, its first item chosen.
    public async Task TakeMenu(string file, IReadOnlyList<ActionItem> items, string title)
    {
        var card = new Border { Child = new PopupMenu().Sample(items, 0, title) }; // the shadow round it is in the picture too
        room.Children.Add(card);
        await Settle();
        Shots.Save(card, file);
        room.Children.Remove(card);
    }

    public void Dispose()
    {
        Pages.Hide();
        window.Close();
    }
}
