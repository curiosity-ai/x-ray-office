using System.IO.Compression;

namespace XRay.Office.Containers.Zip;

/// <summary>
/// Reads a ZIP entry whose stated checksum may be wrong.
/// </summary>
/// <remarks>
/// Since .NET 11 the last read of an entry throws when the CRC-32 the archive states is not that of the
/// data. LibreOffice opens such a document, and so did this library before. The bytes are already in the
/// caller's buffer when the check fails, so the last one is asked for on its own and its exception dropped.
/// An entry that does not decompress fails before that and still throws.
/// </remarks>
internal sealed class ZipEntryStream(Stream inner, long length) : Stream
{
    private long _position;

    /// <summary>Opens an entry.</summary>
    public static Stream Open(ZipArchiveEntry entry) => new ZipEntryStream(entry.Open(), entry.Length);

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => length;

    public override long Position
    {
        get => _position;
        set => throw new NotSupportedException();
    }

    public override int Read(Span<byte> buffer)
    {
        long left = length - _position;
        if (buffer.IsEmpty || left <= 0) return 0;

        int read;
        if (left > 1)
        {
            read = inner.Read(buffer[..(int)Math.Min(buffer.Length, left - 1)]);
        }
        else
        {
            try
            {
                read = inner.Read(buffer[..1]);
            }
            catch (InvalidDataException)
            {
                read = 1;
            }
        }

        _position += read;
        return read;
    }

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override int ReadByte()
    {
        Span<byte> one = stackalloc byte[1];
        return Read(one) == 0 ? -1 : one[0];
    }

    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing) inner.Dispose();
        base.Dispose(disposing);
    }
}
