using System.Globalization;
using System.Text;
using FingerprintInstruction = System.Func<Esolang.Funge.IFungeExecutionContext, System.Threading.Tasks.ValueTask>;

namespace Esolang.Funge.Fingerprints.Turt;

/// <summary>
/// Provides the standard Funge-98 <c>TURT</c> fingerprint (handprint <c>0x54555254</c>),
/// a simple turtle graphics library capable of rendering drawings as SVG.
/// </summary>
public sealed class TurtleFingerprint : IFingerprint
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
    IReadOnlyDictionary<char, FingerprintInstruction>? _instructions;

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

    /// <inheritdoc/>
    public IReadOnlyDictionary<char, FingerprintInstruction> Instructions
        => _instructions ??= new FingerprintBuilder()
            .Add('A', QueryHeading)
            .Add('B', Back)
            .Add('C', SetPenColor)
            .Add('D', ShowDisplay)
            .Add('E', QueryPen)
            .Add('F', Forward)
            .Add('H', SetHeading)
            .Add('I', PrintDrawing)
            .Add('L', TurnLeft)
            .Add('N', ClearPaper)
            .Add('P', SetPenPosition)
            .Add('Q', QueryPosition)
            .Add('R', TurnRight)
            .Add('T', Teleport)
            .Add('U', QueryBounds)
            .BuildInstructions();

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

    void QueryHeading(IFungeExecutionContext ctx) => ctx.Push(HeadingDegrees);

    void Back(IFungeExecutionContext ctx) => Move(unchecked(-ctx.Pop()));

    void SetPenColor(IFungeExecutionContext ctx)
    {
        TryAddPoint();
        _penColor = ToRgb(ctx.Pop());
    }

    void ShowDisplay(IFungeExecutionContext ctx)
    {
        switch (ctx.Pop())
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

    void QueryPen(IFungeExecutionContext ctx) => ctx.Push(_penDown ? 1 : 0);

    void Forward(IFungeExecutionContext ctx) => Move(ctx.Pop());

    void SetHeading(IFungeExecutionContext ctx) => _headingDegrees = NormalizeHeading(ctx.Pop());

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

    void TurnLeft(IFungeExecutionContext ctx) => _headingDegrees = NormalizeHeading(_headingDegrees - ctx.Pop());

    void ClearPaper(IFungeExecutionContext ctx)
    {
        _backgroundColor = ToRgb(ctx.Pop());
        _segments.Clear();
        _dots.Clear();
        _minX = 0;
        _maxX = 0;
        _minY = 0;
        _maxY = 0;
        _movedWithoutDraw = true;
    }

    void SetPenPosition(IFungeExecutionContext ctx)
    {
        switch (ctx.Pop())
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

    void QueryPosition(IFungeExecutionContext ctx)
    {
        ctx.Push(_x);
        ctx.Push(_y);
    }

    void TurnRight(IFungeExecutionContext ctx) => _headingDegrees = NormalizeHeading(_headingDegrees + ctx.Pop());

    void Teleport(IFungeExecutionContext ctx)
    {
        TryAddPoint();
        var y = ctx.Pop();
        var x = ctx.Pop();
        _x = ClampCoordinate(x);
        _y = ClampCoordinate(y);
        _movedWithoutDraw = true;
    }

    static void QueryBounds(IFungeExecutionContext ctx)
    {
        ctx.Push(MinCoordinate);
        ctx.Push(MinCoordinate);
        ctx.Push(MaxCoordinate);
        ctx.Push(MaxCoordinate);
    }
}
