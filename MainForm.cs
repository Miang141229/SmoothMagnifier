using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace SmoothMagnifier;

public sealed class MainForm : Form
{
    private readonly PictureBox preview = new() { BackColor = Color.Black, SizeMode = PictureBoxSizeMode.StretchImage };
    private readonly Panel previewViewport = new() { Dock = DockStyle.Fill, BackColor = Color.Black, AutoScroll = true };
    private readonly TrackBar zoomSlider = new() { Minimum = 100, Maximum = 600, Value = 200, TickFrequency = 50, SmallChange = 10, LargeChange = 50, Width = 220 };
    private readonly Label zoomLabel = new() { AutoSize = true, TextAlign = ContentAlignment.MiddleCenter, MinimumSize = new Size(48, 0), ForeColor = SystemColors.ControlText };
    private readonly Label regionLabel = new() { AutoSize = true, ForeColor = SystemColors.ControlText };
    private readonly Button selectButton = new() { Text = "選擇區域", AutoSize = true };
    private readonly Button bottomRightButton = new() { Text = "右下對齊", AutoSize = true };
    private readonly Button closeButton = new() { Text = "關閉", AutoSize = true };
    private readonly FlowLayoutPanel toolbar = new();
    private readonly System.Windows.Forms.Timer captureTimer = new() { Interval = 10 };
    private readonly System.Windows.Forms.Timer toolbarHideTimer = new() { Interval = 2500 };
    private readonly System.Windows.Forms.Timer toolbarRevealTimer = new() { Interval = 100 };
    private Rectangle selectedRegion;
    private Bitmap? frame;
    private bool captureInProgress;
    private IntPtr thumbnail;
    private NativeRect thumbnailSource;
    private IntPtr sourceWindow;
    private bool draggingWindow;
    private Point dragStartCursor;
    private Point dragStartLocation;

    public MainForm()
    {
        Text = "Smooth Magnifier（永遠置頂）";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.None;
        ControlBox = false;
        MaximizeBox = false;
        MinimizeBox = false;
        MinimumSize = new Size(460, 380);
        Size = new Size(760, 560);
        Icon = SystemIcons.Information;
        KeyPreview = true;
        TopMost = true;
        BackColor = Color.Black;

        toolbar.Dock = DockStyle.Top;
        toolbar.Height = 40;
        toolbar.Padding = new Padding(8, 6, 8, 4);
        toolbar.WrapContents = false;
        toolbar.AutoSize = false;
        toolbar.BackColor = SystemColors.Control;
        toolbar.Controls.Add(selectButton);
        toolbar.Controls.Add(new Label { Text = "倍率", AutoSize = true, ForeColor = SystemColors.ControlText, Margin = new Padding(12, 6, 2, 0) });
        toolbar.Controls.Add(zoomSlider);
        toolbar.Controls.Add(zoomLabel);
        toolbar.Controls.Add(regionLabel);
        toolbar.Controls.Add(bottomRightButton);
        toolbar.Controls.Add(closeButton);

        previewViewport.Controls.Add(preview);
        Controls.Add(previewViewport);
        Controls.Add(toolbar);

        selectedRegion = DefaultRegion();
        UpdateLabels();
        selectButton.Click += (_, _) => SelectScreenRegion();
        bottomRightButton.Click += (_, _) => AlignToBottomRight();
        closeButton.Click += (_, _) => Close();
        zoomSlider.ValueChanged += (_, _) =>
        {
            UpdateLabels();
            ResizeWindowForZoom();
        };
        captureTimer.Tick += (_, _) => CaptureFrame();
        toolbarHideTimer.Tick += (_, _) => HideToolbar();
        toolbarRevealTimer.Tick += (_, _) => RevealToolbarAtTopEdge();
        SizeChanged += (_, _) => UpdateLiveThumbnail();
        Shown += (_, _) =>
        {
            CaptureFrame();
            captureTimer.Start();
            ShowToolbarBriefly();
            toolbarRevealTimer.Start();
        };
        FormClosed += (_, _) => { captureTimer.Stop(); toolbarHideTimer.Stop(); toolbarRevealTimer.Stop(); StopLiveThumbnail(); frame?.Dispose(); };
        MouseMove += ObservePointer;
        previewViewport.MouseMove += ObservePointer;
        preview.MouseMove += ObservePointer;
        toolbar.MouseMove += ObservePointer;
        toolbar.MouseMove += ContinueWindowDrag;
        toolbar.MouseDown += BeginWindowDrag;
        toolbar.MouseUp += EndWindowDrag;
        foreach (Control control in toolbar.Controls)
        {
            control.MouseMove += ObservePointer;
        }
    }

    private static Rectangle DefaultRegion()
    {
        var bounds = SystemInformation.VirtualScreen;
        const int side = 240;
        return new Rectangle(bounds.Left + (bounds.Width - side) / 2, bounds.Top + (bounds.Height - side) / 2, side, side);
    }

    private void SelectScreenRegion()
    {
        captureTimer.Stop();
        StopLiveThumbnail();
        Hide();
        IntPtr sourceWindow = IntPtr.Zero;
        this.sourceWindow = IntPtr.Zero;
        var selected = false;
        Rectangle? newRegion = null;
        using (var overlay = new SelectionOverlay())
        {
            if (overlay.ShowDialog() == DialogResult.OK && overlay.SelectedRegion.Width >= 8 && overlay.SelectedRegion.Height >= 8)
            {
                newRegion = overlay.SelectedRegion;
            }
        }
        if (newRegion is Rectangle region)
        {
            selectedRegion = region;
            UpdateLabels();
            sourceWindow = FindSourceWindow(selectedRegion);
            this.sourceWindow = sourceWindow;
            ResizeWindowForZoom();
            selected = true;
        }

        Show();
        Activate();
        if (!selected || !StartLiveThumbnail(sourceWindow))
        {
            captureTimer.Start();
        }
        ShowToolbarBriefly();
    }

    private void UpdateLabels()
    {
        zoomLabel.Text = $"{zoomSlider.Value / 100.0:0.0}×";
        regionLabel.Text = $"  區域：{selectedRegion.Width} × {selectedRegion.Height}";
        UpdatePreviewSize();
    }

    private void CaptureFrame()
    {
        if (thumbnail != IntPtr.Zero || captureInProgress || selectedRegion.Width <= 0 || selectedRegion.Height <= 0) return;
        captureInProgress = true;
        try
        {
            EnsureFrameBuffer();
            using var graphics = Graphics.FromImage(frame!);
            graphics.CopyFromScreen(selectedRegion.Location, Point.Empty, selectedRegion.Size, CopyPixelOperation.SourceCopy);
            preview.Invalidate();
        }
        catch (ExternalException)
        {
            // A display reconfiguration can briefly make CopyFromScreen unavailable; retry next frame.
        }
        finally
        {
            captureInProgress = false;
        }
    }

    private void EnsureFrameBuffer()
    {
        if (frame?.Size == selectedRegion.Size) return;

        var oldFrame = frame;
        frame = new Bitmap(selectedRegion.Width, selectedRegion.Height, PixelFormat.Format32bppPArgb);
        preview.Image = frame;
        oldFrame?.Dispose();
        UpdatePreviewSize();
    }

    private void UpdatePreviewSize()
    {
        if (selectedRegion.Width <= 0 || selectedRegion.Height <= 0) return;
        var zoom = zoomSlider.Value / 100.0;
        var scaledSize = new Size(
            Math.Max(1, (int)Math.Round(selectedRegion.Width * zoom)),
            Math.Max(1, (int)Math.Round(selectedRegion.Height * zoom)));
        preview.Size = scaledSize;
        previewViewport.AutoScrollMinSize = scaledSize;
        UpdateLiveThumbnail();
    }

    private void ObservePointer(object? sender, MouseEventArgs e)
    {
        var point = sender is Control control ? PointToClient(control.PointToScreen(e.Location)) : e.Location;
        if (toolbar.Visible || point.Y <= 8) ShowToolbarBriefly();
    }

    private void ShowToolbarBriefly()
    {
        if (!toolbar.Visible)
        {
            SetToolbarVisibility(true);
        }
        toolbarHideTimer.Stop();
        toolbarHideTimer.Start();
    }

    private void HideToolbar()
    {
        toolbarHideTimer.Stop();
        if (!toolbar.Visible) return;
        SetToolbarVisibility(false);
    }

    private void SetToolbarVisibility(bool visible)
    {
        if (toolbar.Visible == visible) return;

        var previousBottom = Bottom;
        toolbar.Visible = visible;
        toolbar.PerformLayout();
        PerformLayout();
        var clientHeightChange = visible ? toolbar.Height : -toolbar.Height;
        ClientSize = new Size(ClientSize.Width, Math.Max(1, ClientSize.Height + clientHeightChange));
        Top = previousBottom - Height;
        UpdateLiveThumbnail();
    }

    private void RevealToolbarAtTopEdge()
    {
        if (toolbar.Visible || !Visible || !Bounds.Contains(Cursor.Position)) return;
        var cursorInWindow = PointToClient(Cursor.Position);
        if (cursorInWindow.Y <= 8) ShowToolbarBriefly();
    }

    private void BeginWindowDrag(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        draggingWindow = true;
        dragStartCursor = Cursor.Position;
        dragStartLocation = Location;
    }

    private void EndWindowDrag(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left) draggingWindow = false;
    }

    private void ContinueWindowDrag(object? sender, MouseEventArgs e)
    {
        if (!draggingWindow || (Control.MouseButtons & MouseButtons.Left) == 0)
        {
            draggingWindow = false;
            return;
        }
        var cursor = Cursor.Position;
        Location = new Point(
            dragStartLocation.X + cursor.X - dragStartCursor.X,
            dragStartLocation.Y + cursor.Y - dragStartCursor.Y);
    }

    private void AlignToBottomRight()
    {
        var screen = Screen.FromRectangle(selectedRegion);
        Location = new Point(screen.Bounds.Right - Width, screen.Bounds.Bottom - Height);
        ShowToolbarBriefly();
    }

    private void ResizeWindowForZoom()
    {
        if (!IsHandleCreated || selectedRegion.Width <= 0 || selectedRegion.Height <= 0) return;

        var zoom = zoomSlider.Value / 100.0;
        var screen = Screen.FromRectangle(selectedRegion);
        var availableArea = screen.Bounds;
        var desiredClientSize = new Size(
            (int)Math.Round(selectedRegion.Width * zoom),
            (int)Math.Round(selectedRegion.Height * zoom) + (toolbar.Visible ? toolbar.Height : 0));
        var desiredWindowSize = SizeFromClientSize(desiredClientSize);
        Size = new Size(
            Math.Min(desiredWindowSize.Width, availableArea.Width),
            Math.Min(desiredWindowSize.Height, availableArea.Height));
    }

    private static IntPtr FindSourceWindow(Rectangle region)
    {
        var point = new Point(region.Left + region.Width / 2, region.Top + region.Height / 2);
        var childWindow = NativeMethods.WindowFromPoint(point);
        return childWindow == IntPtr.Zero ? IntPtr.Zero : NativeMethods.GetAncestor(childWindow, NativeMethods.GaRoot);
    }

    private bool StartLiveThumbnail(IntPtr sourceWindow)
    {
        if (sourceWindow == IntPtr.Zero || !NativeMethods.GetWindowRect(sourceWindow, out var sourceBounds)) return false;

        var source = Rectangle.Intersect(selectedRegion, sourceBounds.ToRectangle());
        if (source.Width < 8 || source.Height < 8) return false;

        var result = NativeMethods.DwmRegisterThumbnail(Handle, sourceWindow, out thumbnail);
        if (result != 0 || thumbnail == IntPtr.Zero)
        {
            thumbnail = IntPtr.Zero;
            return false;
        }

        thumbnailSource = new NativeRect(
            source.Left - sourceBounds.Left,
            source.Top - sourceBounds.Top,
            source.Right - sourceBounds.Left,
            source.Bottom - sourceBounds.Top);
        previewViewport.Visible = false;
        UpdateLiveThumbnail();
        return true;
    }

    private void UpdateLiveThumbnail()
    {
        if (thumbnail == IntPtr.Zero || !IsHandleCreated) return;

        var dpiScale = DeviceDpi / 96.0;
        var zoom = zoomSlider.Value / 100.0;
        var width = Math.Max(1, (int)Math.Round(selectedRegion.Width * zoom * dpiScale));
        var height = Math.Max(1, (int)Math.Round(selectedRegion.Height * zoom * dpiScale));
        var top = (int)Math.Round((toolbar.Visible ? toolbar.Height : 0) * dpiScale);
        var properties = new DwmThumbnailProperties
        {
            Flags = NativeMethods.DwmTnpRectDestination | NativeMethods.DwmTnpRectSource |
                    NativeMethods.DwmTnpOpacity | NativeMethods.DwmTnpVisible |
                    NativeMethods.DwmTnpSourceClientAreaOnly,
            Destination = new NativeRect(0, top, width, top + height),
            Source = thumbnailSource,
            Opacity = 255,
            Visible = true,
            SourceClientAreaOnly = false
        };
        NativeMethods.DwmUpdateThumbnailProperties(thumbnail, ref properties);
    }

    private void StopLiveThumbnail()
    {
        if (thumbnail != IntPtr.Zero)
        {
            NativeMethods.DwmUnregisterThumbnail(thumbnail);
            thumbnail = IntPtr.Zero;
        }
        previewViewport.Visible = true;
    }
}
