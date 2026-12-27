// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Nota.App;

// One effect card in a window of its own at one size: finds its texts, checks that nothing is cut
// off, and clicks or drags on it the way a hand does.
internal sealed class CardProbe : IDisposable
{
    private readonly Action _pump;
    private readonly List<Action> _refreshers;

    public CardProbe(IDeviceBody card, DeviceCardContext ctx, int index, bool mini, List<Action> refreshers, Action pump)
    {
        _pump = pump;
        _refreshers = refreshers;
        refreshers.Clear();
        ctx.SetEffectMini(index, mini);
        var header = card.HeaderAccessory(ctx, index)!;
        Body = card.Build(ctx, index);
        Window = Show(header, Body, card.WidthFor(ctx, index));
        Refresh();
    }

    /// <summary>An instrument card's body, already built, under an empty header.</summary>
    public CardProbe(Control body, double width, List<Action> refreshers, Action pump)
    {
        (_pump, _refreshers, Body) = (pump, refreshers, body);
        Window = Show(new Border { Height = 22 }, body, width);
        Refresh();
    }

    private static Window Show(Control header, Control body, double width)
    {
        var window = new Window
        {
            Width = width, Height = 260,
            Content = new StackPanel { Children = { header, new Border { Height = 238, Child = body } } },
        };
        window.Show();
        return window;
    }

    public Window Window { get; }
    public Control Body { get; }

    public void Refresh()
    {
        foreach (var refresh in _refreshers) refresh();
        _pump();
    }

    public List<TextBlock> Texts() => Body.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).ToList();
    public int Count(string caption) => Texts().Count(t => t.Text == caption);
    public T? Find<T>() where T : Control => Body.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.IsEffectivelyVisible);

    /// <summary>What is drawn past the card or past a section it sits in.</summary>
    public List<string> CutOff()
    {
        var cut = new List<string>();
        var items = Body.GetVisualDescendants().OfType<Control>()
            .Where(c => c.IsEffectivelyVisible && (c is TextBlock or Knob || c is Border { BorderThickness.Bottom: > 0 }));
        foreach (var item in items)
            foreach (var outer in item.GetVisualAncestors().OfType<Control>().TakeWhile(a => !ReferenceEquals(a, Window)))
            {
                var top = item.TranslatePoint(default, outer);
                var end = item.TranslatePoint(new Point(item.Bounds.Width, item.Bounds.Height), outer);
                if (top is { } t && end is { } b && (t.Y < -0.5 || t.X < -0.5 || b.Y > outer.Bounds.Height + 0.5 || b.X > outer.Bounds.Width + 0.5))
                {
                    cut.Add($"{(item as TextBlock)?.Text ?? item.GetType().Name} by {Math.Max(b.Y - outer.Bounds.Height, b.X - outer.Bounds.Width):0.0} px");
                    break;
                }
            }
        return cut;
    }

    public void Drag(Control on, Point from, Vector by)
    {
        var at = on.TranslatePoint(from, Window)!.Value;
        Window.MouseDown(at, MouseButton.Left);
        Window.MouseMove(at + by / 2);
        Window.MouseMove(at + by);
        Window.MouseUp(at + by, MouseButton.Left);
        Refresh();
    }

    public void Click(Control on, Point at) => Drag(on, at, default);
    public void ClickText(string caption)
    {
        var text = Texts().First(t => t.Text == caption);
        Click(text, new Point(text.Bounds.Width / 2, text.Bounds.Height / 2));
    }

    /// <summary>The caption of the switch with this name, not a title or a knob that shares it.</summary>
    public TextBlock SwitchText(string caption) =>
        Texts().First(t => t.Text == caption && t.Parent is Panel row && row.Children.OfType<SwitchTrack>().Any());

    public void Flip(string caption)
    {
        var text = SwitchText(caption);
        Click(text, new Point(text.Bounds.Width / 2, text.Bounds.Height / 2));
    }

    public void Capture(string name)
    {
        if (Environment.GetEnvironmentVariable("NOTA_CARD_CAPTURES") is not { Length: > 0 } dir) return;
        Directory.CreateDirectory(dir);
        using var frame = Window.CaptureRenderedFrame();
        frame?.Save(Path.Combine(dir, name + ".png"));
    }

    public void Dispose()
    {
        Window.Close();
        _pump();
    }
}
