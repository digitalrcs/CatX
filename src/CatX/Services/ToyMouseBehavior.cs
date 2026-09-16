using System.Windows;
using Point = System.Windows.Point;

namespace CatX.Services;

internal enum MouseActivity { Hidden, Emerging, SeekingCheese, Collecting, Returning, Entering, Caught, Offering, Eaten, Delivered }

/// <summary>One shared mouse makes cheese trips. Speed and steering vary per trip,
/// allowing real catches as well as successful escapes, without teleporting.</summary>
internal sealed class ToyMouseBehavior
{
    private readonly Random _random;
    private Rect _area;
    private Point _target;
    private double _wait = 12;
    private double _pause;
    private bool _nimble;
    private Point _watchPosition;
    private double _watchTime;
    private double _bestDistance = double.PositiveInfinity;
    private double _escapeFor;
    private Point _escapeTarget;
    private CatBehavior? _captor;
    private CatBehavior? _recipient;
    private bool _presenting;
    private double _giftBestDistance;
    private double _giftStalledFor;
    public int Escapes { get; private set; }
    public int Gifts { get; private set; }
    public int Meals { get; private set; }
    public CatBehavior? Hunter { get; private set; }
    internal CatBehavior? GiftCarrier => Activity is MouseActivity.Caught or MouseActivity.Offering ? _captor : null;
    internal CatBehavior? GiftRecipient => Activity == MouseActivity.Offering ? _recipient : null;
    public const double WalkSpeed = 80;
    public const double EscapeSpeed = 330;
    public const double CatchDistance = 36;
    public Point Position { get; private set; }
    public Point Hole { get; private set; }
    public Point CheesePosition { get; private set; }
    public bool CarryingCheese { get; private set; }
    public int Deliveries { get; private set; }
    public int Catches { get; private set; }
    public double Outward { get; private set; }
    public MouseActivity Activity { get; private set; }
    public bool Visible => Activity != MouseActivity.Hidden;
    public bool AtDoor => Activity is MouseActivity.Emerging or MouseActivity.Entering;
    public bool IsCatchable => Activity is MouseActivity.SeekingCheese or MouseActivity.Collecting or MouseActivity.Returning;

    public ToyMouseBehavior(int? seed = null) => _random = seed.HasValue ? new Random(seed.Value) : new Random();
    public void RequestVisit() => _wait = 0;
    public void Reset()
    {
        Activity = MouseActivity.Hidden; _wait = 12; _pause = 0; CarryingCheese = false;
        _escapeFor = 0; _captor = _recipient = null; _presenting = false; ResetWatch();
        SetHunter(null);
    }

    public bool TryCatch(CatBehavior cat)
    {
        if (cat != Hunter || !cat.CanChaseMouse || _escapeFor > 0 || !IsCatchable || cat.Mood != CatMood.MouseChase || (cat.Center - Position).Length > CatchDistance) return false;
        Activity = MouseActivity.Caught;
        if (CarryingCheese) CheesePosition = Position;
        CarryingCheese = false;
        _pause = 2;
        Catches++;
        _captor = cat;
        SetHunter(null);
        cat.CelebrateCatch();
        return true;
    }

    public void Step(double seconds, Rect area, IReadOnlyList<CatBehavior> cats, bool enabled)
    {
        var dt = Math.Clamp(seconds, 0, .05);
        if (!enabled || area.Width < 220 || area.Height < 180) { Reset(); return; }
        if (Visible && area != _area) { Reset(); return; }
        if (dt == 0) return;
        if (!Visible)
        {
            _wait -= dt;
            if (_wait > 0) return;
            _area = area;
            Hole = Enumerable.Range(0, 24).Select(_ => RandomPoint(area, 90)).MaxBy(p => Clearance(p, cats));
            Outward = Hole.X < area.Left + area.Width / 2 ? 1 : -1;
            Position = Hole - new Vector(Outward * 40, 0);
            CheesePosition = Enumerable.Range(0, 24).Select(_ => RandomPoint(area, 70))
                .MaxBy(p => (p - Hole).Length + Math.Abs(p.Y - Hole.Y) * .5);
            _target = Clamp(Hole + new Vector(Outward * 90, 0), area);
            _nimble = _random.NextDouble() < .55;
            CarryingCheese = false;
            Activity = MouseActivity.Emerging;
            return;
        }
        if (Activity == MouseActivity.Offering)
        {
            if (_presenting) _pause -= dt;
            if (_presenting && _pause <= 0 && _recipient is not null && cats.Contains(_recipient))
            {
                _recipient.EatMouse();
                Meals++;
                Activity = MouseActivity.Eaten;
                _pause = 3.4;
                _captor = _recipient = null;
                _presenting = false;
                return;
            }
            if (_captor is null || _recipient is null || !cats.Contains(_captor) || !cats.Contains(_recipient)
                || !_captor.PlayfulMouse || !_recipient.CanAcceptGift)
            {
                ReleaseMouse(cats);
                return;
            }
            var giftDistance = (_captor.Center - _recipient.Center).Length;
            if (!_presenting)
            {
                // A delivery can cross an arbitrarily wide desktop. Only actual
                // lack of progress cancels it, never the total travel time.
                if (giftDistance < _giftBestDistance - 2)
                {
                    _giftBestDistance = giftDistance;
                    _giftStalledFor = 0;
                }
                else _giftStalledFor += dt;
                if (_giftStalledFor >= 3 && giftDistance > 195)
                {
                    ReleaseMouse(cats);
                    return;
                }
            }
            var holder = _presenting ? _recipient : _captor;
            var carriedDelta = Clamp(holder.Center + new Vector(-holder.Facing * 45, -12), area) - Position;
            if (carriedDelta.Length > .01)
                Position += carriedDelta / carriedDelta.Length * Math.Min(EscapeSpeed * dt, carriedDelta.Length);
            if (!_presenting && giftDistance <= 195)
            {
                _captor.ReceiveLoveOffering();
                _recipient.ReceiveLoveOffering();
                Gifts++;
                _presenting = true;
                _pause = 1.2; // Transfer the gift before the recipient starts eating.
            }
            return;
        }
        if (Activity is MouseActivity.Caught or MouseActivity.Delivered or MouseActivity.Eaten)
        {
            _pause -= dt;
            if (_pause <= 0)
            {
                _recipient = _captor is null ? null : cats.Where(cat => cat != _captor && cat.CanAcceptGift)
                    .OrderBy(cat => (cat.Center - Position).Length).FirstOrDefault();
                if (Activity == MouseActivity.Caught && _captor is not null && cats.Contains(_captor) && _recipient is not null)
                {
                    Activity = MouseActivity.Offering;
                    _giftBestDistance = (_captor.Center - _recipient.Center).Length;
                    _giftStalledFor = 0;
                }
                else { Reset(); _wait = 8 + _random.NextDouble() * 8; }
            }
            return;
        }
        if (Hunter is null || !cats.Contains(Hunter) || !Hunter.CanChaseMouse)
        {
            var available = cats.Where(cat => cat.CanChaseMouse).ToArray();
            SetHunter(available.Length == 0 ? null : available[_random.Next(available.Length)]);
        }
        foreach (var cat in cats) if (TryCatch(cat)) return;
        if (Activity == MouseActivity.Collecting)
        {
            _pause -= dt;
            if (_pause <= 0)
            {
                CarryingCheese = true;
                Activity = MouseActivity.Returning;
                _target = Clamp(Hole + new Vector(Outward * 90, 0), area);
            }
            return;
        }
        var danger = Clearance(Position, cats) < 260;
        // Detect hovering as well as circling without approaching the cheese/home.
        // Ignore intentional pauses and doorway animation.
        if (!AtDoor && _escapeFor <= 0)
        {
            var remaining = (_target - Position).Length;
            if (_bestDistance - remaining >= 24)
            {
                ResetWatch(); _bestDistance = remaining;
            }
            _watchTime += dt;
            if (_watchTime >= 2.5 && ((Position - _watchPosition).Length < 45 || danger)) StartEscape(cats);
        }
        var escaping = _escapeFor > 0;
        var delta = (escaping ? _escapeTarget : _target) - Position;
        var speed = escaping ? EscapeSpeed : danger && !AtDoor ? (_nimble ? EscapeSpeed : 150) : WalkSpeed;
        var distance = Math.Min(speed * dt, delta.Length);
        if (delta.Length > .01)
        {
            var direction = delta / delta.Length;
            if (!AtDoor && !escaping)
            {
                var directions = Enumerable.Range(0, 24).Select(i => new Vector(Math.Cos(i * Math.Tau / 24), Math.Sin(i * Math.Tau / 24))).Append(direction);
                direction = directions.MaxBy(v =>
                {
                    var look = Clamp(Position + v * Math.Min(65, delta.Length), area);
                    return -Math.Max(0, (_nimble ? 100 : 55) - Clearance(look, cats)) * 5 - (look - _target).Length;
                });
            }
            Position = Clamp(Position + direction * distance, area);
        }
        if (escaping)
        {
            _escapeFor = Math.Max(0, _escapeFor - dt);
            if (_escapeFor == 0) ResetWatch();
            return;
        }
        foreach (var cat in cats) if (TryCatch(cat)) return;
        if ((Position - _target).Length > 3) return;
        switch (Activity)
        {
            case MouseActivity.Emerging:
                Activity = MouseActivity.SeekingCheese;
                _target = CheesePosition;
                break;
            case MouseActivity.SeekingCheese:
                Activity = MouseActivity.Collecting;
                _pause = .7;
                break;
            case MouseActivity.Returning:
                Activity = MouseActivity.Entering;
                _target = Hole - new Vector(Outward * 40, 0);
                break;
            case MouseActivity.Entering:
                Activity = MouseActivity.Delivered;
                CarryingCheese = false;
                Deliveries++;
                _pause = 1.5;
                break;
        }
        ResetWatch();
    }

    private void ResetWatch()
    {
        _watchPosition = Position; _watchTime = 0; _bestDistance = double.PositiveInfinity;
    }

    private void SetHunter(CatBehavior? hunter)
    {
        if (Hunter == hunter) return;
        Hunter?.StopMouseChase();
        Hunter = hunter;
    }

    private void StartEscape(IReadOnlyList<CatBehavior> cats)
    {
        // Commit to a distant, in-bounds waypoint rather than reversing the steering
        // decision every frame. Brief catch protection lets a trapped mouse separate.
        _escapeTarget = Enumerable.Range(0, 32)
            .Select(i => Clamp(Position + new Vector(Math.Cos(i * Math.Tau / 32), Math.Sin(i * Math.Tau / 32)) * 440, _area))
            .MaxBy(p => Math.Min(400, Clearance(p, cats)) + (p - Position).Length);
        _escapeFor = 1.5;
        Escapes++;
        ResetWatch();
    }

    private void ReleaseMouse(IReadOnlyList<CatBehavior> cats)
    {
        _captor = _recipient = null;
        _presenting = false;
        Activity = MouseActivity.SeekingCheese;
        _target = CheesePosition;
        StartEscape(cats);
    }

    private Point RandomPoint(Rect area, double margin) => new(
        area.Left + margin + _random.NextDouble() * Math.Max(0, area.Width - 2 * margin),
        area.Top + margin + _random.NextDouble() * Math.Max(0, area.Height - 2 * margin));
    private static double Clearance(Point p, IReadOnlyList<CatBehavior> cats) => cats.Count == 0 ? 10000 : cats.Min(cat => (cat.Center - p).Length);
    private static Point Clamp(Point p, Rect area) => new(
        Math.Clamp(p.X, area.Left + 48, area.Right - 48),
        Math.Clamp(p.Y, area.Top + 24, area.Bottom - 24));
}
