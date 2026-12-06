using System.Buffers.Binary;
using System.Security.Cryptography;
using MealTrace.Application.Features.Kitchen;

namespace MealTrace.Application.Features.Meals;

public sealed record SanitizedPhotoMedia(
    string ContentType,
    string Extension,
    byte[] ServedBytes,
    string OriginalSha256,
    string ServedSha256,
    long OriginalSizeBytes,
    long ServedSizeBytes,
    bool ExifStripped);

public static class PhotoMediaSanitizer
{
    public const int MaxPhotoBytes = 10 * 1024 * 1024;

    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly uint[] CrcTable = BuildCrcTable();

    public static SanitizedPhotoMedia SanitizeAndValidate(byte[]? fileBytes, string? contentType)
    {
        if (fileBytes is null || fileBytes.Length == 0)
        {
            throw InvalidImage("Nội dung ảnh không được để trống.");
        }

        if (fileBytes.Length > MaxPhotoBytes)
        {
            throw new KitchenException(413, "FILE_TOO_LARGE", "Dung lượng ảnh vượt quá giới hạn 10 MiB.");
        }

        var normalizedType = (contentType ?? string.Empty).Trim().ToLowerInvariant();
        if (normalizedType is not ("image/jpeg" or "image/png"))
        {
            throw new KitchenException(400, "INVALID_CONTENT_TYPE", "Chỉ hỗ trợ định dạng image/jpeg hoặc image/png.");
        }

        var (servedBytes, exifStripped) = normalizedType == "image/jpeg"
            ? SanitizeJpeg(fileBytes)
            : SanitizePng(fileBytes);

        var originalSha256 = Convert.ToHexString(SHA256.HashData(fileBytes)).ToLowerInvariant();
        var servedSha256 = Convert.ToHexString(SHA256.HashData(servedBytes)).ToLowerInvariant();
        var extension = normalizedType == "image/jpeg" ? "jpg" : "png";

        return new SanitizedPhotoMedia(
            normalizedType,
            extension,
            servedBytes,
            originalSha256,
            servedSha256,
            fileBytes.LongLength,
            servedBytes.LongLength,
            exifStripped);
    }

    private static (byte[] ServedBytes, bool ExifStripped) SanitizeJpeg(byte[] bytes)
    {
        if (bytes.Length < 4 || bytes[0] != 0xFF || bytes[1] != 0xD8 || bytes[2] != 0xFF)
        {
            throw InvalidImage("Header ảnh JPEG không hợp lệ.");
        }

        using var output = new MemoryStream(bytes.Length);
        output.WriteByte(0xFF);
        output.WriteByte(0xD8);

        var pos = 2;
        var hasSof = false;
        var hasSos = false;
        var seenEoi = false;
        var exifStripped = false;

        while (pos < bytes.Length)
        {
            if (bytes[pos] != 0xFF)
            {
                throw InvalidImage("Cấu trúc marker JPEG không hợp lệ.");
            }

            while (pos < bytes.Length && bytes[pos] == 0xFF)
            {
                pos++;
            }

            if (pos >= bytes.Length)
            {
                throw InvalidImage("Dữ liệu ảnh JPEG bị cắt cụt ở marker.");
            }

            var marker = bytes[pos++];
            if (marker is 0x00 or 0xD8)
            {
                throw InvalidImage("Marker JPEG không hợp lệ.");
            }

            if (marker == 0xD9)
            {
                if (!hasSof || !hasSos || pos != bytes.Length)
                {
                    throw InvalidImage("Ảnh JPEG thiếu khung ảnh hoặc có dữ liệu thừa sau EOI.");
                }

                output.WriteByte(0xFF);
                output.WriteByte(0xD9);
                seenEoi = true;
                break;
            }

            if (marker == 0x01 || (marker >= 0xD0 && marker <= 0xD7))
            {
                output.WriteByte(0xFF);
                output.WriteByte(marker);
                continue;
            }

            if (pos + 2 > bytes.Length)
            {
                throw InvalidImage("Độ dài segment JPEG bị cắt cụt.");
            }

            var segLen = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(pos, 2));
            if (segLen < 2 || pos + segLen > bytes.Length)
            {
                throw InvalidImage("Độ dài segment JPEG vượt quá kích thước file.");
            }

            if (IsSofMarker(marker))
            {
                if (segLen < 8)
                {
                    throw InvalidImage("Frame header JPEG không hợp lệ.");
                }

                var precision = bytes[pos + 2];
                var height = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(pos + 3, 2));
                var width = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(pos + 5, 2));
                var components = bytes[pos + 7];
                if (precision == 0 || width == 0 || height == 0 || components == 0 || segLen != 8 + 3 * components)
                {
                    throw InvalidImage("Kích thước hoặc thông số khung JPEG không hợp lệ.");
                }

                hasSof = true;
            }

            if (IsStrippedJpegMetadataMarker(marker))
            {
                exifStripped = true;
                pos += segLen;
                continue;
            }

            output.WriteByte(0xFF);
            output.WriteByte(marker);
            output.Write(bytes.AsSpan(pos, segLen));

            if (marker == 0xDA)
            {
                if (!hasSof || segLen < 8)
                {
                    throw InvalidImage("Header SOS JPEG không hợp lệ.");
                }

                var components = bytes[pos + 2];
                if (components == 0 || segLen != 6 + 2 * components)
                {
                    throw InvalidImage("Số thành phần SOS JPEG không hợp lệ.");
                }

                hasSos = true;
                pos += segLen;

                var scanStart = pos;
                var p = scanStart;
                while (p < bytes.Length)
                {
                    if (bytes[p] != 0xFF)
                    {
                        p++;
                        continue;
                    }

                    if (p + 1 >= bytes.Length)
                    {
                        throw InvalidImage("Dữ liệu quét JPEG bị cắt cụt.");
                    }

                    var next = bytes[p + 1];
                    if (next is 0x00 or 0x01 || (next >= 0xD0 && next <= 0xD7))
                    {
                        p += 2;
                        continue;
                    }

                    var mPos = p + 1;
                    while (mPos < bytes.Length && bytes[mPos] == 0xFF)
                    {
                        mPos++;
                    }

                    if (mPos >= bytes.Length)
                    {
                        throw InvalidImage("Dữ liệu quét JPEG thiếu marker kết thúc.");
                    }

                    var m = bytes[mPos];
                    if (m == 0x00)
                    {
                        throw InvalidImage("Byte stuffing JPEG không hợp lệ.");
                    }

                    if (m == 0x01 || (m >= 0xD0 && m <= 0xD7))
                    {
                        p = mPos + 1;
                        continue;
                    }

                    output.Write(bytes.AsSpan(scanStart, p - scanStart));
                    pos = p;
                    break;
                }

                if (p >= bytes.Length)
                {
                    throw InvalidImage("Ảnh JPEG không có marker EOI hợp lệ.");
                }
            }
            else
            {
                pos += segLen;
            }
        }

        if (!seenEoi || !hasSof || !hasSos)
        {
            throw InvalidImage("Ảnh JPEG chưa hoàn chỉnh.");
        }

        return (output.ToArray(), exifStripped);
    }

    private static (byte[] ServedBytes, bool ExifStripped) SanitizePng(byte[] bytes)
    {
        if (bytes.Length < 8 + 12 + 12 || !bytes.AsSpan(0, 8).SequenceEqual(PngSignature))
        {
            throw InvalidImage("Header ảnh PNG không hợp lệ.");
        }

        using var output = new MemoryStream(bytes.Length);
        output.Write(PngSignature);

        var pos = 8;
        var chunkIndex = 0;
        var hasIhdr = false;
        var hasIdat = false;
        var hasIend = false;
        var exifStripped = false;

        while (pos < bytes.Length)
        {
            if (pos + 12 > bytes.Length)
            {
                throw InvalidImage("Chunk PNG bị cắt cụt.");
            }

            var chunkLenU = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(pos, 4));
            if (chunkLenU > int.MaxValue || (long)pos + 12 + chunkLenU > bytes.Length)
            {
                throw InvalidImage("Độ dài chunk PNG không hợp lệ.");
            }

            var chunkLen = (int)chunkLenU;
            var type = bytes.AsSpan(pos + 4, 4);
            if (!IsAsciiLetters(type))
            {
                throw InvalidImage("Loại chunk PNG không hợp lệ.");
            }

            var expectedCrc = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(pos + 8 + chunkLen, 4));
            var actualCrc = ComputeCrc32(bytes.AsSpan(pos + 4, 4 + chunkLen));
            if (actualCrc != expectedCrc)
            {
                throw InvalidImage("Checksum CRC-32 của chunk PNG không khớp.");
            }

            if (chunkIndex == 0)
            {
                if (!type.SequenceEqual("IHDR"u8) || chunkLen != 13)
                {
                    throw InvalidImage("PNG phải bắt đầu bằng IHDR hợp lệ.");
                }

                var width = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(pos + 8, 4));
                var height = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(pos + 12, 4));
                if (width is 0 or > int.MaxValue || height is 0 or > int.MaxValue)
                {
                    throw InvalidImage("Kích thước PNG không hợp lệ.");
                }

                hasIhdr = true;
            }
            else if (type.SequenceEqual("IHDR"u8))
            {
                throw InvalidImage("PNG không được chứa nhiều chunk IHDR.");
            }

            if (type.SequenceEqual("IDAT"u8))
            {
                hasIdat = true;
            }

            if (type.SequenceEqual("IEND"u8))
            {
                if (chunkLen != 0 || !hasIhdr || !hasIdat || pos + 12 != bytes.Length)
                {
                    throw InvalidImage("Chunk IEND PNG không hợp lệ hoặc có dữ liệu thừa.");
                }

                output.Write(bytes.AsSpan(pos, 12));
                pos += 12;
                hasIend = true;
                break;
            }

            if (type.SequenceEqual("eXIf"u8)
                || type.SequenceEqual("tEXt"u8)
                || type.SequenceEqual("zTXt"u8)
                || type.SequenceEqual("iTXt"u8)
                || type.SequenceEqual("tIME"u8))
            {
                exifStripped = true;
            }
            else
            {
                output.Write(bytes.AsSpan(pos, 12 + chunkLen));
            }

            pos += 12 + chunkLen;
            chunkIndex++;
        }

        if (!hasIhdr || !hasIdat || !hasIend || pos != bytes.Length)
        {
            throw InvalidImage("Ảnh PNG chưa hoàn chỉnh.");
        }

        return (output.ToArray(), exifStripped);
    }

    private static bool IsSofMarker(byte marker) => marker is
        (>= 0xC0 and <= 0xC3) or
        (>= 0xC5 and <= 0xC7) or
        (>= 0xC9 and <= 0xCB) or
        (>= 0xCD and <= 0xCF);

    private static bool IsStrippedJpegMetadataMarker(byte marker) =>
        marker == 0xE1
        || (marker >= 0xE3 && marker <= 0xED)
        || marker == 0xEF
        || marker == 0xFE;

    private static bool IsAsciiLetters(ReadOnlySpan<byte> span)
    {
        foreach (var b in span)
        {
            if (b is not ((>= (byte)'A' and <= (byte)'Z') or (>= (byte)'a' and <= (byte)'z')))
            {
                return false;
            }
        }
        return true;
    }

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            var c = i;
            for (var k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            }
            table[i] = c;
        }
        return table;
    }

    private static uint ComputeCrc32(ReadOnlySpan<byte> data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in data)
        {
            crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        }
        return crc ^ 0xFFFFFFFFu;
    }

    private static KitchenException InvalidImage(string message) =>
        new(400, "INVALID_IMAGE_CONTENT", message);
}
