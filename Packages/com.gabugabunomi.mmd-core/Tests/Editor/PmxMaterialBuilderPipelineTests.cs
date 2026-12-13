using System.Collections.Generic;
using System.Threading.Tasks;
using MMDPlayerForVR.PmxImporter;
using MMDPlayerForVR.PmxImporter.Builders;
using MMDPlayerForVR.PmxImporter.Parsers;
using MMDPlayerForVR.Pose.Application;
using NUnit.Framework;
using UnityEngine;

public class PmxMaterialBuilderPipelineTests
{
    private GameObject _model;
    private PmxMaterialTemplates _templates;
    private Material _templateMaterial;
    private Texture2D _sourceTexture;

    [TearDown]
    public void TearDown()
    {
        if (_model != null)
        {
            foreach (var renderer in _model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (renderer.sharedMesh != null) Object.DestroyImmediate(renderer.sharedMesh);
                foreach (Material material in renderer.sharedMaterials)
                {
                    if (material != null)
                    {
                        Texture texture = material.mainTexture;
                        Object.DestroyImmediate(material);
                        if (texture != null && texture != _templateMaterial.mainTexture) Object.DestroyImmediate(texture);
                    }
                }
            }
            Object.DestroyImmediate(_model);
        }
        if (_sourceTexture != null) Object.DestroyImmediate(_sourceTexture);
        if (_templateMaterial != null) Object.DestroyImmediate(_templateMaterial);
        if (_templates != null) Object.DestroyImmediate(_templates);
    }

    [TestCase("png")]
    [TestCase("bmp")]
    [TestCase("tga")]
    public async Task ImportAsync_TextureFormat_LoadsTextureOnMaterial(string format)
    {
        byte[] textureBytes = CreateTextureBytes(format);
        var reader = new DictionaryReader(TestPmxBuilder.CreateMinimal(texturePath: "sample." + format),
            new Dictionary<string, byte[]> { ["memory/sample." + format] = textureBytes });
        PmxImporterPipeline pipeline = CreatePipeline(reader);

        _model = await pipeline.ImportAsync("memory/model.pmx");

        Assert.That(_model, Is.Not.Null);
        Material material = _model.GetComponent<SkinnedMeshRenderer>().sharedMaterials[0];
        Assert.That(material.mainTexture, Is.Not.Null);
        Assert.That(material.mainTexture.width, Is.EqualTo(2));
        Assert.That(material.mainTexture.height, Is.EqualTo(1));
    }

    [Test]
    public async Task ImportAsync_MissingTexture_CreatesMaterialWithFallbackTexture()
    {
        var reader = new DictionaryReader(TestPmxBuilder.CreateMinimal(texturePath: "missing.png"), new Dictionary<string, byte[]>());
        PmxImporterPipeline pipeline = CreatePipeline(reader);

        _model = await pipeline.ImportAsync("memory/model.pmx");

        Assert.That(_model, Is.Not.Null);
        Material material = _model.GetComponent<SkinnedMeshRenderer>().sharedMaterials[0];
        Assert.That(material, Is.Not.Null);
        Assert.That(material.mainTexture, Is.Not.Null);
        Assert.That(material.mainTexture.width, Is.EqualTo(2));
        Assert.That(material.mainTexture.height, Is.EqualTo(2));
    }

    private PmxImporterPipeline CreatePipeline(DictionaryReader reader)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Assert.That(shader, Is.Not.Null);
        _templates = ScriptableObject.CreateInstance<PmxMaterialTemplates>();
        _templateMaterial = new Material(shader);
        _templates.opaque = _templateMaterial;
        _templates.cutout = _templateMaterial;
        _templates.transparent = _templateMaterial;
        return new PmxImporterPipeline(new PmxParser(), reader, new PmxMeshBuilder(), new PmxBoneBuilder(),
            new PmxMaterialBuilder(_templates, reader), new PmxPhysicsBuilder());
    }

    private byte[] CreateTextureBytes(string format)
    {
        if (format == "png")
        {
            _sourceTexture = new Texture2D(2, 1, TextureFormat.RGBA32, false);
            _sourceTexture.SetPixels32(new[] { new Color32(255, 0, 0, 255), new Color32(0, 255, 0, 255) });
            _sourceTexture.Apply();
            return _sourceTexture.EncodeToPNG();
        }

        if (format == "bmp")
        {
            byte[] data = new byte[62];
            data[0] = (byte)'B'; data[1] = (byte)'M';
            WriteU32(data, 2, (uint)data.Length); WriteU32(data, 10, 54); WriteU32(data, 14, 40);
            WriteU32(data, 18, 2); WriteU32(data, 22, 1); WriteU16(data, 26, 1); WriteU16(data, 28, 24);
            WriteU32(data, 34, 8);
            byte[] pixels = { 0, 0, 255, 0, 255, 0, 0, 0 };
            System.Buffer.BlockCopy(pixels, 0, data, 54, pixels.Length);
            return data;
        }

        byte[] tga = new byte[24];
        tga[2] = 2; tga[12] = 2; tga[14] = 1; tga[16] = 24;
        byte[] tgaPixels = { 0, 0, 255, 0, 255, 0 };
        System.Buffer.BlockCopy(tgaPixels, 0, tga, 18, tgaPixels.Length);
        return tga;
    }

    private static void WriteU16(byte[] data, int offset, ushort value)
    {
        data[offset] = (byte)value; data[offset + 1] = (byte)(value >> 8);
    }

    private static void WriteU32(byte[] data, int offset, uint value)
    {
        data[offset] = (byte)value; data[offset + 1] = (byte)(value >> 8);
        data[offset + 2] = (byte)(value >> 16); data[offset + 3] = (byte)(value >> 24);
    }

    private sealed class DictionaryReader : IStreamingAssetsReader
    {
        private readonly byte[] _pmx;
        private readonly Dictionary<string, byte[]> _files;
        public DictionaryReader(byte[] pmx, Dictionary<string, byte[]> files) { _pmx = pmx; _files = files; }
        public Task<byte[]> ReadAllBytesAsync(string path)
        {
            string normalizedPath = path.Replace('\\', '/');
            if (_files.TryGetValue(normalizedPath, out byte[] bytes)) return Task.FromResult(bytes);
            if (normalizedPath == "memory/model.pmx") return Task.FromResult(_pmx);
            return Task.FromResult<byte[]>(null);
        }
        public Task<bool> ExistsAsync(string path)
        {
            string normalizedPath = path.Replace('\\', '/');
            return Task.FromResult(_files.ContainsKey(normalizedPath));
        }
    }
}
