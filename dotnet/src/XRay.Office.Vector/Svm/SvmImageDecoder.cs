using XRay.Office.Core.Diagnostics;
using XRay.Office.Vector.Metafiles;

namespace XRay.Office.Vector.Svm;

/// <summary>
/// Decodes StarView metafiles, the drawing format of OpenOffice.org and LibreOffice themselves.
/// </summary>
/// <remarks>
/// An OpenDocument file written before those programs kept SVG or PNG beside an embedded object has one
/// under <c>ObjectReplacements/</c>, and it is the only picture of a formula or a chart that such a file has.
/// </remarks>
public sealed class SvmImageDecoder : IVectorImageDecoder
{
    private readonly MetafileTextEngine _text = new();

    /// <summary>The media types a StarView metafile arrives under.</summary>
    public IReadOnlyCollection<string> SupportedMediaTypes { get; } =
        ["image/x-svm", "application/x-openoffice-gdimetafile;windows_formatname=\"GDIMetaFile\"",
         "application/x-openoffice-gdimetafile"];

    /// <inheritdoc/>
    public bool CanDecode(ReadOnlySpan<byte> data) => SvmReader.Looks(data);

    /// <inheritdoc/>
    public VectorImage Decode(ReadOnlyMemory<byte> data, VectorLimits? limits = null)
    {
        VectorLimits caps = limits ?? VectorLimits.Default;
        List<Diagnostic> diagnostics = [];

        if (data.Length > caps.MaxBytes)
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticSeverity.Warning,
                "PL6002",
                $"A StarView metafile of {data.Length} bytes exceeded the {caps.MaxBytes}-byte limit."));
            return VectorImage.Empty with { Diagnostics = diagnostics };
        }

        SvmReader reader = new(MetafileBytes.Whole(data), caps, diagnostics, _text);

        try
        {
            if (!reader.Read())
                return VectorImage.Empty with { Diagnostics = diagnostics, IsTruncated = reader.IsTruncated };
        }
        catch (Exception exception) when (exception is not (OutOfMemoryException or StackOverflowException or OperationCanceledException))
        {
            // As in the other two metafile decoders: a picture that cannot be read is a document to draw
            // without that picture, and that has to hold for the fault nobody has found yet.
            diagnostics.Add(new Diagnostic(
                DiagnosticSeverity.Warning, "PL6035",
                $"A StarView metafile could not be read: {exception.Message}"));
            return VectorImage.Empty with { Diagnostics = diagnostics };
        }

        return new VectorImage
        {
            Content = reader.Content,
            ViewBox = reader.ViewBox,
            IntrinsicSize = reader.ViewBox.Size,
            Diagnostics = diagnostics,
            IsTruncated = reader.IsTruncated,
        };
    }
}
