using System;
using NUnit.Framework;
using UnityEngine;

public class BmpLoaderTests
{
    private Texture2D _texture;
    private Texture2D _roundTripTexture;

    [TearDown]
    public void TearDown()
    {
        if (_texture != null) UnityEngine.Object.DestroyImmediate(_texture);
        if (_roundTripTexture != null) UnityEngine.Object.DestroyImmediate(_roundTripTexture);
    }

    [Test]
    public void Decode_24BitWidthOneWithPadding_ReturnsExpectedPixel()
    {
        Color32[] pixels = BmpLoader.Decode(CreateBmp24(1, 1, false, new byte[] { 30, 20, 10, 0 }), out int width, out int height);

        Assert.That(width, Is.EqualTo(1));
        Assert.That(height, Is.EqualTo(1));
        AssertColor(pixels[0], 10, 20, 30, 255);
    }

    [Test]
    public void Decode_24BitTopDownRows_ReturnsPixelsInUnityBottomUpOrder()
    {
        // File order is top row red, then bottom row blue. Each 24-bit row has 2 padding bytes.
        byte[] rows = { 0, 0, 255, 0, 255, 0, 0, 0 };
        Color32[] pixels = BmpLoader.Decode(CreateBmp24(1, 2, true, rows), out int width, out int height);

        Assert.That(width, Is.EqualTo(1));
        Assert.That(height, Is.EqualTo(2));
        AssertColor(pixels[0], 0, 0, 255, 255);
        AssertColor(pixels[1], 255, 0, 0, 255);
    }

    [Test]
    public void Load_32BitBmp_PreservesAlphaAndTextureDimensions()
    {
        byte[] data = CreateBmp32(1, 1, new byte[] { 30, 20, 10, 40 });

        _texture = BmpLoader.Load(data, mipChain: false);

        Assert.That(_texture.width, Is.EqualTo(1));
        Assert.That(_texture.height, Is.EqualTo(1));
        AssertColor(_texture.GetPixels32()[0], 10, 20, 30, 40);
    }

    [Test]
    public void Load_24BitBmp_PngRoundTripPreservesPixels()
    {
        _texture = BmpLoader.Load(CreateBmp24(2, 1, false, new byte[] { 30, 20, 10, 60, 50, 40, 0, 0 }), mipChain: false);
        byte[] png = _texture.EncodeToPNG();
        Assert.That(png, Is.Not.Null);
        Assert.That(png.Length, Is.GreaterThan(8));
        Assert.That(png[0], Is.EqualTo(0x89));
        Assert.That(png[1], Is.EqualTo((byte)'P'));
        Assert.That(png[2], Is.EqualTo((byte)'N'));
        Assert.That(png[3], Is.EqualTo((byte)'G'));

        _roundTripTexture = new Texture2D(2, 1, TextureFormat.RGBA32, false);
        Assert.That(_roundTripTexture.LoadImage(png), Is.True);
        Color32[] actual = _roundTripTexture.GetPixels32();
        AssertColor(actual[0], 10, 20, 30, 255);
        AssertColor(actual[1], 40, 50, 60, 255);
    }

    [Test]
    public void Decode_TruncatedPixelData_ThrowsFormatException()
    {
        byte[] data = CreateBmp24(1, 1, false, Array.Empty<byte>());

        Assert.Throws<FormatException>(() => BmpLoader.Decode(data, out _, out _));
    }

    private static byte[] CreateBmp24(int width, int height, bool topDown, byte[] pixelRows)
    {
        int stride = ((width * 24 + 31) / 32) * 4;
        return CreateBmp(width, height, 24, stride, topDown, pixelRows);
    }

    private static byte[] CreateBmp32(int width, int height, byte[] pixelRows)
    {
        int stride = width * 4;
        return CreateBmp(width, height, 32, stride, false, pixelRows);
    }

    private static byte[] CreateBmp(int width, int height, int bpp, int stride, bool topDown, byte[] pixelRows)
    {
        const int dataOffset = 54;
        byte[] data = new byte[dataOffset + pixelRows.Length];
        data[0] = (byte)'B';
        data[1] = (byte)'M';
        WriteU32(data, 2, (uint)data.Length);
        WriteU32(data, 10, dataOffset);
        WriteU32(data, 14, 40);
        WriteU32(data, 18, (uint)width);
        WriteU32(data, 22, unchecked((uint)(topDown ? -height : height)));
        WriteU16(data, 26, 1);
        WriteU16(data, 28, (ushort)bpp);
        WriteU32(data, 34, (uint)(stride * height));
        Buffer.BlockCopy(pixelRows, 0, data, dataOffset, pixelRows.Length);
        return data;
    }

    private static void WriteU16(byte[] data, int offset, ushort value)
    {
        data[offset] = (byte)value;
        data[offset + 1] = (byte)(value >> 8);
    }

    private static void WriteU32(byte[] data, int offset, uint value)
    {
        data[offset] = (byte)value;
        data[offset + 1] = (byte)(value >> 8);
        data[offset + 2] = (byte)(value >> 16);
        data[offset + 3] = (byte)(value >> 24);
    }

    private static void AssertColor(Color32 actual, byte r, byte g, byte b, byte a)
    {
        Assert.That(actual.r, Is.EqualTo(r));
        Assert.That(actual.g, Is.EqualTo(g));
        Assert.That(actual.b, Is.EqualTo(b));
        Assert.That(actual.a, Is.EqualTo(a));
    }
}
