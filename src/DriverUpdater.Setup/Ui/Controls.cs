using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace DriverUpdater.Setup;

// The wizard's controls, drawn by hand in the app's look. Each keeps the standard control underneath (Button, CheckBox,
// RadioButton), so the keyboard, the screen reader and the default button work as in any Windows dialog.

/// <summary>A rounded button: the accent when primary, a gray otherwise; lighter under the mouse, darker pressed, a ring on keyboard focus.</summary>
sealed class WizardButton : Button
{
    bool hot, down;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Primary { get; init; }

    public WizardButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        Cursor = Cursors.Hand;
        Height = Look.S(44);
    }

    /// <summary>Wide enough for its text, never narrower than 96 design pixels.</summary>
    public void FitText() =>
        Width = Math.Max(Look.S(100), TextRenderer.MeasureText(Text, Look.Font(14, Primary)).Width + Look.S(52));

    protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hot = down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var background = Parent?.BackColor ?? Look.Void;
        g.Clear(background);
        Look.Smooth(g);
        var body = new RectangleF(Look.S(2), Look.S(2), Width - Look.S(4) - 1, Height - Look.S(4) - 1);
        Color fill = Primary ? Look.Accent : Look.Edge, edge = Primary ? Look.Accent : Look.EdgeStrong, ink = Primary ? Color.White : Look.Ink;
        if (!Enabled)
        {
            fill = Look.Mix(fill, background, 0.5);
            edge = Look.Mix(edge, background, 0.5);
            ink = Look.Mix(ink, background, 0.5);
        }
        using (var shape = Look.Round(body, Look.S(8)))
        using (var brush = new SolidBrush(fill))
        using (var pen = new Pen(edge))
        {
            g.FillPath(brush, shape);
            if (Enabled && (hot || down))
                using (var veil = new SolidBrush(down ? Look.Pressed : Look.Hover)) g.FillPath(veil, shape);
            g.DrawPath(pen, shape);
        }
        if (Focused && ShowFocusCues)
            using (var ring = Look.Round(new RectangleF(1, 1, Width - 3, Height - 3), Look.S(10)))
            using (var pen = new Pen(Look.AccentText, 2)) g.DrawPath(pen, ring);
        TextRenderer.DrawText(g, Text, Look.Font(14, Primary), Rectangle.Round(body), ink, Look.Centered);
    }
}

/// <summary>The title bar's close button: a cross, red under the mouse.</summary>
sealed class CloseBox : Button
{
    bool hot;

    public CloseBox()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        FlatStyle = FlatStyle.Flat;
        Cursor = Cursors.Hand;
        Size = new Size(Look.S(44), Look.S(30));
    }

    protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Look.Chrome);
        Look.Smooth(g);
        var lit = hot && Enabled;
        using (var shape = Look.Round(new RectangleF(1, 1, Width - 3, Height - 3), Look.S(6)))
        {
            if (lit) using (var red = new SolidBrush(Look.CloseHover)) g.FillPath(red, shape);
            if (Focused && ShowFocusCues) using (var pen = new Pen(Look.AccentText, 2)) g.DrawPath(pen, shape);
        }
        var cross = Look.S(11);
        float x = (Width - cross) / 2f, y = (Height - cross) / 2f;
        using var ink = new Pen(Enabled ? (lit ? Color.White : Look.Muted) : Look.Mix(Look.Muted, Look.Chrome, 0.4), Math.Max(1.5f, 1.6f * Look.Scale)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(ink, x, y, x + cross, y + cross);
        g.DrawLine(ink, x + cross, y, x, y + cross);
    }
}

/// <summary>A row of options with a check box, a bold line and a hint under it.</summary>
sealed class OptionRow : CheckBox
{
    bool hot;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Hint { get; init; } = "";

    public OptionRow()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Cursor = Cursors.Hand;
        Size = new Size(Look.S(440), Look.S(54));
    }

    protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override void OnCheckedChanged(EventArgs e) { Invalidate(); base.OnCheckedChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Look.Void);
        Look.Smooth(g);
        using (var row = Look.Round(new RectangleF(1, 1, Width - 3, Height - 3), Look.S(8)))
        {
            if (hot) using (var veil = new SolidBrush(Look.Hover)) g.FillPath(veil, row);
            if (Focused && ShowFocusCues) using (var pen = new Pen(Look.AccentText, 2)) g.DrawPath(pen, row);
        }
        var box = new RectangleF(Look.S(12), Look.S(12), Look.S(18), Look.S(18));
        using (var shape = Look.Round(box, Look.S(4)))
        {
            if (Checked)
            {
                using var blue = new SolidBrush(Look.Accent);
                g.FillPath(blue, shape);
                using var tick = new Pen(Color.White, Math.Max(1.5f, 2f * Look.Scale)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                float k = box.Width / 18f;
                g.DrawLines(tick, [new PointF(box.X + 3.5f * k, box.Y + 9f * k), new PointF(box.X + 7f * k, box.Y + 12.5f * k), new PointF(box.X + 13.5f * k, box.Y + 5.5f * k)]);
            }
            else
                using (var pen = new Pen(Look.Muted, 1.5f)) g.DrawPath(pen, shape);
        }
        var x = Look.S(42);
        var width = Width - x - Look.S(10);
        if (Hint.Length == 0)
        {
            TextRenderer.DrawText(g, Text, Look.Font(14, bold: true), new Rectangle(x, 0, width, Height), Look.Ink, Look.Line);
            return;
        }
        TextRenderer.DrawText(g, Text, Look.Font(14, bold: true), new Rectangle(x, Look.S(8), width, Look.S(20)), Look.Ink, Look.Line);
        TextRenderer.DrawText(g, Hint, Look.Font(12), new Rectangle(x, Look.S(28), width, Look.S(18)), Look.Muted, Look.Line);
    }
}

/// <summary>One choice of the "already installed" page: a card, the chosen one outlined in the accent.</summary>
sealed class ChoiceCard : RadioButton
{
    bool hot;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Hint { get; init; } = "";

    public ChoiceCard()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Cursor = Cursors.Hand;
        Size = new Size(Look.S(440), Look.S(60));
    }

    protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override void OnCheckedChanged(EventArgs e) { Invalidate(); base.OnCheckedChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Look.Void);
        Look.Smooth(g);
        var card = new RectangleF(1, 1, Width - 3, Height - 3);
        using (var shape = Look.Round(card, Look.S(8)))
        using (var fill = new SolidBrush(hot ? Color.FromArgb(0x32, 0x32, 0x32) : Look.Panel))
        {
            g.FillPath(fill, shape);
            var edge = Focused && ShowFocusCues ? Look.AccentText : Checked ? Look.Accent : Look.Edge;
            using var pen = new Pen(edge, Checked || (Focused && ShowFocusCues) ? 2 : 1);
            g.DrawPath(pen, shape);
        }
        var ring = new RectangleF(Look.S(16), Look.S(14), Look.S(18), Look.S(18));
        using (var pen = new Pen(Checked ? Look.Accent : Look.Muted, 1.5f))
        {
            if (Checked) using (var blue = new SolidBrush(Look.Accent)) g.FillEllipse(blue, ring);
            g.DrawEllipse(pen, ring);
        }
        if (Checked)
        {
            var dot = Look.S(8);
            g.FillEllipse(Brushes.White, ring.X + (ring.Width - dot) / 2, ring.Y + (ring.Height - dot) / 2, dot, dot);
        }
        var x = Look.S(46);
        var width = Width - x - Look.S(14);
        TextRenderer.DrawText(g, Text, Look.Font(14, bold: true), new Rectangle(x, Look.S(10), width, Look.S(20)), Look.Ink, Look.Line);
        TextRenderer.DrawText(g, Hint, Look.Font(12), new Rectangle(x, Look.S(30), width, Look.S(18)), Look.Muted, Look.Line);
    }
}

/// <summary>A card with an icon and two lines of text (the welcome page's).</summary>
sealed class InfoCard : Panel
{
    readonly Action<Graphics, Rectangle> icon;

    public InfoCard(Action<Graphics, Rectangle> icon, string title, string text)
    {
        this.icon = icon;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Look.Panel;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        MinimumSize = new Size(Look.S(440), 0);
        Padding = new Padding(Look.S(44), Look.S(12), Look.S(14), Look.S(12));
        // GrowAndShrink: the default only grows, from a panel's initial 100 pixels, and left every card that tall.
        var lines = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Location = new Point(Padding.Left, Padding.Top),
            BackColor = Look.Panel, Margin = Padding.Empty,
        };
        lines.Controls.Add(new Label
        {
            Text = title, Font = Look.Font(14, bold: true), ForeColor = Look.Ink, AutoSize = true, Margin = Padding.Empty,
            MaximumSize = new Size(Look.S(382), 0),
        });
        lines.Controls.Add(new Label
        {
            Text = text, Font = Look.Font(13), ForeColor = Look.Muted, AutoSize = true, Margin = Padding.Empty,
            MaximumSize = new Size(Look.S(382), 0),
        });
        Controls.Add(lines);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Look.Void);
        Look.Smooth(g);
        using (var shape = Look.Round(new RectangleF(0, 0, Width - 1, Height - 1), Look.S(8)))
        using (var fill = new SolidBrush(Look.Panel))
        using (var pen = new Pen(Look.Edge))
        {
            g.FillPath(fill, shape);
            g.DrawPath(pen, shape);
        }
        icon(g, new Rectangle(Look.S(14), Look.S(14), Look.S(18), Look.S(18)));
    }
}

/// <summary>The installer's progress bar.</summary>
sealed class ProgressTrack : Control
{
    int value;

    public ProgressTrack()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Height = Look.S(8);
        AccessibleRole = AccessibleRole.ProgressBar;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Value
    {
        get => value;
        set { this.value = Math.Max(0, Math.Min(value, 100)); AccessibleDescription = $"{this.value} %"; Invalidate(); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Look.Void);
        Look.Smooth(g);
        using (var track = Look.Round(new RectangleF(0, 0, Width, Height - 1), Height / 2f))
        using (var brush = new SolidBrush(Look.Chrome)) g.FillPath(brush, track);
        if (value == 0) return;
        var done = Math.Max(Height, Width * value / 100f);
        using var bar = Look.Round(new RectangleF(0, 0, done, Height - 1), Height / 2f);
        using var blue = new SolidBrush(Look.Accent);
        g.FillPath(blue, bar);
    }
}

/// <summary>A round badge with a tick (done) or a cross (failed).</summary>
sealed class Badge : Control
{
    bool ok = true;

    public Badge()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Size = new Size(Look.S(52), Look.S(52));
        TabStop = false;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Ok
    {
        get => ok;
        set { ok = value; Invalidate(); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Look.Void);
        Look.Smooth(g);
        using (var disc = new SolidBrush(ok ? Look.SuccessSoft : Look.CriticalSoft)) g.FillEllipse(disc, 0, 0, Width - 1, Height - 1);
        var color = ok ? Look.Success : Look.Critical;
        var k = Look.S(26) / 24f;
        float x = (Width - 24 * k) / 2f, y = (Height - 24 * k) / 2f;
        PointF P(float px, float py) => new(x + px * k, y + py * k);
        using var pen = new Pen(color, Math.Max(2f, 2.4f * k)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        if (ok) g.DrawLines(pen, [P(5, 12.5f), P(9.5f, 17), P(19, 7.5f)]);
        else
        {
            g.DrawLine(pen, P(6, 6), P(18, 18));
            g.DrawLine(pen, P(18, 6), P(6, 18));
        }
    }
}

/// <summary>The side's list of steps: a dot with the number (a tick once done), then the name.</summary>
sealed class StepList : Control
{
    string[] labels = [];
    int current;

    public StepList()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TabStop = false;
    }

    public void Show(string[] steps, int now)
    {
        labels = steps;
        current = now;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Look.Panel);
        Look.Smooth(g);
        var dot = Look.S(22);
        for (var i = 0; i < labels.Length; i++)
        {
            bool now = i == current, done = i < current;
            var circle = new Rectangle(0, i * Look.S(36), dot, dot);
            using (var fill = new SolidBrush(now ? Look.Accent : done ? Look.AccentSoft : Look.Panel)) g.FillEllipse(fill, circle);
            if (!now && !done) using (var pen = new Pen(Look.EdgeStrong)) g.DrawEllipse(pen, circle.X, circle.Y, circle.Width - 1, circle.Height - 1);
            TextRenderer.DrawText(g, done ? "✓" : (i + 1).ToString(), Look.Font(11, bold: true), circle,
                now ? Color.White : done ? Look.AccentText : Look.Muted, Look.Centered);
            TextRenderer.DrawText(g, labels[i], Look.Font(13, bold: now), new Rectangle(dot + Look.S(10), circle.Y, Width - dot - Look.S(10), dot),
                now ? Look.Ink : done ? Look.InkDone : Look.Muted, Look.Line);
        }
    }
}

/// <summary>The installation's tasks: a tick once the progress passes the step's percent.</summary>
sealed class TaskList : Control
{
    string[] labels = [];
    int percent;

    public TaskList()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TabStop = false;
    }

    public void Set(string[] tasks)
    {
        labels = tasks;
        Invalidate();
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Percent
    {
        get => percent;
        set { percent = value; Invalidate(); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Look.Void);
        for (var i = 0; i < labels.Length; i++)
        {
            var ok = percent >= Job.Done[Math.Min(i, Job.Done.Length - 1)];
            var row = new Rectangle(0, i * Look.S(28), Width, Look.S(20));
            TextRenderer.DrawText(g, ok ? "✓" : "·", Look.Font(13, bold: true), new Rectangle(0, row.Y, Look.S(16), row.Height), ok ? Look.Success : Look.Muted, Look.Centered);
            TextRenderer.DrawText(g, labels[i], Look.Font(13), new Rectangle(Look.S(26), row.Y, Width - Look.S(26), row.Height), ok ? Look.Ink : Look.Muted, Look.Line);
        }
    }
}

/// <summary>A read-only field: the install folder.</summary>
sealed class FolderField : Control
{
    public FolderField()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Size = new Size(Look.S(440), Look.S(36));
        TabStop = false;
    }

    protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Look.Void);
        Look.Smooth(g);
        using (var shape = Look.Round(new RectangleF(0, 0, Width - 1, Height - 1), Look.S(8)))
        using (var fill = new SolidBrush(Look.Chrome))
        using (var pen = new Pen(Look.Edge))
        {
            g.FillPath(fill, shape);
            g.DrawPath(pen, shape);
        }
        TextRenderer.DrawText(g, Text, Look.Font(13), new Rectangle(Look.S(12), 0, Width - Look.S(24), Height), Look.Ink, Look.Line);
    }
}
