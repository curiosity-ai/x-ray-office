using System.Globalization;
using System.Text;
using XRay.Office.Core.Documents;
using XRay.Office.Core.Threading;
using Shouldly;

namespace XRay.Office.Vector.Tests;

/// <summary>
/// The wall-clock limit on one embedded drawing: on by default, off on request, and never in the way
/// of the caller's own token.
/// </summary>
public class TimeLimitTests
{
    private const int Shapes = 2000;

    private static readonly VectorLimits OneTick = VectorLimits.Default with { TimeLimit = TimeSpan.FromTicks(1) };

    public static TheoryData<string> Formats => ["svg", "emf", "wmf"];

    private static byte[] Drawing(string format)
    {
        if (format == "emf")
        {
            EmfBuilder emf = new EmfBuilder().SolidBrush(1, 0, 0, 0).Select(1);
            for (int i = 0; i < Shapes; i++) emf.Rectangle(i, 0, i + 1, 10);
            return emf.Build();
        }

        if (format == "wmf")
        {
            WmfBuilder wmf = new();
            for (int i = 0; i < Shapes; i++) wmf.Rectangle((short)i, 0, (short)(i + 1), 10);
            return wmf.Build();
        }

        StringBuilder svg = new("""<svg xmlns="http://www.w3.org/2000/svg" width="500" height="500">""");
        for (int i = 0; i < Shapes; i++)
            svg.Append(CultureInfo.InvariantCulture, $"""<rect x="{i % 500}" y="0" width="1" height="1" fill="#000000"/>""");
        return Encoding.UTF8.GetBytes(svg.Append("</svg>").ToString());
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void ADrawingThatTakesTooLongIsCutShort(string format)
        => VectorImages.Decode(Drawing(format), OneTick).IsTruncated.ShouldBeTrue();

    [Theory]
    [MemberData(nameof(Formats))]
    public void WithTheTimeLimitsOffItIsDecodedWhole(string format)
    {
        using IDisposable scope = OfficeOperation.Begin(layout: new LayoutOptions { EnforceTimeLimits = false });

        VectorImage image = VectorImages.Decode(Drawing(format), OneTick);

        image.IsTruncated.ShouldBeFalse();
        image.Content.Count.ShouldBeGreaterThanOrEqualTo(Shapes);
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void ALimitOfZeroIsNoLimit(string format)
        => VectorImages.Decode(Drawing(format), OneTick with { TimeLimit = TimeSpan.Zero }).IsTruncated.ShouldBeFalse();

    [Theory]
    [MemberData(nameof(Formats))]
    public void TheCallersTokenStopsADecodeWithTheTimeLimitsOff(string format)
    {
        byte[] drawing = Drawing(format);
        using CancellationTokenSource source = new();
        using IDisposable scope = OfficeOperation.Begin(
            layout: new LayoutOptions { EnforceTimeLimits = false }, cancellationToken: source.Token);
        source.Cancel();

        Should.Throw<OperationCanceledException>(() => VectorImages.Decode(drawing));
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void TheCountLimitsStayInForceWithTheTimeLimitsOff(string format)
    {
        using IDisposable scope = OfficeOperation.Begin(layout: new LayoutOptions { EnforceTimeLimits = false });

        VectorImages.Decode(Drawing(format), VectorLimits.Default with { MaxCommands = 100 }).IsTruncated.ShouldBeTrue();
    }
}
