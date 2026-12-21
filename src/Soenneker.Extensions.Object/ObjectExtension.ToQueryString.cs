using System;
using System.Buffers;
using System.Text;
using System.Diagnostics.Contracts;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Soenneker.Utils.Json;
using Soenneker.Utils.PooledStringBuilders;

namespace Soenneker.Extensions.Object;

public static partial class ObjectExtension
{
    /// <summary>
    /// Builds a query string using caller-supplied JSON metadata without discovering properties through reflection.
    /// </summary>
    /// <param name="obj">The object to serialize.</param>
    /// <param name="typeInfo">Source-generated JSON metadata and serialization options for the object.</param>
    /// <returns>An escaped query string beginning with '?', or an empty string for null or an object with no serialized properties.</returns>
    /// <remarks>
    /// Honors the supplied metadata's property names, ignore conditions, and converters.
    /// Strings use their decoded values, null values become empty values, and other values use JSON formatting.
    /// Nested objects and arrays are encoded as JSON values rather than flattened.
    /// Use source-generated metadata and reflection-free converters for trimming and Native AOT compatibility.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The metadata is null.</exception>
    /// <exception cref="ArgumentException">The non-null value does not serialize as a JSON object.</exception>
    [Pure]
    public static string ToQueryString<T>(this T obj, JsonTypeInfo<T> typeInfo)
    {
        ArgumentNullException.ThrowIfNull(typeInfo);

        if (obj is null)
            return string.Empty;

        byte[] json = JsonUtil.SerializeToUtf8Bytes(obj, typeInfo);
        scoped Utf8JsonReader reader = new Utf8JsonReader(json, new JsonReaderOptions { MaxDepth = typeInfo.Options.MaxDepth });
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
            throw new ArgumentException("The value must serialize as a JSON object.", nameof(obj));

        Span<char> initial = stackalloc char[256];
        var builder = new PooledStringBuilder(initial);
        try
        {
            while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
            {
                builder.Append(builder.Length == 0 ? '?' : '&');
                AppendString(ref builder, ref reader);
                builder.Append('=');

                reader.Read();
                if (reader.TokenType == JsonTokenType.String)
                    AppendString(ref builder, ref reader);
                else if (reader.TokenType != JsonTokenType.Null)
                {
                    // Preserve the exact JSON representation of numbers, arrays and nested objects.
                    int start = (int)reader.TokenStartIndex;
                    reader.Skip();
                    AppendEscaped(ref builder, json.AsSpan(start, (int)reader.BytesConsumed - start));
                }
            }

            if (reader.Read())
                throw new JsonException();

            return builder.ToString();
        }
        finally
        {
            builder.Dispose();
        }
    }

    private static void AppendString(ref PooledStringBuilder builder, ref Utf8JsonReader reader)
    {
        if (!reader.ValueIsEscaped)
        {
            AppendEscaped(ref builder, reader.ValueSpan);
            return;
        }

        int size = reader.ValueSpan.Length;
        byte[]? rented = null;
        Span<byte> bytes = size <= 512 ? stackalloc byte[size] : (rented = ArrayPool<byte>.Shared.Rent(size));
        try
        {
            int written = reader.CopyString(bytes);
            AppendEscaped(ref builder, bytes[..written]);
        }
        finally
        {
            if (rented != null)
            {
                bytes[..size].Clear();
                ArrayPool<byte>.Shared.Return(rented);
            }
        }
    }

    private static readonly SearchValues<byte> _unreserved = SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_.~"u8);

    private static void AppendEscaped(ref PooledStringBuilder builder, scoped ReadOnlySpan<byte> utf8)
    {
        if (utf8.Length >= 16 && !utf8.ContainsAnyExcept(_unreserved))
        {
            Ascii.ToUtf16(utf8, builder.AppendSpan(utf8.Length), out _);
            return;
        }

        const string hex = "0123456789ABCDEF";
        foreach (byte b in utf8)
        {
            char c = (char)b;
            if (char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' or '~')
                builder.Append(c);
            else
                builder.Append('%', hex[b >> 4], hex[b & 15]);
        }
    }
}
