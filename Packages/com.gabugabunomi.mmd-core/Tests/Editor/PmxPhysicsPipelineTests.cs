using System.Collections.Generic;
using System.Threading.Tasks;
using MMDPlayerForVR.PmxImporter;
using MMDPlayerForVR.PmxImporter.Builders;
using MMDPlayerForVR.PmxImporter.Core;
using MMDPlayerForVR.PmxImporter.Parsers;
using MMDPlayerForVR.Pose.Application;
using NUnit.Framework;
using UnityEngine;

public class PmxPhysicsPipelineTests
{
    private GameObject _model;
    private PmxMaterialTemplates _templates;
    private Material _templateMaterial;

    [TearDown]
    public void TearDown()
    {
        if (_model != null)
        {
            foreach (var renderer in _model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (renderer.sharedMesh != null) Object.DestroyImmediate(renderer.sharedMesh);
                foreach (Material material in renderer.sharedMaterials)
                    if (material != null) Object.DestroyImmediate(material);
            }
            Object.DestroyImmediate(_model);
        }
        if (_templateMaterial != null) Object.DestroyImmediate(_templateMaterial);
        if (_templates != null) Object.DestroyImmediate(_templates);
    }

    [Test]
    public async Task ImportAsync_RigidBodiesAndJoint_CreatesExpectedPhysicsComponents()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Assert.That(shader, Is.Not.Null);
        _templates = ScriptableObject.CreateInstance<PmxMaterialTemplates>();
        _templateMaterial = new Material(shader);
        _templates.opaque = _templateMaterial;
        _templates.cutout = _templateMaterial;
        _templates.transparent = _templateMaterial;
        var reader = new FixedReader(TestPmxBuilder.CreateMinimal(includePhysics: true));
        var pipeline = new PmxImporterPipeline(new PmxParser(), reader, new PmxMeshBuilder(), new PmxBoneBuilder(),
            new PmxMaterialBuilder(_templates, reader), new PmxPhysicsBuilder());

        _model = await pipeline.ImportAsync("memory/model.pmx");

        Assert.That(_model, Is.Not.Null);
        Rigidbody[] bodies = _model.GetComponentsInChildren<Rigidbody>(true);
        Assert.That(bodies.Length, Is.EqualTo(3));
        Assert.That(_model.GetComponentsInChildren<SphereCollider>(true).Length, Is.EqualTo(1));
        Assert.That(_model.GetComponentsInChildren<BoxCollider>(true).Length, Is.EqualTo(1));
        Assert.That(_model.GetComponentsInChildren<CapsuleCollider>(true).Length, Is.EqualTo(1));

        Rigidbody sphere = FindBody(bodies, "Sphere");
        Rigidbody box = FindBody(bodies, "Box");
        Rigidbody capsule = FindBody(bodies, "Capsule");
        Assert.That(sphere.mass, Is.EqualTo(2f).Within(1e-4f));
        Assert.That(Vector3.Distance(sphere.position, new Vector3(0.1f, 0.2f, 0.3f)), Is.LessThan(1e-4f));
        Assert.That(sphere.GetComponent<SphereCollider>().radius, Is.EqualTo(0.1f).Within(1e-4f));
        Assert.That(box.GetComponent<BoxCollider>().size, Is.EqualTo(new Vector3(0.2f, 0.4f, 0.6f)));
        Assert.That(capsule.GetComponent<CapsuleCollider>().radius, Is.EqualTo(0.05f).Within(1e-4f));
        Assert.That(capsule.GetComponent<CapsuleCollider>().height, Is.EqualTo(0.2f).Within(1e-4f));

        ConfigurableJoint[] joints = _model.GetComponentsInChildren<ConfigurableJoint>(true);
        Assert.That(joints.Length, Is.EqualTo(1));
        Assert.That(joints[0].connectedBody, Is.SameAs(sphere));
        Assert.That(joints[0].GetComponent<Rigidbody>(), Is.SameAs(box));
    }

    private static Rigidbody FindBody(IEnumerable<Rigidbody> bodies, string name)
    {
        foreach (Rigidbody body in bodies)
            if (body.name == "[RB] " + name) return body;
        Assert.Fail("RigidBody not found: " + name);
        return null;
    }

    private sealed class FixedReader : IStreamingAssetsReader
    {
        private readonly byte[] _bytes;
        public FixedReader(byte[] bytes) { _bytes = bytes; }
        public Task<byte[]> ReadAllBytesAsync(string path) { return Task.FromResult(_bytes); }
        public Task<bool> ExistsAsync(string path) { return Task.FromResult(true); }
    }
}
