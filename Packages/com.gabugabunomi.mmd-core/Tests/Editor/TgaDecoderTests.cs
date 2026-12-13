using System;
using NUnit.Framework;

public class TgaDecoderTests
{
    [Test]
    public void Decode_Uncompressed24BitTopLeftOrigin_ReturnsBottomUpRgbaPixels()
    {
        DecodedImage image = TgaDecoder.Decode(CreateTga24TopLeft());

        Assert.That(image.Width, Is.EqualTo(2));
        Assert.That(image.Height, Is.EqualTo(2));
        AssertPixel(image.Rgba32, 0, 0, 0, 0, 255, 255);       // bottom-left blue
        AssertPixel(image.Rgba32, 1, 0, 255, 255, 255, 255);   // bottom-right white
        AssertPixel(image.Rgba32, 0, 1, 255, 0, 0, 255);       // top-left red
        AssertPixel(image.Rgba32, 1, 1, 0, 255, 0, 255);      // top-right green
    }

    [Test]
    public void Decode_Rle32Bit_ReturnsRepeatedColorAndAlpha()
    {
        byte[] data = CreateTgaHeader(2, 2, 32, 10, 0x20);
        Array.Resize(ref data, 23);
        data[18] = 0x83; // one RLE packet containing four pixels
        data[19] = 30;   // B
        data[20] = 20;   // G
        data[21] = 10;   // R
        data[22] = 40;   // A

        DecodedImage image = TgaDecoder.Decode(data);

        Assert.That(image.Width, Is.EqualTo(2));
        Assert.That(image.Height, Is.EqualTo(2));
        for (int i = 0; i < 4; i++)
        {
            AssertPixel(image.Rgba32, i % 2, i / 2, 10, 20, 30, 40);
        }
    }

    [Test]
    public void Decode_UnsupportedImageType_ThrowsNotSupportedException()
    {
        byte[] data = CreateTgaHeader(1, 1, 24, 1, 0);

        Assert.Throws<NotSupportedException>(() => TgaDecoder.Decode(data));
    }

    [Test]
    public void Decode_TruncatedHeader_ThrowsFormatException()
    {
        Assert.Throws<FormatException>(() => TgaDecoder.Decode(new byte[17]));
    }

    [TestCase(0, 1)]
    [TestCase(1, 0)]
    [TestCase(65535, 65535)]
    public void Decode_InvalidDimensions_ThrowsFormatException(int width, int height)
    {
        byte[] data = CreateTgaHeader(width, height, 24, 2, 0);

        Assert.Throws<FormatException>(() => TgaDecoder.Decode(data));
    }

    [Test]
    public void Decode_TruncatedUncompressedPixels_ThrowsFormatException()
    {
        byte[] data = CreateTgaHeader(2, 1, 24, 2, 0);
        Array.Resize(ref data, 23);

        Assert.Throws<FormatException>(() => TgaDecoder.Decode(data));
    }

    [Test]
    public void Decode_TruncatedRlePacket_ThrowsFormatException()
    {
        byte[] data = CreateTgaHeader(2, 1, 24, 10, 0);
        Array.Resize(ref data, 21);
        data[18] = 0x81; // two repeated pixels, but only one BGR byte is present
        data[19] = 10;
        data[20] = 20;

        Assert.Throws<FormatException>(() => TgaDecoder.Decode(data));
    }

    private static byte[] CreateTga24TopLeft()
    {
        byte[] data = CreateTgaHeader(2, 2, 24, 2, 0x20);
        Array.Resize(ref data, 30);
        // TGA stores BGR, and top-left-origin data starts with the top row.
        byte[] pixels = { 0, 0, 255, 0, 255, 0, 255, 0, 0, 255, 255, 255 };
        Buffer.BlockCopy(pixels, 0, data, 18, pixels.Length);
        return data;
    }

    private static byte[] CreateTgaHeader(int width, int height, int bitsPerPixel, byte imageType, byte descriptor)
    {
        byte[] data = new byte[18];
        data[2] = imageType;
        data[12] = (byte)width;
        data[14] = (byte)height;
        data[16] = (byte)bitsPerPixel;
        data[17] = descriptor;
        return data;
    }

    private static void AssertPixel(byte[] rgba, int x, int y, byte r, byte g, byte b, byte a)
    {
        int offset = (y * 2 + x) * 4;
        Assert.That(rgba[offset], Is.EqualTo(r));
        Assert.That(rgba[offset + 1], Is.EqualTo(g));
        Assert.That(rgba[offset + 2], Is.EqualTo(b));
        Assert.That(rgba[offset + 3], Is.EqualTo(a));
    }
}
