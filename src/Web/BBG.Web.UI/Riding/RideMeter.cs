using BBG.Web.UI.Tracking;

namespace BBG.Web.UI.Riding;

/// <summary>One GPS reading of a recorded ride, about one a second.</summary>
/// <param name="Altitude">Metres above sea level, as well as the phone knows.</param>
public readonly record struct RideFix(
    DateTimeOffset At, double Latitude, double Longitude, double? SpeedKmh, double? Heading, double? Accuracy, double? Altitude);

/// <summary>
/// Adds up a ride as its GPS readings come in: distance, riding time, stops, metres climbed, and the rider's own numbers
/// (top speed, g-force, smoothness). Reading by reading, so a long ride costs no more at its end than at its start.
/// </summary>
/// <remarks>
/// The g-force comes from the GPS, not the phone's motion sensor: on a bike that leans into its corners a sensor on the
/// handlebar feels almost nothing sideways, and a loose mount or a bumpy road reads as hard braking. It is an estimate.
/// </remarks>
public sealed class RideMeter
{
    private const double VagueMetres = 50, FastestKmh = 250, StandingKmh = 3;
    /// <summary>Between two points of the track, so a phone standing still doesn't wander kilometres.</summary>
    private const double StepKm = 0.012;
    private const int FixesToBelieve = 3;
    private static readonly TimeSpan Gap = TimeSpan.FromSeconds(20), Silence = TimeSpan.FromMinutes(1), RealStop = TimeSpan.FromMinutes(3);

    private readonly List<(double Lat, double Lon)> _line = [];
    private readonly HashSet<(int, int)> _squares = [];
    private RideFix? _last, _elsewhere;
    private int _agreeing;
    private DateTimeOffset? _standingSince;
    private double? _stoppedAtKm;
    private readonly RideForces _forces = new();
    private readonly RideClimbMeter _climb = new();

    public DateTimeOffset? StartedAt { get; private set; }
    public DateTimeOffset? LastAt { get; private set; }
    public double Km { get; private set; }
    public TimeSpan Moving { get; private set; }
    public int Stops { get; private set; }
    /// <summary>Distance the phone heard nothing about (screen off, tunnel) and that was filled in with a straight line.</summary>
    public double FilledKm { get; private set; }
    public double ClimbMetres => _climb.Metres;
    public double? HighestMetres => _climb.Highest;
    public double? TopSpeedKmh => _forces.TopSpeedKmh;
    public RideForces Forces => _forces;
    public double AverageKmh => Moving.TotalHours > 0.01 ? Km / Moving.TotalHours : 0;
    public IReadOnlyList<(double Lat, double Lon)> Line => _line;

    /// <summary>The areas of about 10 by 10 km the ride passed through.</summary>
    public IReadOnlyCollection<(int, int)> Squares => _squares;

    public void Add(RideFix fix)
    {
        if (fix.Accuracy > VagueMetres || (LastAt is { } before && fix.At <= before)) return;
        if (_last is not { } last) { Begin(fix); return; }

        var km = RiderDistances.StraightKm(last.Latitude, last.Longitude, fix.Latitude, fix.Longitude);
        var since = fix.At - last.At;
        var quiet = fix.At - LastAt!.Value;
        if (km > 0.1 && km / since.TotalHours > FastestKmh)
        {
            if (!Believe(fix)) return;
            // The position before was the wrong one: go on from here without counting the jump.
            if (_line.Count == 1) { Begin(fix); return; }
            (_last, LastAt) = (fix, fix.At);
            return;
        }
        _elsewhere = null;

        var speed = fix.SpeedKmh ?? (quiet <= Gap ? km / since.TotalHours : 0);
        var moving = quiet > Gap ? km / quiet.TotalHours > 5 : speed >= StandingKmh;
        CountTime(fix, quiet, moving);
        _forces.Add(fix);
        if (fix.Altitude is { } metres) _climb.Add(metres, fix.At);

        // Standing still, only a real change of place counts: positions wander, the measured speed doesn't.
        var step = moving ? Math.Max(StepKm, (fix.Accuracy ?? 0) / 2000) : 0.06;
        if (km >= step)
        {
            Km += km;
            if (quiet > Silence && km > 0.3) FilledKm += km;
            _line.Add((fix.Latitude, fix.Longitude));
            Visit(fix);
            _last = fix;
        }
        LastAt = fix.At;
    }

    private void Begin(RideFix fix)
    {
        _line.Clear();
        _squares.Clear();
        _line.Add((fix.Latitude, fix.Longitude));
        Visit(fix);
        StartedAt ??= fix.At;
        (_last, LastAt, _elsewhere) = (fix, fix.At, null);
    }

    /// <summary>A jump is a bad reading unless the next ones agree with it; phones often begin with an old position far away.</summary>
    private bool Believe(RideFix fix)
    {
        var agrees = _elsewhere is { } e && (fix.At - e.At).TotalHours is > 0 and var hours
            && RiderDistances.StraightKm(e.Latitude, e.Longitude, fix.Latitude, fix.Longitude) / hours <= FastestKmh;
        _agreeing = agrees ? _agreeing + 1 : 1;
        _elsewhere = fix;
        return _agreeing >= FixesToBelieve;
    }

    private void CountTime(RideFix fix, TimeSpan quiet, bool moving)
    {
        if (moving)
        {
            Moving += quiet;
            // Shuffling about at the same tea stall is still one stop.
            if (_standingSince is { } since && fix.At - since >= RealStop && (_stoppedAtKm is not { } before || Km - before > 0.3))
            {
                Stops++;
                _stoppedAtKm = Km;
            }
            _standingSince = null;
        }
        else _standingSince ??= LastAt;
    }

    private void Visit(RideFix fix) => _squares.Add(((int)Math.Floor(fix.Latitude * 10), (int)Math.Floor(fix.Longitude * 10)));
}

/// <summary>Metres climbed and the highest point. GPS height wavers by several metres, so it is smoothed and small waves don't count.</summary>
public sealed class RideClimbMeter
{
    private const double WaveMetres = 20, SmoothSeconds = 20;
    /// <summary>The first heights after starting can be far off.</summary>
    private const int Settle = 5;

    private double? _smooth, _low;
    private DateTimeOffset _at;
    private int _seen;

    public double Metres { get; private set; }
    public double? Highest { get; private set; }

    public void Add(double metres, DateTimeOffset at)
    {
        if (metres is < -200 or > 7000 || ++_seen <= Settle) { if (_seen <= Settle) (_smooth, _at) = (metres, at); return; }
        var weight = 1 - Math.Exp(-(at - _at).TotalSeconds / SmoothSeconds);
        _smooth = _smooth + (metres - _smooth) * Math.Clamp(weight, 0, 1);
        _at = at;
        var now = _smooth!.Value;

        if (Highest is null || now > Highest) Highest = now;
        if (_low is null || now < _low) _low = now;
        else if (now - _low >= WaveMetres)
        {
            Metres += now - _low.Value;
            _low = now;
        }
    }
}

/// <summary>
/// Top speed, the hardest braking, pull-away and cornering, and how smooth the ride was. For the rider alone: it
/// leaves the phone only on a picture the rider shares.
/// </summary>
public sealed class RideForces
{
    private const double G = 9.81;
    /// <summary>More than a road tyre holds: a bad reading.</summary>
    private const double Impossible = 1.3;
    /// <summary>Harder than this feels abrupt to a pillion.</summary>
    private const double HardBraking = 0.35, HardPull = 0.32, HardCorner = 0.55;
    private const double SmoothAfterKm = 5;
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(1.8), TooOld = TimeSpan.FromSeconds(3.5);

    private readonly Queue<RideFix> _recent = new();
    private bool _braking, _pulling, _cornering;

    public double? TopSpeedKmh { get; private set; }
    public double Braking { get; private set; }
    public double Pull { get; private set; }
    public double Cornering { get; private set; }
    public int HardMoments { get; private set; }

    public void Add(RideFix fix)
    {
        if (fix.SpeedKmh is not { } speed || fix.Accuracy > 25) { _recent.Clear(); return; }
        if (_recent.Count > 0 && fix.At - _recent.Last().At > TooOld) _recent.Clear();
        // Two readings in a row, so that one stray one is no record.
        if (_recent.Count > 0) TopSpeedKmh = Math.Max(TopSpeedKmh ?? 0, Math.Min(speed, _recent.Last().SpeedKmh!.Value));

        _recent.Enqueue(fix);
        while (_recent.Count > 2 && fix.At - _recent.ElementAt(1).At >= Window) _recent.Dequeue();
        var from = _recent.Peek();
        var seconds = (fix.At - from.At).TotalSeconds;
        if (seconds < Window.TotalSeconds) return;

        var along = (speed - from.SpeedKmh!.Value) / 3.6 / seconds / G;
        if (Math.Abs(along) <= Impossible)
        {
            Braking = Math.Max(Braking, -along);
            Pull = Math.Max(Pull, along);
            Note(ref _braking, -along, HardBraking);
            Note(ref _pulling, along, HardPull);
        }

        // Below 20 km/h the direction the GPS gives is guesswork.
        if (fix.Heading is not { } now || from.Heading is not { } then || Math.Min(speed, from.SpeedKmh.Value) < 20) { _cornering = false; return; }
        var turn = Math.Abs((now - then + 540) % 360 - 180) * Math.PI / 180;
        var across = (speed + from.SpeedKmh.Value) / 2 / 3.6 * (turn / seconds) / G;
        if (across > Impossible) return;
        Cornering = Math.Max(Cornering, across);
        Note(ref _cornering, across, HardCorner);
    }

    /// <summary>One hard moment, however long it lasts; it is over once well below.</summary>
    private void Note(ref bool inIt, double g, double hard)
    {
        if (!inIt && g >= hard) { inIt = true; HardMoments++; }
        else if (inIt && g < hard * 0.6) inIt = false;
    }

    /// <summary>100 for a ride without a hard moment, 83 with one every 10 km, 50 with five. Null for short rides, or a phone that gives no speed.</summary>
    public int? Smoothness(double km) =>
        TopSpeedKmh is null || km < SmoothAfterKm ? null : (int)Math.Round(100 / (1 + HardMoments / (km / 10) / 5));
}
