using System.Globalization;
using System.Text;

namespace Esolang.Funge.Fingerprints.Turt;

/// <summary>
/// Provides the standard Funge-98 <c>TURT</c> fingerprint (handprint <c>0x54555254</c>),
/// a simple turtle graphics library capable of rendering drawings as SVG.
/// </summary>
public sealed partial class TurtleFingerprint : IFingerprint, IFingerprintStateCapture
{
    readonly struct Segment(int fromX, int fromY, int toX, int toY, uint color)
    {
        public int FromX { get; } = fromX;
        public int FromY { get; } = fromY;
        public int ToX { get; } = toX;
        public int ToY { get; } = toY;
        public uint Color { get; } = color;
    }

    readonly struct Dot(int x, int y, uint color)
    {
        public int X { get; } = x;
        public int Y { get; } = y;
        public uint Color { get; } = color;
    }

    /// <summary>
    /// Gets the default name of the fingerprint, which is <c>"TURT"</c>.
    /// </summary>
    public const string NAME = "TURT";

    /// <summary>
    /// Gets the default output filename used by the <c>I</c> instruction when no custom output callback is provided.
    /// </summary>
    public const string DefaultOutputPath = "funge_TURT.svg";

    /// <summary>
    /// Gets the minimum valid turtle coordinate value.
    /// </summary>
    public const int MinCoordinate = -163839998;

    /// <summary>
    /// Gets the maximum valid turtle coordinate value.
    /// </summary>
    public const int MaxCoordinate = 163839998;

    readonly Action<string>? _onPrintSvg;
    readonly bool _writeFileOnPrint;
    readonly List<Segment> _segments = [];
    readonly List<Dot> _dots = [];

    double _headingDegrees;
    int _x;
    int _y;
    int _minX;
    int _maxX;
    int _minY;
    int _maxY;
    uint _penColor;
    uint? _backgroundColor;
    bool _penDown;
    bool _movedWithoutDraw = true;

    /// <summary>
    /// Initializes a new instance of <see cref="TurtleFingerprint"/>.
    /// </summary>
    /// <param name="name">Optional custom fingerprint name (defaults to <c>"TURT"</c>).</param>
    public TurtleFingerprint(string? name = null)
        : this(name, outputPath: null, onPrintSvg: null)
    {
    }

    /// <summary>
    /// Initializes a new instance of <see cref="TurtleFingerprint"/> with custom SVG output handling.
    /// </summary>
    /// <param name="name">Optional custom fingerprint name (defaults to <c>"TURT"</c>).</param>
    /// <param name="outputPath">Optional file path written when <c>I</c> executes. Defaults to <see cref="DefaultOutputPath"/> when <paramref name="onPrintSvg"/> is <see langword="null"/>.</param>
    /// <param name="onPrintSvg">Optional callback invoked with the generated SVG markup when <c>I</c> executes.</param>
    public TurtleFingerprint(string? name, string? outputPath, Action<string>? onPrintSvg)
    {
        Handprint = FingerprintHandprint.Compute(name ?? NAME);
        OutputPath = outputPath ?? DefaultOutputPath;
        _onPrintSvg = onPrintSvg;
        _writeFileOnPrint = outputPath is not null || onPrintSvg is null;
    }

    /// <inheritdoc/>
    public int Handprint { get; }

    /// <summary>Gets or sets the output file path used by the <c>I</c> instruction.</summary>
    public string OutputPath { get; set; }

    /// <summary>Gets the turtle's current X coordinate.</summary>
    public int X => _x;

    /// <summary>Gets the turtle's current Y coordinate.</summary>
    public int Y => _y;

    /// <summary>Gets the turtle's current heading in degrees (0 = East, increasing clockwise).</summary>
    public int HeadingDegrees => NormalizeHeadingInt(_headingDegrees);

    /// <summary>Gets a value indicating whether the pen is currently down.</summary>
    public bool IsPenDown => _penDown;

    /// <summary>Gets the current 24-bit RGB pen colour.</summary>
    public uint PenColor => _penColor;

    /// <summary>Gets the current 24-bit RGB background colour, or <see langword="null"/> if transparent/unset.</summary>
    public uint? BackgroundColor => _backgroundColor;

    /// <summary>
    /// Renders the current turtle drawing as an SVG 1.1 document string.
    /// </summary>
    public string ToSvg()
    {
        TryAddPoint();

        const int padding = 1;
        var minX = _minX - padding;
        var minY = _minY - padding;
        var width = _maxX - _minX + 2 * padding;
        var height = _maxY - _minY + 2 * padding;

        var sb = new StringBuilder();
        sb.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"no\"?>");
        sb.Append("<svg version=\"1.1\" baseProfile=\"full\" xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"");
        sb.Append(minX.ToString(CultureInfo.InvariantCulture));
        sb.Append(' ');
        sb.Append(minY.ToString(CultureInfo.InvariantCulture));
        sb.Append(' ');
        sb.Append(width.ToString(CultureInfo.InvariantCulture));
        sb.Append(' ');
        sb.Append(height.ToString(CultureInfo.InvariantCulture));
        sb.AppendLine("\">");
        sb.AppendLine("  <defs><style type=\"text/css\">path{fill:none;stroke-width:0.5px;stroke-linecap:round;stroke-linejoin:round}</style></defs>");

        if (_backgroundColor is { } bg)
        {
            sb.Append("  <rect style=\"fill:");
            sb.Append(ToCssColor(bg));
            sb.Append(";stroke:none\" x=\"");
            sb.Append(minX.ToString(CultureInfo.InvariantCulture));
            sb.Append("\" y=\"");
            sb.Append(minY.ToString(CultureInfo.InvariantCulture));
            sb.Append("\" width=\"");
            sb.Append(width.ToString(CultureInfo.InvariantCulture));
            sb.Append("\" height=\"");
            sb.Append(height.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("\" />");
        }

        if (_segments.Count > 0)
        {
            var i = 0;
            while (i < _segments.Count)
            {
                var color = _segments[i].Color;
                var path = new StringBuilder();
                int? lastX = null;
                int? lastY = null;
                while (i < _segments.Count && _segments[i].Color == color)
                {
                    var seg = _segments[i];
                    if (lastX != seg.FromX || lastY != seg.FromY)
                    {
                        path.Append('M');
                        path.Append(seg.FromX.ToString(CultureInfo.InvariantCulture));
                        path.Append(',');
                        path.Append(seg.FromY.ToString(CultureInfo.InvariantCulture));
                        path.Append(' ');
                    }

                    path.Append('L');
                    path.Append(seg.ToX.ToString(CultureInfo.InvariantCulture));
                    path.Append(',');
                    path.Append(seg.ToY.ToString(CultureInfo.InvariantCulture));
                    path.Append(' ');
                    lastX = seg.ToX;
                    lastY = seg.ToY;
                    i++;
                }

                sb.Append("  <path style=\"stroke:");
                sb.Append(ToCssColor(color));
                sb.Append("\" d=\"");
                sb.Append(path.ToString().TrimEnd());
                sb.AppendLine("\" />");
            }
        }

        foreach (var dot in _dots)
        {
            sb.Append("  <circle cx=\"");
            sb.Append(dot.X.ToString(CultureInfo.InvariantCulture));
            sb.Append("\" cy=\"");
            sb.Append(dot.Y.ToString(CultureInfo.InvariantCulture));
            sb.Append("\" r=\"0.25\" fill=\"");
            sb.Append(ToCssColor(dot.Color));
            sb.AppendLine("\" />");
        }

        sb.AppendLine("</svg>");
        return sb.ToString();
    }

    static double NormalizeHeading(double degrees)
    {
        var normalized = degrees % 360.0;
        if (normalized < 0.0)
            normalized += 360.0;
        return normalized;
    }

    static int NormalizeHeadingInt(double degrees)
    {
        var rounded = (int)Math.Round(NormalizeHeading(degrees));
        return rounded == 360 ? 0 : rounded;
    }

    static uint ToRgb(int value) => unchecked((uint)value) & 0x00FFFFFFu;

    static string ToCssColor(uint rgb) => string.Format(CultureInfo.InvariantCulture, "#{0:x6}", rgb & 0x00FFFFFFu);

    static int ClampCoordinate(long value)
    {
        if (value > MaxCoordinate)
            return MaxCoordinate;
        if (value < MinCoordinate)
            return MinCoordinate;
        return (int)value;
    }

    void UpdateBounds(int x, int y)
    {
        if (x < _minX) _minX = x;
        if (x > _maxX) _maxX = x;
        if (y < _minY) _minY = y;
        if (y > _maxY) _maxY = y;
    }

    void TryAddPoint()
    {
        if (!_movedWithoutDraw || !_penDown)
            return;

        for (var i = 0; i < _dots.Count; i++)
        {
            if (_dots[i].X == _x && _dots[i].Y == _y)
            {
                _dots[i] = new Dot(_x, _y, _penColor);
                return;
            }
        }

        _dots.Add(new Dot(_x, _y, _penColor));
        UpdateBounds(_x, _y);
    }

    void Move(int distance)
    {
        var rad = _headingDegrees * (Math.PI / 180.0);
        var dx = (int)Math.Round(Math.Cos(rad) * distance);
        var dy = (int)Math.Round(Math.Sin(rad) * distance);
        var prevX = _x;
        var prevY = _y;

        _x = ClampCoordinate((long)_x + dx);
        _y = ClampCoordinate((long)_y + dy);

        if (_penDown)
        {
            UpdateBounds(prevX, prevY);
            UpdateBounds(_x, _y);
            _segments.Add(new Segment(prevX, prevY, _x, _y, _penColor));
            _movedWithoutDraw = false;
        }
        else
        {
            _movedWithoutDraw = true;
        }
    }

    [FingerprintInstruction('A', Description = "— heading — Query current heading in degrees (0 = East, increasing clockwise).")]
    int QueryHeading() => HeadingDegrees;

    [FingerprintInstruction('B', Description = "distance — Move backward by distance units.")]
    void Back(int distance) => Move(unchecked(-distance));

    [FingerprintInstruction('C', Description = "rgb — Set 24-bit RGB pen colour.")]
    void SetPenColor(int color)
    {
        TryAddPoint();
        _penColor = ToRgb(color);
    }

    [FingerprintInstruction('D', Effects = FingerprintEffects.MayReflect, Description = "flag — Show display (0 = off, 1 = on). Reflects for other values.")]
    void ShowDisplay(int mode, IFungeExecutionContext ctx)
    {
        switch (mode)
        {
            case 0:
                break;
            case 1:
                TryAddPoint();
                break;
            default:
                ctx.Reflect();
                break;
        }
    }

    [FingerprintInstruction('E', Description = "— pen — Query pen state (0 = up, 1 = down).")]
    int QueryPen() => _penDown ? 1 : 0;

    [FingerprintInstruction('F', Description = "distance — Move forward by distance units.")]
    void Forward(int distance) => Move(distance);

    [FingerprintInstruction('H', Description = "angle — Set heading in degrees (0 = East).")]
    void SetHeading(int degrees) => _headingDegrees = NormalizeHeading(degrees);

    [FingerprintInstruction('I', Effects = FingerprintEffects.Output | FingerprintEffects.FileSystem | FingerprintEffects.MayReflect,
        Description = "Render current drawing as SVG (invokes callback if configured and/or writes to OutputPath, defaulting to funge_TURT.svg).")]
    void PrintDrawing(IFungeExecutionContext ctx)
    {
        try
        {
            var svg = ToSvg();
            _onPrintSvg?.Invoke(svg);
            if (_writeFileOnPrint)
                File.WriteAllText(OutputPath, svg, Encoding.UTF8);
        }
        catch
        {
            ctx.Reflect();
        }
    }

    [FingerprintInstruction('L', Description = "angle — Turn left (counter-clockwise) by angle degrees.")]
    void TurnLeft(int degrees) => _headingDegrees = NormalizeHeading(_headingDegrees - degrees);

    [FingerprintInstruction('N', Description = "rgb — Clear paper and set 24-bit RGB background colour.")]
    void ClearPaper(int color)
    {
        _backgroundColor = ToRgb(color);
        _segments.Clear();
        _dots.Clear();
        _minX = 0;
        _maxX = 0;
        _minY = 0;
        _maxY = 0;
        _movedWithoutDraw = true;
    }

    [FingerprintInstruction('P', Effects = FingerprintEffects.MayReflect,
        Description = "state — Set pen position (0 = up, 1 = down). Reflects for other values.")]
    void SetPenPosition(int position, IFungeExecutionContext ctx)
    {
        switch (position)
        {
            case 0:
                TryAddPoint();
                _penDown = false;
                break;
            case 1:
                _penDown = true;
                break;
            default:
                ctx.Reflect();
                break;
        }
    }

    [FingerprintInstruction('Q', Description = "— x y — Query current turtle position.")]
    void QueryPosition(IFungeExecutionContext ctx)
    {
        ctx.Push(_x);
        ctx.Push(_y);
    }

    [FingerprintInstruction('R', Description = "angle — Turn right (clockwise) by angle degrees.")]
    void TurnRight(int degrees) => _headingDegrees = NormalizeHeading(_headingDegrees + degrees);

    [FingerprintInstruction('T', Description = "x y — Teleport to (x, y) without drawing (0 0 T returns to origin).")]
    void Teleport(int y, int x)
    {
        TryAddPoint();
        _x = ClampCoordinate(x);
        _y = ClampCoordinate(y);
        _movedWithoutDraw = true;
    }

    [FingerprintInstruction('U', Description = "— minX minY maxX maxY — Query drawable coordinate bounds.")]
    static void QueryBounds(IFungeExecutionContext ctx)
    {
        ctx.Push(MinCoordinate);
        ctx.Push(MinCoordinate);
        ctx.Push(MaxCoordinate);
        ctx.Push(MaxCoordinate);
    }

    // The drawing is plain values, so it captures in full: a key -1
    // header entry (heading degrees as IEEE 754 bits, position, bounds,
    // pen/background colors with -1 for unset background, pen-down and
    // moved-without-draw flags), then one key -2 entry per segment
    // (from/to coordinates and color) and one key -3 entry per dot.
    /// <inheritdoc/>
    public bool TryCaptureState(out IReadOnlyList<FingerprintStateEntry> entries)
    {
        var captured = new List<FingerprintStateEntry>
        {
            new(-1,
            [
                BitConverter.DoubleToInt64Bits(_headingDegrees),
                _x, _y, _minX, _maxX, _minY, _maxY,
                _penColor,
                _backgroundColor is { } background ? background : -1L,
                _penDown ? 1L : 0L,
                _movedWithoutDraw ? 1L : 0L,
            ]),
        };
        captured.AddRange(_segments.Select(static segment => new FingerprintStateEntry(
            -2, [segment.FromX, segment.FromY, segment.ToX, segment.ToY, segment.Color])));
        captured.AddRange(_dots.Select(static dot => new FingerprintStateEntry(
            -3, [dot.X, dot.Y, dot.Color])));
        entries = captured;
        return true;
    }

    /// <inheritdoc/>
    public void RestoreState(IReadOnlyList<FingerprintStateEntry> entries)
    {
        if (entries is null)
            throw new ArgumentNullException(nameof(entries));
        long[]? header = null;
        var segments = new List<Segment>();
        var dots = new List<Dot>();
        foreach (var entry in entries)
        {
            switch (entry.Key)
            {
                case -1 when header is null && entry.Values.Count == 11:
                    header = [.. entry.Values];
                    break;
                case -2 when entry.Values.Count == 5
                    && entry.Values.Take(4).All(static v => v is >= int.MinValue and <= int.MaxValue)
                    && entry.Values[4] is >= 0 and <= uint.MaxValue:
                    segments.Add(new Segment(
                        (int)entry.Values[0], (int)entry.Values[1],
                        (int)entry.Values[2], (int)entry.Values[3],
                        (uint)entry.Values[4]));
                    break;
                case -3 when entry.Values.Count == 3
                    && entry.Values.Take(2).All(static v => v is >= int.MinValue and <= int.MaxValue)
                    && entry.Values[2] is >= 0 and <= uint.MaxValue:
                    dots.Add(new Dot(
                        (int)entry.Values[0], (int)entry.Values[1], (uint)entry.Values[2]));
                    break;
                default:
                    throw new ArgumentException("Invalid TURT state entry.", nameof(entries));
            }
        }
        if (header is null
            || header.Skip(1).Take(6).Any(static v => v is < int.MinValue or > int.MaxValue)
            || header[7] is < 0 or > uint.MaxValue
            || header[8] is < -1 or > uint.MaxValue
            || header[9] is not (0 or 1)
            || header[10] is not (0 or 1)
            || header[3] > header[4] || header[5] > header[6]
            || !IsFinite(BitConverter.Int64BitsToDouble(header[0])))
            throw new ArgumentException("Invalid TURT state entry.", nameof(entries));

        _headingDegrees = NormalizeHeading(BitConverter.Int64BitsToDouble(header[0]));
        _x = (int)header[1];
        _y = (int)header[2];
        _minX = (int)header[3];
        _maxX = (int)header[4];
        _minY = (int)header[5];
        _maxY = (int)header[6];
        _penColor = (uint)header[7];
        _backgroundColor = header[8] < 0 ? null : (uint)header[8];
        _penDown = header[9] == 1;
        _movedWithoutDraw = header[10] == 1;
        _segments.Clear();
        _segments.AddRange(segments);
        _dots.Clear();
        _dots.AddRange(dots);
    }

    // double.IsFinite is not available on netstandard2.0.
    static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}
