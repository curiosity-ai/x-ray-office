namespace XRay.Office.Presentations.OpenDocument;

/// <summary>
/// Finds the way a connector takes between two shapes, when the file does not say.
/// </summary>
/// <remarks>
/// <para>
/// A port of <c>SdrEdgeObj::ImpCalcEdgeTrack</c> and what it calls
/// (<c>svx/source/svdraw/svdoedge.cxx</c>:215-292 and 625-1610), kept close to the original because
/// every detail of it is a preference between routes that are all legal: every pair of exits is
/// tried, each route gets a cost, and the cheapest one is drawn. Another rule would draw another
/// line through the same two points.
/// </para>
/// <para>
/// Numbers are hundredths of a millimetre, as they are there, integer division included. Angles are
/// degrees: 0 leaves to the right, 90 upwards, 180 to the left, 270 downwards.
/// </para>
/// </remarks>
internal static class OdpConnectorRouting
{
    /// <summary>The four kinds of <c>draw:type</c>.</summary>
    public enum Kind
    {
        /// <summary><c>standard</c>: right angles.</summary>
        Orthogonal,

        /// <summary><c>lines</c>: a straight line between two short stubs.</summary>
        Bent,

        /// <summary><c>line</c>: one straight line.</summary>
        Straight,

        /// <summary><c>curve</c>: the right-angled way, rounded into a curve.</summary>
        Curved,
    }

    /// <summary>The directions a line may leave a point in.</summary>
    [Flags]
    public enum Escape
    {
        /// <summary>Whichever the nearest edge of the shape suggests.</summary>
        Smart = 0,

        /// <summary>To the left.</summary>
        Left = 1,

        /// <summary>To the right.</summary>
        Right = 2,

        /// <summary>Upwards.</summary>
        Up = 4,

        /// <summary>Downwards.</summary>
        Down = 8,

        /// <summary>Either side.</summary>
        Horizontal = Left | Right,

        /// <summary>Upwards or downwards.</summary>
        Vertical = Up | Down,

        /// <summary>Any.</summary>
        All = Horizontal | Vertical,
    }

    /// <summary>A rectangle in hundredths of a millimetre.</summary>
    public readonly record struct Box(long Left, long Top, long Right, long Bottom)
    {
        /// <summary>The middle.</summary>
        public Spot Centre => new((Left + Right) / 2, (Top + Bottom) / 2);

        /// <summary>The rectangle grown by a distance on each side.</summary>
        public Box Grown(long horizontally, long vertically) => new(
            Left - horizontally, Top - vertically, Right + horizontally, Bottom + vertically);
    }

    /// <summary>A point in hundredths of a millimetre.</summary>
    public readonly record struct Spot(long X, long Y);

    /// <summary>One of a route's points, and whether it is a control point of a curve.</summary>
    public readonly record struct Node(Spot At, bool IsControl);

    /// <summary>One end of the connector.</summary>
    /// <param name="Exits">
    /// Where the line may leave: one point, or the four sides' middles when the file names no glue
    /// point.
    /// </param>
    /// <param name="Snap">The connected shape's own rectangle, or null for a loose end.</param>
    /// <param name="Bounds">The same with half its line's width round it.</param>
    /// <param name="ClearHorizontal">The room to keep beside the shape.</param>
    /// <param name="ClearVertical">The room to keep above and below it.</param>
    public readonly record struct End(
        IReadOnlyList<(Spot At, Escape Escape)> Exits,
        Box? Snap,
        Box? Bounds,
        long ClearHorizontal,
        long ClearVertical);

    private const int NoMiddle = -1;

    private struct Info
    {
        public int Angle1, Angle2, Lines1, Lines2, Middle;
        public Spot First2, First3, Second2, Second3, MiddleLine;
        public bool Ooxml;
    }

    private enum Line { First2, First3, Second2, Second3, Middle }

    /// <summary>Routes a connector.</summary>
    /// <param name="kind">Its <c>draw:type</c>.</param>
    /// <param name="start">Where it starts.</param>
    /// <param name="end">Where it ends.</param>
    /// <param name="skew">
    /// <c>draw:line-skew</c>: how far up to three of the segments are moved from where the routing
    /// puts them.
    /// </param>
    /// <param name="ooxmlCurve">
    /// Whether a curve bends the way an OOXML <c>curvedConnector</c> does, which is LibreOffice's
    /// assumption for one whose path is not stated (<c>xmloff/source/draw/ximpshap.cxx</c>:1783).
    /// </param>
    public static List<Node> Route(
        Kind kind, End start, End end, IReadOnlyList<long> skew, bool ooxmlCurve)
    {
        Info info = new() { Middle = NoMiddle, Ooxml = ooxmlCurve };

        // Twice, as after an import: which segment a skew moves depends on the shape of the route, so
        // the first pass finds the shape and the second one draws it.
        if (skew.Any(value => value != 0))
        {
            Best(kind, start, end, ref info);
            Apply(kind, skew, ref info);
        }

        return Best(kind, start, end, ref info);
    }

    private static List<Node> Best(Kind kind, End start, End end, ref Info info)
    {
        List<Node> best = [];
        ulong bestCost = 0xFFFFFFFF;
        Info bestInfo = info;

        foreach ((Spot at1, Escape escape1) in start.Exits)
        {
            Box bound1 = start.Bounds ?? new Box(at1.X, at1.Y, at1.X, at1.Y);
            Box clear1 = bound1.Grown(start.ClearHorizontal, start.ClearVertical);
            Escape exits1 = Exits(escape1, start, at1);

            foreach ((Spot at2, Escape escape2) in end.Exits)
            {
                Box bound2 = end.Bounds ?? new Box(at2.X, at2.Y, at2.X, at2.Y);
                Box clear2 = bound2.Grown(end.ClearHorizontal, end.ClearVertical);
                Escape exits2 = Exits(escape2, end, at2);

                for (int angle1 = 0; angle1 < 360; angle1 += 90)
                {
                    if ((exits1 & Direction(angle1)) == 0) continue;

                    for (int angle2 = 0; angle2 < 360; angle2 += 90)
                    {
                        if ((exits2 & Direction(angle2)) == 0) continue;

                        Info tried = info;
                        List<Node> route = Track(
                            kind, at1, angle1, bound1, clear1, at2, angle2, bound2, clear2,
                            out ulong cost, ref tried);
                        if (cost >= bestCost) continue;

                        (best, bestCost, bestInfo) = (route, cost, tried);
                    }
                }
            }
        }

        info = bestInfo;
        return best;
    }

    private static Escape Exits(Escape stated, End end, Spot at)
        => end.Snap is not { } snap ? Escape.All
            : stated == Escape.Smart ? Nearest(snap, at)
            : stated;

    private static Escape Direction(int angle) => angle switch
    {
        0 => Escape.Right,
        90 => Escape.Up,
        180 => Escape.Left,
        _ => Escape.Down,
    };

    // ImpCalcEscAngle: the side a point is nearest to, both at a corner, all of them in the middle.
    private static Escape Nearest(Box box, Spot at)
    {
        long left = at.X - box.Left, top = at.Y - box.Top;
        long right = box.Right - at.X, bottom = box.Bottom - at.Y;
        bool middleX = Math.Abs(left - right) < 2, middleY = Math.Abs(top - bottom) < 2;
        long dx = Math.Min(left, right), dy = Math.Min(top, bottom);

        if (middleX && middleY) return Escape.All;
        if (Math.Abs(dx - dy) < 2)
        {
            Escape both = (left < right ? Escape.Left : Escape.Right)
                | (top < bottom ? Escape.Up : Escape.Down);
            if (middleY) both |= Escape.Vertical;
            if (middleX) both |= Escape.Horizontal;
            return both;
        }

        if (dx < dy)
            return middleX ? Escape.Horizontal : left < right ? Escape.Left : Escape.Right;

        return middleY ? Escape.Vertical : top < bottom ? Escape.Up : Escape.Down;
    }

    // ImpSetAttrToEdgeInfo: hands the stated distances out to the segments the route has, in order.
    private static void Apply(Kind kind, IReadOnlyList<long> skew, ref Info info)
    {
        long At(int index) => index < skew.Count ? skew[index] : 0;

        if (kind == Kind.Bent)
        {
            info.First2 = Horizontal(info.Angle1) ? new Spot(At(0), 0) : new Spot(0, At(0));
            info.Second2 = Horizontal(info.Angle2) ? new Spot(At(1), 0) : new Spot(0, At(1));
            return;
        }

        if (kind == Kind.Straight) return;

        int next = 0;
        if (info.Lines1 >= 2) info.First2 = Offset(Line.First2, At(next++), info);
        if (info.Lines1 >= 3) info.First3 = Offset(Line.First3, At(next++), info);
        if (info.Middle != NoMiddle) info.MiddleLine = Offset(Line.Middle, At(next++), info);
        if (info.Lines2 >= 3) info.Second3 = Offset(Line.Second3, At(next++), info);
        if (info.Lines2 >= 2) info.Second2 = Offset(Line.Second2, At(next), info);
    }

    private static Spot Offset(Line line, long value, in Info info)
        => IsHorizontal(line, info) ? new Spot(0, value) : new Spot(value, 0);

    private static bool Horizontal(int angle) => angle is 0 or 180;

    // ImpIsHorzLine. The parity of a segment's index says how many right angles lie between it and
    // the end it is counted from, so the point count itself drops out for the two "second" lines.
    private static bool IsHorizontal(Line line, in Info info)
    {
        (int index, bool horizontal) = line switch
        {
            Line.First2 => (1, Horizontal(info.Angle1)),
            Line.First3 => (2, Horizontal(info.Angle1)),
            Line.Second2 => (3, Horizontal(info.Angle2)),
            Line.Second3 => (4, Horizontal(info.Angle2)),
            _ => (info.Middle, Horizontal(info.Angle1)),
        };
        return (index & 1) == 1 ? !horizontal : horizontal;
    }

    private static List<Node> Track(
        Kind kind,
        Spot pt1, int angle1, Box bound1, Box beware1,
        Spot pt2, int angle2, Box bound2, Box beware2,
        out ulong cost, ref Info info)
    {
        bool right1 = angle1 == 0, up1 = angle1 == 90, left1 = angle1 == 180, down1 = angle1 == 270;
        bool right2 = angle2 == 0, up2 = angle2 == 90, left2 = angle2 == 180, down2 = angle2 == 270;
        bool horizontal1 = left1 || right1, horizontal2 = left2 || right2;

        info.Angle1 = angle1;
        info.Angle2 = angle2;
        info.Lines1 = info.Lines2 = 1;
        info.Middle = NoMiddle;

        if (kind == Kind.Straight)
        {
            cost = (ulong)(Math.Abs(pt1.X - pt2.X) + Math.Abs(pt1.Y - pt2.Y));
            return [new(pt1, false), new(pt2, false)];
        }

        if (kind == Kind.Bent)
        {
            Spot a = Edge(pt1, angle1, beware1), b = Edge(pt2, angle2, beware2);
            cost = (ulong)(Apart(pt1, a) + Apart(a, b) + Apart(b, pt2));
            info.Lines1 = info.Lines2 = 2;
            a = horizontal1 ? a with { X = a.X + info.First2.X } : a with { Y = a.Y + info.First2.Y };
            b = horizontal2 ? b with { X = b.X + info.Second2.X } : b with { Y = b.Y + info.Second2.Y };
            return [new(pt1, false), new(a, false), new(b, false), new(pt2, false)];
        }

        Box original1 = beware1, original2 = beware2;
        int crossings = 0;
        Spot meeting = Meeting();

        List<Spot> way = ToCentre(pt1, angle1, beware1, meeting);
        List<Spot> back = ToCentre(pt2, angle2, beware2, meeting);
        info.Lines1 = way.Count - 1;
        info.Lines2 = back.Count - 1;

        Spot end1 = way[^1], end2 = back[^1];
        bool insert = end1.X != end2.X && end1.Y != end2.Y;
        bool level1 = end1.Y == way[^2].Y, level2 = end2.Y == back[^2].Y;
        if (end1 == end2 && level1 == level2)
        {
            way.RemoveAt(way.Count - 1);
            back.RemoveAt(back.Count - 1);
        }

        int count1 = way.Count, count2 = back.Count;
        if (insert)
        {
            way.Add(meeting);
            if (info.Lines1 == info.Lines2)
            {
                info.Lines1++;
                info.Lines2++;
            }
            else if (info.Lines1 > info.Lines2)
            {
                info.Lines2++;
                info.Middle = count1 - 1;
            }
            else
            {
                info.Lines1++;
                info.Middle = count1;
            }
        }
        else if (end1 != end2 && count1 + count2 >= 4)
        {
            info.Middle = count1 - 1;
        }

        int left = back.Count;
        if (count1 > 1 && count2 > 1 && way[count1 - 1] == back[count2 - 1]) left--;
        while (left > 0) way.Add(back[--left]);

        int count = way.Count;
        char form = Form(way, angle1, angle2);
        if (form is 'I' or 'L' or 'Z' or 'U')
        {
            info.Lines1 = info.Lines2 = 1;
            info.Middle = form is 'Z' or 'U' ? 1 : NoMiddle;
        }
        else if (form is 'S' or 'C')
        {
            info.Lines1 = info.Lines2 = 2;
            info.Middle = 2;
        }

        cost = Cost(way, form, angle1, angle2, original1, original2, crossings);

        if (info.Middle != NoMiddle) Shift(way, info.Middle, Line.Middle, info.MiddleLine, info);
        if (info.Lines1 >= 2) Shift(way, 1, Line.First2, info.First2, info);
        if (info.Lines1 >= 3) Shift(way, 2, Line.First3, info.First3, info);
        if (info.Lines2 >= 2) Shift(way, count - 3, Line.Second2, info.Second2, info);
        if (info.Lines2 >= 3) Shift(way, count - 4, Line.Second3, info.Second3, info);

        if (kind != Kind.Curved || count <= 2) return [.. way.Select(at => new Node(at, false))];
        return info.Ooxml ? OoxmlCurve(way) : NativeCurve(way, form);

        // The point both halves of the route are led to; the three cases are ImpCalcEdgeTrack's own.
        Spot Meeting()
        {
            long x, y;
            Spot centre1 = beware1.Centre, centre2 = beware2.Centre;

            if (beware1.Left <= beware2.Right && beware1.Right >= beware2.Left)
                x = (Math.Max(beware1.Left, beware2.Left) + Math.Min(beware1.Right, beware2.Right) + 1) / 2;
            else
                x = centre1.X < centre2.X
                    ? (beware1.Right + beware2.Left + 1) / 2 : (beware1.Left + beware2.Right + 1) / 2;

            if (beware1.Top <= beware2.Bottom && beware1.Bottom >= beware2.Top)
                y = (Math.Max(beware1.Top, beware2.Top) + Math.Min(beware1.Bottom, beware2.Bottom) + 1) / 2;
            else
                y = centre1.Y < centre2.Y
                    ? (beware1.Bottom + beware2.Top + 1) / 2 : (beware1.Top + beware2.Bottom + 1) / 2;

            long minX = Math.Min(beware1.Left, beware2.Left), maxX = Math.Max(beware1.Right, beware2.Right);
            long minY = Math.Min(beware1.Top, beware2.Top), maxY = Math.Max(beware1.Bottom, beware2.Bottom);
            bool overlap = beware1.Right > beware2.Left && beware1.Left < beware2.Right
                && beware1.Bottom > beware2.Top && beware1.Top < beware2.Bottom;

            if (angle1 == angle2)
            {
                // Both leave the same way.
                if (horizontal1) y = (pt1.Y + pt2.Y + 1) / 2;
                else x = (pt1.X + pt2.X + 1) / 2;

                bool x1 = pt1.X <= beware2.Left || pt1.X >= beware2.Right;
                bool x2 = pt2.X <= beware1.Left || pt2.X >= beware1.Right;
                bool y1 = pt1.Y <= beware2.Top || pt1.Y >= beware2.Bottom;
                bool y2 = pt2.Y <= beware1.Top || pt2.Y >= beware1.Bottom;
                if (left1 && (y1 || beware1.Left < beware2.Right) && (y2 || beware2.Left < beware1.Right)) x = minX;
                if (right1 && (y1 || beware1.Right > beware2.Left) && (y2 || beware2.Right > beware1.Left)) x = maxX;
                if (up1 && (x1 || beware1.Top < beware2.Bottom) && (x2 || beware2.Top < beware1.Bottom)) y = minY;
                if (down1 && (x1 || beware1.Bottom > beware2.Top) && (x2 || beware2.Bottom > beware1.Top)) y = maxY;
            }
            else if (horizontal1 && horizontal2)
            {
                // Opposite ways across: only shapes level with one another need a point of their own.
                Box r1 = right1 ? beware1 : beware2, r2 = right1 ? beware2 : beware1;
                Box b1 = right1 ? bound1 : bound2, b2 = right1 ? bound2 : bound1;
                if (r1.Bottom > r2.Top && r1.Top < r2.Bottom && r1.Right > r2.Left)
                {
                    bool direct = b1.Right <= b2.Left
                        && ((pt1.Y > beware2.Top && pt1.Y < beware2.Bottom)
                            || (pt2.Y > beware1.Top && pt2.Y < beware1.Bottom));
                    if (!direct)
                    {
                        bool above = Math.Abs(minY - y) <= Math.Abs(maxY - y);
                        y = above ? minY : maxY;
                        x = r1.Centre.Y < r2.Centre.Y != above ? r2.Right : r1.Left;
                    }
                    else
                    {
                        // Too little room for both margins, which share what there is.
                        long want1 = r1.Right - b1.Right, want2 = b2.Left - r2.Left;
                        long space = b2.Left - b1.Right;
                        long get1 = Shared(want1, space, want1 + want2), get2 = space - get1;
                        if (right1)
                        {
                            beware1 = beware1 with { Right = beware1.Right + get1 - want1 };
                            beware2 = beware2 with { Left = beware2.Left - (get2 - want2) };
                        }
                        else
                        {
                            beware2 = beware2 with { Right = beware2.Right + get1 - want1 };
                            beware1 = beware1 with { Left = beware1.Left - (get2 - want2) };
                        }

                        crossings++;
                    }
                }
            }
            else if (!horizontal1 && !horizontal2)
            {
                // The same upright.
                Box r1 = down1 ? beware1 : beware2, r2 = down1 ? beware2 : beware1;
                Box b1 = down1 ? bound1 : bound2, b2 = down1 ? bound2 : bound1;
                if (r1.Right > r2.Left && r1.Left < r2.Right && r1.Bottom > r2.Top)
                {
                    bool direct = b1.Bottom <= b2.Top
                        && ((pt1.X > beware2.Left && pt1.X < beware2.Right)
                            || (pt2.X > beware1.Left && pt2.X < beware1.Right));
                    if (!direct)
                    {
                        bool beside = Math.Abs(minX - x) <= Math.Abs(maxX - x);
                        x = beside ? minX : maxX;
                        y = r1.Centre.X < r2.Centre.X != beside ? r2.Bottom : r1.Top;
                    }
                    else
                    {
                        long want1 = r1.Bottom - b1.Bottom, want2 = b2.Top - r2.Top;
                        long space = b2.Top - b1.Bottom;
                        long get1 = Shared(want1, space, want1 + want2), get2 = space - get1;
                        if (down1)
                        {
                            beware1 = beware1 with { Bottom = beware1.Bottom + get1 - want1 };
                            beware2 = beware2 with { Top = beware2.Top - (get2 - want2) };
                        }
                        else
                        {
                            beware2 = beware2 with { Bottom = beware2.Bottom + get1 - want1 };
                            beware1 = beware1 with { Top = beware1.Top - (get2 - want2) };
                        }

                        crossings++;
                    }
                }
            }
            else
            {
                // One across and one upright; where they face each other openly, one corner does it.
                Box r1 = overlap ? bound1 : beware1, r2 = overlap ? bound2 : beware2;
                if ((((right1 && r1.Right <= pt2.X) || (left1 && r1.Left >= pt2.X))
                        && ((down2 && r2.Bottom <= pt1.Y) || (up2 && r2.Top >= pt1.Y)))
                    || (((right2 && r2.Right <= pt1.X) || (left2 && r2.Left >= pt1.X))
                        && ((down1 && r1.Bottom <= pt2.Y) || (up1 && r1.Top >= pt2.Y))))
                {
                    (x, y) = horizontal1 ? (pt2.X, pt1.Y) : (pt1.X, pt2.Y);
                    beware1 = r1;
                    beware2 = r2;
                }
                else if ((((right1 && beware1.Right > beware2.Left) || (left1 && beware1.Left < beware2.Right))
                        && ((down2 && beware2.Bottom > beware1.Top) || (up2 && beware2.Top < beware1.Bottom)))
                    || (((right2 && beware2.Right > beware1.Left) || (left2 && beware2.Left < beware1.Right))
                        && ((down1 && beware1.Bottom > beware2.Top) || (up1 && beware1.Top < beware2.Bottom))))
                {
                    if (right1 || right2) x = maxX;
                    if (left1 || left2) x = minX;
                    if (down1 || down2) y = maxY;
                    if (up1 || up2) y = minY;
                }
            }

            return new Spot(x, y);
        }
    }

    private static long Shared(long want, long space, long all) => all == 0 ? 0 : want * space / all;

    private static Spot Edge(Spot at, int angle, Box box) => angle switch
    {
        0 => at with { X = box.Right },
        90 => at with { Y = box.Top },
        180 => at with { X = box.Left },
        _ => at with { Y = box.Bottom },
    };

    private static long Apart(Spot a, Spot b) => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y);

    // ImpCalcObjToCenter: out of the shape's clearance, on to the meeting point's height, and round
    // the shape when the point lies behind it.
    private static List<Spot> ToCentre(Spot from, int angle, Box box, Spot meeting)
    {
        bool right = angle == 0, up = angle == 90, left = angle == 180, down = angle == 270;
        Spot p = Edge(from, angle, box);

        if (left && meeting.X <= p.X) p = p with { X = meeting.X };
        if (right && meeting.X >= p.X) p = p with { X = meeting.X };
        if (up && meeting.Y <= p.Y) p = p with { Y = meeting.Y };
        if (down && meeting.Y >= p.Y) p = p with { Y = meeting.Y };

        List<Spot> way = [from, p];
        if ((left && meeting.X > p.X) || (right && meeting.X < p.X))
        {
            long y = meeting.Y < p.Y ? Math.Min(box.Top, meeting.Y) : Math.Max(box.Bottom, meeting.Y);
            way.Add(p with { Y = y });
            if (y != meeting.Y) way.Add(new Spot(meeting.X, y));
        }
        else if ((up && meeting.Y > p.Y) || (down && meeting.Y < p.Y))
        {
            long x = meeting.X < p.X ? Math.Min(box.Left, meeting.X) : Math.Max(box.Right, meeting.X);
            way.Add(p with { X = x });
            if (x != meeting.X) way.Add(new Spot(x, meeting.Y));
        }

        return way;
    }

    private static char Form(List<Spot> way, int angle1, int angle2)
    {
        switch (way.Count)
        {
            case 2: return 'I';
            case 3: return 'L';
            case 4: return angle1 == angle2 ? 'U' : 'Z';
            case 6 when angle1 != angle2:
                return way[1].Y == way[2].Y
                    ? (way[1].X < way[2].X) == (way[3].X < way[4].X) ? 'S' : 'C'
                    : (way[1].Y < way[2].Y) == (way[3].Y < way[4].Y) ? 'S' : 'C';
            case 6: return '4';
            default: return '?';
        }
    }

    // How much a route costs: its length, then a sixteenth of the scale for each corner, then a
    // larger step for each time it crosses a shape or leaves the wrong way.
    private static ulong Cost(
        List<Spot> way, char form, int angle1, int angle2, Box box1, Box box2, int crossings)
    {
        int count = way.Count;
        long cost = 0;
        for (int i = 1; i < count; i++) cost += Apart(way[i - 1], way[i]);

        int corners = count;
        if (form == 'Z')
        {
            corners = 2;
            long n1 = Apart(way[0], way[1]), n2 = Apart(way[1], way[2]), n3 = Apart(way[2], way[3]);
            n1 += n3;
            n3 = n2 / 4;
            long better = n1 >= n2 ? 6 : n1 >= 3 * n3 ? 4 : n1 >= 2 * n3 ? 2 : 0;
            if (way[0].Y != way[1].Y) better++;
            cost = Math.Max(0, cost - better);
        }

        if (corners >= 3) cost += (long)corners * 0x01000000;

        if (count >= 2)
        {
            if (Leaving(way[0], way[1]) != angle1) crossings++;
            if (Leaving(way[^1], way[^2]) != angle2) crossings++;
        }
        else
        {
            crossings++;
        }

        for (int i = 0; i < count; i++)
        {
            bool in1 = Inside(box1, way[i]), in2 = Inside(box2, way[i]);
            int before = crossings;
            if (i == 0 || i == count - 1)
            {
                if (in1 && in2) crossings++;
            }
            else
            {
                if (in1) crossings++;
                if (in2) crossings++;
            }

            if (i > 0 && before == crossings)
            {
                if (Through(box1, way[i - 1], way[i])) crossings++;
                if (Through(box2, way[i - 1], way[i])) crossings++;
            }
        }

        cost += (long)crossings * 0x10000000;
        return corners > 15 || crossings > 15 || cost == 0xFFFFFFFF ? 0xFFFFFFFE : (ulong)cost;
    }

    private static int Leaving(Spot from, Spot to)
    {
        long x = to.X - from.X, y = to.Y - from.Y;
        if (x != 0 && y != 0) return 1;
        return y > 0 ? 270 : y < 0 ? 90 : x < 0 ? 180 : 0;
    }

    private static bool Inside(Box box, Spot at)
        => at.X > box.Left && at.X < box.Right && at.Y > box.Top && at.Y < box.Bottom;

    private static bool Through(Box box, Spot from, Spot to)
        => from.Y == to.Y
            ? from.Y > box.Top && from.Y < box.Bottom
                && Math.Min(from.X, to.X) <= box.Left && Math.Max(from.X, to.X) >= box.Right
            : from.X > box.Left && from.X < box.Right
                && Math.Min(from.Y, to.Y) <= box.Top && Math.Max(from.Y, to.Y) >= box.Bottom;

    private static void Shift(List<Spot> way, int index, Line line, Spot by, in Info info)
    {
        if (index < 0 || index + 1 >= way.Count) return;

        bool horizontal = IsHorizontal(line, info);
        for (int i = index; i <= index + 1; i++)
        {
            way[i] = horizontal
                ? way[i] with { Y = way[i].Y + by.Y }
                : way[i] with { X = way[i].X + by.X };
        }
    }

    // Each corner becomes one quarter-turn between the middles of the segments it joins.
    private static List<Node> OoxmlCurve(List<Spot> way)
    {
        List<Node> curve = [new(way[0], false), new(Between(way[0], way[1], 0.5), true)];
        for (int i = 2; i < way.Count - 1; i++)
        {
            curve.Add(new(Between(way[i - 1], way[i], 0.25), true));
            curve.Add(new(Between(way[i - 1], way[i], 0.5), false));
            curve.Add(new(Between(way[i - 1], way[i], 0.75), true));
        }

        curve.Add(new(Between(way[^2], way[^1], 0.5), true));
        curve.Add(new(way[^1], false));
        return curve;
    }

    private static Spot Between(Spot from, Spot to, double part) => new(
        from.X + (long)Math.Round(part * (to.X - from.X), MidpointRounding.AwayFromZero),
        from.Y + (long)Math.Round(part * (to.Y - from.Y), MidpointRounding.AwayFromZero));

    // LibreOffice's own curve, from before it knew OOXML's.
    private static List<Node> NativeCurve(List<Spot> way, char form)
    {
        Spot p1 = way[0], p2 = way[1], p3 = way[^2], p4 = way[^1];
        long dx1 = p2.X - p1.X, dy1 = p2.Y - p1.Y, dx2 = p3.X - p4.X, dy2 = p3.Y - p4.Y;

        if (form == 'L')
        {
            return
            [
                new(p1, false),
                new(new(p2.X - (dx1 / 3), p2.Y - (dy1 / 3)), true),
                new(new(p2.X - (dx2 / 3), p2.Y - (dy2 / 3)), true),
                new(p4, false),
            ];
        }

        if (way.Count > 6) return [.. way.Select(at => new Node(at, false))];

        p2 = new(p2.X + (dx1 / 2), p2.Y + (dy1 / 2));
        p3 = new(p3.X + (dx2 / 2), p3.Y + (dy2 / 2));

        switch (way.Count)
        {
            case 5:
            {
                Spot c = way[2];
                long ax = c.X - p2.X, ay = c.Y - p2.Y, bx = c.X - p3.X, by = c.Y - p3.Y;
                return
                [
                    new(p1, false), new(p2, true),
                    new(new(c.X - (ax / 2), c.Y - (ay / 2)), true),
                    new(new(c.X - ((ax + bx) / 4), c.Y - ((ay + by) / 4)), false),
                    new(new(c.X - (bx / 2), c.Y - (by / 2)), true),
                    new(p3, true), new(p4, false),
                ];
            }

            case 6:
            {
                Spot a = way[2], b = way[3];
                return
                [
                    new(p1, false), new(p2, true), new(a, true),
                    new(new(a.X - ((a.X - b.X) / 2), a.Y - ((a.Y - b.Y) / 2)), false),
                    new(b, true), new(p3, true), new(p4, false),
                ];
            }

            default:
                return [new(p1, false), new(p2, true), new(p3, true), new(p4, false)];
        }
    }
}
