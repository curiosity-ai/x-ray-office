using System.Reflection;
using XRay.Office.Core.Documents;
using XRay.Office.Core.Graphics;
using XRay.Office.Core.Threading;
using XRay.Office.TestKit;
using Shouldly;

namespace XRay.Office.Rendering.Tests;

/// <summary>
/// <see cref="LayoutOptions.EnforceTimeLimits"/> has to outlive the layout: an embedded drawing is
/// decoded when its page is first drawn.
/// </summary>
public sealed class TimeLimitSwitchTests
{
    [Theory]
    [InlineData("anchor-paragraph-spacing.docx")]
    [InlineData("picture-crop.xlsx")]
    [InlineData("picture-crop.pptx")]
    public void ThePagesCarryTheChoiceToTheRenderer(string file)
    {
        using IDocument document = OfficeDocument.Open(Corpus.Require(file));
        IPaginatedDocument paginated = (IPaginatedDocument)document;

        Seen(paginated.Layout()[0]).ShouldBeTrue("the limits are on by default");
        Seen(paginated.Layout(new LayoutOptions { EnforceTimeLimits = false })[0]).ShouldBeFalse();
        OfficeOperation.EnforceTimeLimits.ShouldBeTrue("the choice does not leak out of the page");
    }

    private static bool Seen(IPage page)
    {
        IDrawingSink sink = DispatchProxy.Create<IDrawingSink, Probe>();
        page.Draw(sink);
        return ((Probe)(object)sink).Enforced.ShouldNotBeNull();
    }

    /// <summary>A sink that draws nothing and notes whether the limits applied when it was called.</summary>
    public class Probe : DispatchProxy
    {
        public bool? Enforced { get; private set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            Enforced ??= OfficeOperation.EnforceTimeLimits;
            Type type = targetMethod!.ReturnType;
            return type.IsValueType && type != typeof(void) ? Activator.CreateInstance(type) : null;
        }
    }
}
