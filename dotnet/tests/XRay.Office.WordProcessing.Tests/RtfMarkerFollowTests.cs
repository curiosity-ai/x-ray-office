using System.Text;
using XRay.Office.Core.Documents;
using XRay.Office.WordProcessing.Layout;
using Shouldly;

namespace XRay.Office.WordProcessing.Tests;

/// <summary>What stands between an RTF list item's marker and its text (misc-07).</summary>
public sealed class RtfMarkerFollowTests
{
    /// <summary>
    /// The marker group's last character says so, and a tab goes to the paragraph's own indent. Nothing did
    /// before, so a bullet stood against the first letter of an item with no hanging indent.
    /// </summary>
    [Theory]
    [InlineData(@"\'95\tab", LabelFollow.ListTab)]
    [InlineData(@"\'95 ", LabelFollow.Space)]
    [InlineData(@"\'95", LabelFollow.Nothing)]
    public void TheMarkersLastCharacterSaysSo(string marker, LabelFollow expected)
    {
        string rtf = @"{\rtf1\ansi\deff0{\fonttbl{\f0\froman Liberation Serif;}}\sectd"
            + @"\pard\plain{\listtext" + marker + @"}\fi-360\li720{\f0 Item}\par}";

        using DocumentSource source = DocumentSource.FromStream(
            new MemoryStream(Encoding.ASCII.GetBytes(rtf)), "marker.rtf");
        using IDocument document = new WordProcessingReader().Read(source);
        PageParagraph item = ((WordProcessingPages)((IPaginatedDocument)document).Layout())
            .Blocks.OfType<PageParagraph>().First();

        PageLabel label = item.Label.ShouldNotBeNull();
        label.Follow.ShouldBe(expected);
        label.TabStop.Points.ShouldBe(36, 0.1);
    }
}
