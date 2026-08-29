namespace SmoothMagnifier;

public sealed class SelectionOverlay : Form
{
    private Point startPoint;
    private Point currentPoint;
    private bool selecting;
    private readonly Label tip = new()
    {
        AutoSize = true,
        Text = "拖曳滑鼠框選要放大的區域　Esc 取消",
        ForeColor = Color.White,
        BackColor = Color.FromArgb(185, 0, 0, 0),
        Padding = new Padding(12, 8, 12, 8)
    };

    public Rectangle SelectedRegion { get; private set; }

    public SelectionOverlay()
    {
        var virtualScreen = SystemInformation.VirtualScreen;
        Bounds = virtualScreen;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        BackColor = Color.Black;
        Opacity = 0.25;
        Cursor = Cursors.Cross;
        KeyPreview = true;
        Controls.Add(tip);
        tip.Location = new Point(Math.Max(12, (virtualScreen.Width - tip.Width) / 2), 16);

        MouseDown += OnMouseDown;
        MouseMove += OnMouseMove;
        MouseUp += OnMouseUp;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) DialogResult = DialogResult.Cancel; };
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (!selecting) return;

        var rectangle = Normalize(startPoint, currentPoint);
        using var fill = new SolidBrush(Color.FromArgb(80, Color.DodgerBlue));
        using var pen = new Pen(Color.DeepSkyBlue, 2);
        e.Graphics.FillRectangle(fill, rectangle);
        e.Graphics.DrawRectangle(pen, rectangle);
    }

    private void OnMouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        selecting = true;
        startPoint = e.Location;
        currentPoint = e.Location;
        tip.Visible = false;
        Invalidate();
    }

    private void OnMouseMove(object? sender, MouseEventArgs e)
    {
        if (!selecting) return;
        currentPoint = e.Location;
        Invalidate();
    }

    private void OnMouseUp(object? sender, MouseEventArgs e)
    {
        if (!selecting || e.Button != MouseButtons.Left) return;
        selecting = false;
        var local = Normalize(startPoint, e.Location);
        SelectedRegion = new Rectangle(local.X + Left, local.Y + Top, local.Width, local.Height);
        DialogResult = local.Width >= 8 && local.Height >= 8 ? DialogResult.OK : DialogResult.Cancel;
    }

    private static Rectangle Normalize(Point first, Point second) => Rectangle.FromLTRB(
        Math.Min(first.X, second.X), Math.Min(first.Y, second.Y),
        Math.Max(first.X, second.X), Math.Max(first.Y, second.Y));
}
