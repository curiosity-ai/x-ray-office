using System.Buffers.Binary;
using System.Text;
using XRay.Office.Core.Geometry;
using XRay.Office.Core.Units;
using XRay.Office.MsBinary.Escher;
using XRay.Office.WordProcessing.Layout;
using XRay.Office.WordProcessing.Ww8;
using Shouldly;

namespace XRay.Office.WordProcessing.Tests;

/// <summary>
/// What an Escher shape in a DOC is drawn as: its type's outline, its handles, its turn, its line and
/// which way its text runs.
/// </summary>
/// <remarks>
/// All of them were read for a picture's sake or not at all, so an ellipse, an arrow and a callout were
/// each a rectangle, and the one whose fill hid the next could not be told from a panel (words-03).
/// </remarks>
public sealed class DocShapeOutlineTests
{
    private const ushort Rotation = 4;
    private const ushort TextFlow = 136;
    private const ushort Adjust = 327;
    private const ushort LineBooleans = 511;

    /// <summary>The numbered type is the DrawingML preset LibreOffice's table pairs it with.</summary>
    [Theory]
    [InlineData(2, "roundRect")]
    [InlineData(3, "ellipse")]
    [InlineData(13, "rightArrow")]
    [InlineData(61, "wedgeRectCallout")]
    [InlineData(1, null)]
    [InlineData(202, null)]
    public void AShapesTypeIsItsOutline(int type, string? preset)
    {
        Built(type).Preset.ShouldBe(preset);
        Member(type).Preset.ShouldBe(preset);
    }

    /// <summary>
    /// A handle is stated in 21600ths there and in hundred-thousandths here, and a callout's from the
    /// corner there and from the middle here.
    /// </summary>
    [Fact]
    public void TheHandlesAreConverted()
    {
        Built(2, (Adjust, 5400)).Adjustments.ShouldNotBeNull()["adj"].ShouldBe(25000, 0.5);

        IReadOnlyDictionary<string, double> tail =
            Built(61, (Adjust, 21600), (Adjust + 1, -10800)).Adjustments.ShouldNotBeNull();
        tail["adj1"].ShouldBe(50000, 0.5);
        tail["adj2"].ShouldBe(-100000, 0.5);

        // A pentagon's point is a quarter of its width there, stated or not, and half its height by default here.
        Built(15).Adjustments.ShouldNotBeNull()["adj"].ShouldBe(75000, 0.5);
        Built(55, (Adjust, 10800)).Adjustments.ShouldNotBeNull()["adj"].ShouldBe(150000, 0.5);
    }

    /// <summary>A flip turns the outline over; the trapezoid's preset is the type upside down.</summary>
    [Fact]
    public void AFlipIsTheOutlines()
    {
        PageFrame frame = Built(13, flags: EscherShapeAttributes.FlipHorizontal);
        frame.MirrorsOutlineAcross.ShouldBeTrue();
        frame.MirrorsOutlineDown.ShouldBeFalse();

        Built(8).MirrorsOutlineDown.ShouldBeTrue();
        Built(8, flags: EscherShapeAttributes.FlipVertical).MirrorsOutlineDown.ShouldBeFalse();
    }

    /// <summary>
    /// A shape that says nothing about its line has one, except the picture frame, which has none.
    /// </summary>
    /// <remarks>Every picture in a DOC had a black box round it (words-10).</remarks>
    [Fact]
    public void OnlyAPictureFrameIsUnstrokedByDefault()
    {
        Built(75).BorderColour.ShouldBeNull();
        Built(1).BorderColour.ShouldNotBeNull();
        Built(75, (LineBooleans, 0x00080008)).BorderColour.ShouldNotBeNull();
        Built(1, (LineBooleans, 0x00080000)).BorderColour.ShouldBeNull();
    }

    /// <summary>
    /// A shape turned past 45 degrees states the rectangle it covers, and its own is that with its sides
    /// changed over about the same middle.
    /// </summary>
    [Theory]
    [InlineData(30, 3000, 1000, 0, 0)]
    [InlineData(90, 1000, 3000, 1000, -1000)]
    [InlineData(-90, 1000, 3000, 1000, -1000)]
    [InlineData(180, 3000, 1000, 0, 0)]
    public void ATurnedShapeIsTurnedInItsOwnRectangle(int degrees, int width, int height, int right, int down)
    {
        foreach (PageFrame frame in (PageFrame[])[Built(1, (Rotation, degrees << 16)), Member(1, (Rotation, degrees << 16))])
        {
            frame.RotationDegrees.ShouldBe((degrees + 360) % 360, 0.001);
            frame.Size.Width.ShouldBe(Length.FromTwips(width));
            frame.Size.Height.ShouldBe(Length.FromTwips(height));
            (frame.HorizontalOffset + frame.GroupOffset.X).ShouldBe(Length.FromTwips(right));
            (frame.VerticalOffset + frame.GroupOffset.Y).ShouldBe(Length.FromTwips(down));
        }
    }

    /// <summary><c>txflTextFlow</c>: which way the words of a text box run.</summary>
    [Theory]
    [InlineData(0, CellTextDirection.LeftToRight)]
    [InlineData(1, CellTextDirection.TopToBottomRightToLeft)]
    [InlineData(2, CellTextDirection.BottomToTopLeftToRight)]
    [InlineData(3, CellTextDirection.TopToBottomRightToLeft)]
    [InlineData(4, CellTextDirection.LeftToRight)]
    public void ATextFlowTurnsTheBoxesText(int flow, CellTextDirection expected)
    {
        Built(202, (TextFlow, flow)).TextDirection.ShouldBe(expected);
        Member(202, (TextFlow, flow)).TextDirection.ShouldBe(expected);
    }

    /// <summary>A WordArt's words are a property of the shape, and are drawn as its outline.</summary>
    /// <remarks>The title across a newsletter's masthead was an empty white box (words-10).</remarks>
    [Fact]
    public void WordArtIsDrawnAsItsWords()
    {
        byte[] words = Encoding.Unicode.GetBytes("Knowledge Notes\0");
        byte[] stated =
        [
            .. Entry(0x8000 | 192, words.Length), .. Entry(255, 0x4000_4000), .. words,
        ];
        EscherShape shape = new()
        {
            ShapeId = 7, ShapeType = 136, Properties = EscherPropertyTable.Read(stated, 2),
        };

        LayoutFonts fonts = new();
        PageFrame plain = Built(136);
        plain.FillOutline.ShouldBeNull();

        PageFrame drawn = Ww8Fontwork.Apply(plain, shape, fonts);
        drawn.FillOutline.ShouldNotBeNull();
        drawn.Size.ShouldBe(plain.Size, "only a watermark's height is measured afresh");
        drawn.Fill.ShouldBe(plain.Fill, "the fill is the letters'");

        static byte[] Entry(int id, int value)
            => [.. BitConverter.GetBytes((ushort)id), .. BitConverter.GetBytes(value)];
    }

    private static PageFrame Built(
        int type, params (int Id, int Value)[] properties) => Built(type, default, properties);

    private static PageFrame Built(
        int type, EscherShapeAttributes flags, params (int Id, int Value)[] properties)
        => Ww8Frames.Build(
            new Ww8ShapeAnchor(
                Position: 0, ShapeId: 7, Left: 0, Top: 0, Right: 3000, Bottom: 1000,
                HorizontalOrigin: Ww8ShapeOrigin.Page, VerticalOrigin: Ww8ShapeOrigin.Page,
                Wrap: 3, WrapSide: 0, IsPageRelative: false, IsBelowText: false, IsHeaderAnchor: false),
            Shape(type, flags, properties), offset: 0, []).ShouldNotBeNull();

    private static PageFrame Member(int type, params (int Id, int Value)[] properties)
        => Ww8Frames.Member(
            new PageFrame { Size = DocSize.Empty, Wrap = TextWrap.Through },
            Shape(type, default, properties),
            (X: 0, Y: 0, Width: 3000, Height: 1000), [], default).ShouldNotBeNull();

    private static EscherShape Shape(int type, EscherShapeAttributes flags, (int Id, int Value)[] properties)
    {
        byte[] stated = new byte[6 * properties.Length];
        for (int i = 0; i < properties.Length; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(stated.AsSpan(6 * i), (ushort)properties[i].Id);
            BinaryPrimitives.WriteInt32LittleEndian(stated.AsSpan((6 * i) + 2), properties[i].Value);
        }

        return new EscherShape
        {
            ShapeId = 7,
            ShapeType = (ushort)type,
            Flags = flags,
            Properties = EscherPropertyTable.Read(stated, properties.Length),
        };
    }
}
