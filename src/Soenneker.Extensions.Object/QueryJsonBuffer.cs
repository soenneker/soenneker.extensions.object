using System;
using System.Buffers;
using System.Text.Json;

namespace Soenneker.Extensions.Object;

internal sealed class QueryJsonBuffer : IBufferWriter<byte>
{
    private readonly byte[] _initial = new byte[512];
    private byte[] _bytes;
    private int _written;

    internal Utf8JsonWriter Writer { get; }
    internal ReadOnlySpan<byte> WrittenSpan => _bytes.AsSpan(0, _written);

    internal QueryJsonBuffer()
    {
        _bytes = _initial;
        Writer = new Utf8JsonWriter(this, new JsonWriterOptions { MaxDepth = 64 });
    }

    public void Advance(int count)
    {
        if ((uint)count > (uint)(_bytes.Length - _written))
            throw new ArgumentOutOfRangeException(nameof(count));

        _written += count;
    }

    public Memory<byte> GetMemory(int sizeHint = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(sizeHint);
        sizeHint = Math.Max(1, sizeHint);
        if (_bytes.Length - _written < sizeHint)
        {
            byte[] next = ArrayPool<byte>.Shared.Rent(checked(_written + sizeHint));
            WrittenSpan.CopyTo(next);
            ReturnBuffer();
            _bytes = next;
        }

        return _bytes.AsMemory(_written);
    }

    public Span<byte> GetSpan(int sizeHint = 0) => GetMemory(sizeHint).Span;

    internal void Reset()
    {
        Writer.Flush();
        Writer.Reset(this);
        ReturnBuffer();
        _bytes = _initial;
        _written = 0;
    }

    private void ReturnBuffer()
    {
        _bytes.AsSpan(0, _written).Clear();
        if (_bytes != _initial)
            ArrayPool<byte>.Shared.Return(_bytes);
    }
}
