using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Controls;
using System.Windows.Media;
using CatX.Models;
using CatX.Services;
using System.Diagnostics;
using System.Windows.Threading;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Point = System.Windows.Point;

namespace CatX;

public partial class CatOverlayWindow : Window
{
    private const int GwlExStyle = -20;
    private const int WsExTransparent = 0x20;
    private const int WsExNoActivate = 0x08000000;
    private const int WsExToolWindow = 0x80;
    private readonly Stopwatch _clock = new();
    // Transparent windows can stop receiving composition callbacks when visually still.
    // Keep the behavior clock alive independently, with elapsed-time motion at ~60 Hz.
    private readonly DispatcherTimer _animationTimer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
    private double _lastTime;
    private CatBehavior? _behavior;
    private ToyMouseWindow? _mouse;
    private readonly ToyMouseBehavior _mouseBehavior;
    private RealisticCatFrames? _frames;
    private AppSettings _settings = new();
    private string _loadedStyle = "";
    private string _lastClip = "";
    private double _clipTime;
    private double _stride;
    private double _restScale = 1;
    private CatMood _previousMood;
    private bool _closed;
    private string _screenName = "";
    private Rect _area;
    private double _displayCheckIn;
    private readonly int _slot;
    private readonly int _count;
    private CatMood? _previewMood;
    private IReadOnlyList<CatOverlayWindow> _companions = [];
    private bool _rubbing;
    private Point _lastRub;
    private readonly PurrSound _purr = new();
    internal void SetCompanions(IReadOnlyList<CatOverlayWindow> companions) => _companions = companions;


    public void SetPreviewAction(string action)
    {
        _previewMood = action switch { "Sleep" => CatMood.Sleeping, "Groom" => CatMood.Grooming,
            "Walk" => CatMood.Walking, "Run" => CatMood.CursorChase, _ => null };
        _behavior?.EndPosePreview();
        if (_slot == 0)
        {
            _mouseBehavior.Reset();
            if (action == "Mouse visit") _mouseBehavior.RequestVisit();
        }
        _lastClip = "";
    }

    public CatOverlayWindow(AppSettings settings) : this(settings, 0, 1) { }

    public CatOverlayWindow(AppSettings settings, int slot, int count) : this(settings, slot, count, new ToyMouseBehavior()) { }

    internal CatOverlayWindow(AppSettings settings, int slot, int count, ToyMouseBehavior mouse)
    {
        _mouseBehavior = mouse;
        _slot = slot;
        _count = count;
        InitializeComponent();
        ApplyPreferences(settings);
        Loaded += (_, _) =>
        {
            var cursor = System.Windows.Forms.Cursor.Position;
            var screen = System.Windows.Forms.Screen.FromPoint(cursor);
            _screenName = screen.DeviceName;
            UpdateArea(screen);
            _behavior = new CatBehavior(_area, slot: _slot, count: _count);
            UpdateBehaviorPreferences();
            Left = _behavior.Position.X;
            Top = _behavior.Position.Y;
            if (_slot == 0) _mouse = new ToyMouseWindow();
            _clock.Start();
            _animationTimer.Tick += RenderTick;
            _animationTimer.Start();
        };
        Closed += (_, _) =>
        {
            _closed = true;
            _companions = [];
            _animationTimer.Stop();
            _animationTimer.Tick -= RenderTick;
            _clock.Stop();
            _mouse?.Close();
            _purr.Dispose();
            if (IsMouseCaptured) ReleaseMouseCapture();
            _frames = null;
            RealisticFrame.Source = null;
        };
    }

    public void ApplyPreferences(AppSettings settings)
    {
        _settings = settings;
        UpdateBehaviorPreferences();
        var realistic = settings.CatStyle.StartsWith("Realistic ", StringComparison.Ordinal);
        if (_loadedStyle != settings.CatStyle)
        {
            _frames = realistic ? new RealisticCatFrames(settings.CatStyle[10..]) : null;
            _loadedStyle = settings.CatStyle;
            _lastClip = "";
            _clipTime = 0;
            RealisticFrame.Source = null;
        }
        CatBody.Visibility = realistic ? Visibility.Collapsed : Visibility.Visible;
        RealisticLayer.Visibility = realistic ? Visibility.Visible : Visibility.Collapsed;
        Canvas.SetTop(GroundShadow, realistic ? 188 : 200);
        var palette = PaletteFor(settings.CatStyle);

        Body.Fill = Head.Fill = FrontLeg.Fill = BackLeg.Fill = LeftEar.Fill = RightEar.Fill = Brush(palette.Base);
        Tail.Stroke = TailTip.Stroke = Brush(palette.Base);
        Chest.Fill = Brush(palette.Chest);
        HeadPatch.Fill = Brush(palette.HeadPatch);
        BodyPatch.Fill = Brush(palette.BodyPatch);
        HeadPatch.Opacity = palette.PatchOpacity;
        BodyPatch.Opacity = palette.PatchOpacity;
        HeadPatch.Visibility = palette.ShowHeadPatch ? Visibility.Visible : Visibility.Collapsed;
        BodyPatch.Visibility = palette.ShowBodyPatch ? Visibility.Visible : Visibility.Collapsed;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var handle = new WindowInteropHelper(this).Handle;
        var style = GetWindowLongPtr(handle, GwlExStyle).ToInt64();
        SetWindowLongPtr(handle, GwlExStyle, new IntPtr((style & ~WsExTransparent) | WsExNoActivate | WsExToolWindow));
        HwndSource.FromHwnd(handle)?.AddHook(PetWindowMessage);
    }

    private IntPtr PetWindowMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == 0x21) { handled = true; return new IntPtr(3); } // MA_NOACTIVATE
        if (message == 0x84 && !IsMouseCaptured) // WM_NCHITTEST; ignore clear pixels and the shadow.
        {
            var packed = lParam.ToInt64();
            var local = PointFromScreen(new Point((short)(packed & 0xffff), (short)((packed >> 16) & 0xffff)));
            handled = true;
            return new IntPtr(IsCatPixel(local) ? 1 : -1);
        }
        return IntPtr.Zero;
    }

    internal bool IsCatPixel(Point point)
    {
        if (_frames is not null && RealisticFrame.Source is BitmapSource bitmap)
        {
            var p = TranslatePoint(point, RealisticFrame);
            var x = (int)Math.Floor(p.X); var y = (int)Math.Floor(p.Y);
            if (x < 0 || y < 0 || x >= bitmap.PixelWidth || y >= bitmap.PixelHeight) return false;
            var pixel = new byte[4];
            bitmap.CopyPixels(new Int32Rect(x, y, 1, 1), pixel, 4, 0);
            return pixel[3] > 24;
        }
        var hit = VisualTreeHelper.HitTest(CatBody, TranslatePoint(point, CatBody));
        return hit?.VisualHit is System.Windows.Shapes.Shape shape && shape.IsVisible;
    }

    private void PettingDown(object sender, MouseButtonEventArgs e)
    {
        if (_behavior is null || !IsCatPixel(e.GetPosition(this))) return;
        // Finish a handoff/meal before accepting petting so its mouse cannot be lost.
        e.Handled = true;
        if (_mouseBehavior.GiftCarrier == _behavior || _mouseBehavior.GiftRecipient == _behavior || _behavior.Mood == CatMood.Eating) return;
        _behavior.BeginPetting();
        _rubbing = true;
        _lastRub = e.GetPosition(this);
        CaptureMouse();
    }

    private void PettingMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_rubbing || e.LeftButton != MouseButtonState.Pressed || _behavior is null) return;
        var point = e.GetPosition(this);
        // Stroke the body of the relaxed lying cat, excluding its head and tail.
        if (IsCatPixel(point) && point.X is >= 80 and <= 185 && point.Y is >= 105 and <= 215)
            _behavior.RubBelly((point - _lastRub).Length);
        _lastRub = point;
        e.Handled = true;
    }

    private void PettingUp(object sender, MouseButtonEventArgs e)
    {
        if (!_rubbing) return;
        _rubbing = false; _purr.SetPlaying(false);
        ReleaseMouseCapture(); e.Handled = true;
    }

    private void PettingCaptureLost(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _rubbing = false; _purr.SetPlaying(false);
    }

    private void UpdateBehaviorPreferences()
    {
        if (_behavior is null) return;
        _behavior.ChaseCursor = _settings.ChaseCursor;
        _behavior.PlayfulMouse = _settings.PlayfulMouse;
    }

    private void UpdateArea(System.Windows.Forms.Screen screen)
    {
        var transform = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
        var bounds = screen.WorkingArea;
        _area = new Rect(transform.Transform(new Point(bounds.Left, bounds.Top)), transform.Transform(new Point(bounds.Right, bounds.Bottom)));
    }

    private void RenderTick(object? sender, EventArgs e)
    {
        if (_closed || _behavior is null) return;
        var now = _clock.Elapsed.TotalSeconds;
        var dt = Math.Clamp(now - _lastTime, 0, .05);
        _lastTime = now;
        if (dt == 0) return;
        _displayCheckIn -= dt;
        if (_displayCheckIn <= 0)
        {
            var screen = System.Windows.Forms.Screen.AllScreens.FirstOrDefault(s => s.DeviceName == _screenName)
                ?? System.Windows.Forms.Screen.PrimaryScreen!;
            UpdateArea(screen);
            _displayCheckIn = 2;
        }
        var pixel = System.Windows.Forms.Cursor.Position;
        var transform = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
        if (_slot == 0)
        {
            var cats = _companions.Count == 0 ? new[] { _behavior } : _companions
                .Where(cat => !cat._closed && cat._area == _area).Select(cat => cat._behavior).OfType<CatBehavior>().ToArray();
            _mouseBehavior.Step(dt, _area, cats, _settings.PlayfulMouse && _previewMood is null);
        }
        if (_previewMood is CatMood preview) _behavior.PreviewPose(preview, dt);
        else _behavior.Step(dt, _area, transform.Transform(new Point(pixel.X, pixel.Y)),
            _companions.Where(cat => cat != this && !cat._closed && cat._previewMood is null && cat._area == _area)
                .Select(cat => cat._behavior).OfType<CatBehavior>().ToArray(), _mouseBehavior);
        Left = _behavior.Position.X;
        Top = _behavior.Position.Y;
        DirectionTransform.ScaleX = _behavior.Facing;
        RenderPose(dt);
        _purr.SetPlaying(_rubbing && _behavior.Purring);
        if (_mouse is not null)
        {
            if (_mouseBehavior.Visible)
            {
                _mouse.UpdateScene(_mouseBehavior.Position, _mouseBehavior.Hole, _mouseBehavior.Outward, _mouseBehavior.AtDoor, _area);
                _mouse.UpdateAdventure(_mouseBehavior);
                if (!_mouse.IsVisible) _mouse.Show();
            }
            else if (_mouse.IsVisible) _mouse.Hide();
        }
    }

    private void RenderPose(double dt)
    {
        var cat = _behavior!;
        var excited = cat.Mood is CatMood.CursorChase or CatMood.MouseChase;
        var moving = cat.Speed > 8;
        MoodIndicator.Text = cat.Purring ? "purr \u2665" : cat.BeingPetted ? "\u2665" : cat.Mood == CatMood.Eating ? "yum" : cat.LoveOffering ? "\u2665" : cat.CaughtMouse ? "\u2605" : cat.Mood == CatMood.Sleeping ? "z z" : cat.Greeting ? "\u2665" : excited ? "!" : "";
        // Keep the status glyph readable when the complete artwork is mirrored.
        MoodIndicator.RenderTransform = new ScaleTransform(cat.Facing, 1, 10, 10);
        if (_frames is not null)
        {
            var clip = cat.Mood switch
            {
                CatMood.SettlingForPets or CatMood.Petting or CatMood.GettingUp => "lie",
                CatMood.Eating => "eat",
                CatMood.Sleeping => "sleep",
                CatMood.LyingDown or CatMood.Waking => "lie",
                CatMood.Grooming => "groom",
                CatMood.Sitting => "sit",
                _ => moving ? cat.Speed > 170 ? "run" : "walk" : "idle"
            };
            if (_lastClip != clip || (cat.Mood is CatMood.Waking or CatMood.GettingUp && _previousMood != cat.Mood))
            {
                _clipTime = 0;
                _lastClip = clip;
            }
            else _clipTime += dt * (moving && clip is "walk" or "run" ? Math.Clamp(cat.Speed / (clip == "run" ? 285 : 120), .35, 1.4) : 1);
            // Alpha-blending full-body poses draws both sets of legs. Display exactly
            // one complete pose; elapsed-time locomotion remains smoothly interpolated.
            RealisticFrame.Source = _frames.Sample(clip, _clipTime, cat.Mood is CatMood.Waking or CatMood.GettingUp);
            _previousMood = cat.Mood;
            return;
        }

        _stride += dt * Math.Clamp(cat.Speed / 120, 0, 2.5) * 10;
        var stride = Math.Sin(_stride);
        var resting = cat.Mood is CatMood.Sleeping or CatMood.LyingDown or CatMood.SettlingForPets or CatMood.Petting;
        var sitting = cat.Mood is CatMood.Sitting or CatMood.Grooming;
        var scale = resting ? .50 : sitting ? .82 : 1;
        _restScale += (scale - _restScale) * (1 - Math.Exp(-4 * dt));
        RestTransform.ScaleY = _restScale;
        var sleepPhase = cat.MoodTime % 4;
        TailTipRotate.Angle = cat.Mood == CatMood.Sleeping && sleepPhase < 1.8
            ? 9 * Math.Pow(Math.Sin(Math.PI * sleepPhase / 1.8), 2) * Math.Sin(sleepPhase * Math.Tau * 1.6) : 0;
        OpenEyes.Visibility = resting || cat.BeingPetted ? Visibility.Collapsed : Visibility.Visible;
        ClosedEyes.Visibility = resting || cat.BeingPetted ? Visibility.Visible : Visibility.Collapsed;
        Canvas.SetTop(CatBody, 44 + (moving ? Math.Abs(stride) * -3 : 0));
        var grooming = cat.Mood == CatMood.Grooming;
        var groomPhase = cat.MoodTime % 8;
        static double Ease(double t) { t = Math.Clamp(t, 0, 1); return t*t*(3-2*t); }
        var pawUp = Ease(groomPhase) * (1-Ease((groomPhase-6.5)/.8));
        var earRub = Ease((groomPhase-3.2)/.6) * (1-Ease((groomPhase-6)/.5));
        FrontLegRotate.Angle = moving ? stride * 19 : grooming ? pawUp*110 + earRub*(35+12*Math.Sin(groomPhase*7.85)) : resting ? 80 : 0;
        Canvas.SetTop(FrontLeg, 116 - (grooming ? earRub*24 : 0));
        Tongue.Visibility = grooming && groomPhase is >= 1 and < 3.2 && Math.Sin((groomPhase-1)*Math.Tau*1.8) > .3 ? Visibility.Visible : Visibility.Collapsed;
        BackLegRotate.Angle = moving ? -stride * 19 : resting ? -65 : sitting ? -35 : 0;
        HeadTilt.Angle = cat.Mood == CatMood.Eating ? 16 + 6 * Math.Sin(cat.MoodTime * 12) : grooming ? pawUp*(6 + (groomPhase < 3.2 ? Math.Sin(groomPhase*11.3)*3 : earRub*6)) : resting ? 12 : 0;
    }

    internal static double ScaleForTravel(double currentX, double targetX) => targetX >= currentX ? -1 : 1;

    internal static CatPalette PaletteFor(string catStyle) => catStyle switch
    {
        // Midnight is a solid coat. The old contrasting patches looked like misplaced spots.
        "Midnight" => new CatPalette("#2F3542", "#525B6C", "#2F3542", "#2F3542", false, false),
        "Snowball" => new CatPalette("#F4F1EA", "#D9D5CD", "#E5E0D7", "#C7C2B8", true, true, 0.55),
        // Tuxedo's white chest supplies its clean two-tone pattern without a stray facial or flank spot.
        "Tuxedo" => new CatPalette("#30343B", "#F7F4EC", "#30343B", "#30343B", false, false),
        "Calico" => new CatPalette("#F4E5C8", "#FFF4DD", "#2E333A", "#E8874B", true, true),
        _ => new CatPalette("#F49A4A", "#FFC982", "#D8773B", "#C65B36", true, true, 0.35)
    };

    private static SolidColorBrush Brush(string color) => new((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(color));
    internal sealed record CatPalette(
        string Base,
        string Chest,
        string HeadPatch,
        string BodyPatch,
        bool ShowHeadPatch,
        bool ShowBodyPatch,
        double PatchOpacity = 1);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr window, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr window, int index, IntPtr value);
}
