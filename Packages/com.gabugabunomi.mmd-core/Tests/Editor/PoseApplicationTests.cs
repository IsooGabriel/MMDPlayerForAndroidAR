using System.Collections.Generic;
using System.Threading.Tasks;
using MMDPlayerForVR.Pose.Application;
using MMDPlayerForVR.Pose.Domain;
using NUnit.Framework;
using UnityEngine;

public class ApplyInitialPoseUseCaseTests
{
    [Test]
    public async Task ExecuteAsync_MemoryVmd_AppliesEarliestBoneFrameAndSnapsPhysics()
    {
        var frames = new List<VmdBoneFrame>
        {
            new VmdBoneFrame { name = "Bone", frame = 5, pos = new Vector3(5, 0, 0), rot = Quaternion.identity },
            new VmdBoneFrame { name = "Bone", frame = 0, pos = new Vector3(1, 2, 3), rot = Quaternion.identity }
        };
        var parser = new FixedVmdParser(frames);
        var applier = new RecordingPoseApplier();
        var useCase = new ApplyInitialPoseUseCase(new InMemoryReader(), parser);

        await useCase.ExecuteAsync(applier, null, "memory/motion.vmd");

        Assert.That(applier.Pose, Is.Not.Null);
        Assert.That(applier.Pose.bones["Bone"].pos, Is.EqualTo(new Vector3(1, 2, 3)));
        Assert.That(applier.TeleportedBodies, Is.True);
    }

    private sealed class InMemoryReader : IStreamingAssetsReader
    {
        public Task<byte[]> ReadAllBytesAsync(string path)
        {
            return Task.FromResult(new byte[] { 1 });
        }

        public Task<bool> ExistsAsync(string path)
        {
            return Task.FromResult(true);
        }
    }

    private sealed class FixedVmdParser : IVmdParser
    {
        private readonly IReadOnlyList<VmdBoneFrame> _frames;

        public FixedVmdParser(IReadOnlyList<VmdBoneFrame> frames)
        {
            _frames = frames;
        }

        public IReadOnlyList<VmdBoneFrame> ParseBoneFrames(byte[] data)
        {
            return _frames;
        }

        public IReadOnlyDictionary<string, bool> ParseIkStates(byte[] data)
        {
            return new Dictionary<string, bool>();
        }
    }

    private sealed class RecordingPoseApplier : IPoseApplier
    {
        public PoseState Pose { get; private set; }
        public bool TeleportedBodies { get; private set; }

        public void Apply(PoseState pose)
        {
            Pose = pose;
        }

        public void TeleportBodiesForPhysics()
        {
            TeleportedBodies = true;
        }
    }
}

public class TransformPoseApplierTests
{
    private GameObject _boneObject;

    [TearDown]
    public void TearDown()
    {
        if (_boneObject != null)
        {
            Object.DestroyImmediate(_boneObject);
        }
    }

    [Test]
    public void Apply_UnknownBoneEntry_KeepsOtherBoneAndLogsWarning()
    {
        _boneObject = new GameObject("Bone");
        _boneObject.transform.localPosition = new Vector3(1, 2, 3);
        var applier = new MMDPlayerForVR.Pose.Infrastructure.TransformPoseApplier(
            new Dictionary<string, Transform> { ["Bone"] = _boneObject.transform },
            new List<MMDPlayerForVR.PmxImporter.Builders.PmxPhysicsSync>());
        var pose = new PoseState();
        pose.bones["Bone"] = new BonePose { pos = new Vector3(2, 0, -1), rot = Quaternion.identity };
        pose.bones["Missing"] = new BonePose { pos = Vector3.one, rot = Quaternion.identity };
        UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, "[Pose] 対応するボーンなし: Missing");

        Assert.DoesNotThrow(() => applier.Apply(pose));
        Assert.That(_boneObject.transform.localPosition, Is.EqualTo(new Vector3(3, 2, 2)));
    }

    [Test]
    public void Apply_BoneRotation_AppliesLocalRotation()
    {
        _boneObject = new GameObject("Bone");
        var applier = new MMDPlayerForVR.Pose.Infrastructure.TransformPoseApplier(
            new Dictionary<string, Transform> { ["Bone"] = _boneObject.transform },
            new List<MMDPlayerForVR.PmxImporter.Builders.PmxPhysicsSync>());
        var pose = new PoseState();
        pose.bones["Bone"] = new BonePose { pos = Vector3.zero, rot = Quaternion.Euler(0, 0, 90) };

        applier.Apply(pose);

        Assert.That(Quaternion.Angle(_boneObject.transform.localRotation, Quaternion.Euler(0, 0, 90)), Is.LessThan(1e-4f));
    }
}

public class CcdIkSolverTests
{
    private GameObject _root;

    [TearDown]
    public void TearDown()
    {
        if (_root != null) Object.DestroyImmediate(_root);
    }

    [Test]
    public void Solve_ReachableTarget_RotatesSingleLinkToTarget()
    {
        Transform link = CreateChain(out Transform effector, out Transform target);
        target.position = new Vector3(0, 1, 0);
        var solver = new MMDPlayerForVR.Pose.Infrastructure.CcdIkSolver(
            new Dictionary<string, Transform> { ["IK"] = target, ["Effector"] = effector, ["Link"] = link });

        solver.Solve(CreateChainData(100), null);

        Assert.That(Vector3.Distance(effector.position, target.position), Is.LessThan(1e-4f));
        Assert.That(Quaternion.Angle(link.localRotation, Quaternion.Euler(0, 0, 90)), Is.LessThan(1e-3f));
    }

    [Test]
    public void Solve_UnreachableTarget_FinishesWithFiniteTransform()
    {
        Transform link = CreateChain(out _, out Transform target);
        target.position = new Vector3(3, 0, 0);
        var solver = new MMDPlayerForVR.Pose.Infrastructure.CcdIkSolver(
            new Dictionary<string, Transform> { ["IK"] = target, ["Effector"] = link.GetChild(0), ["Link"] = link });

        Assert.DoesNotThrow(() => solver.Solve(CreateChainData(12), null));
        Quaternion result = link.localRotation;
        Assert.That(float.IsNaN(result.x) || float.IsInfinity(result.x), Is.False);
        Assert.That(Vector3.Distance(link.GetChild(0).position, target.position), Is.GreaterThan(1f));
    }

    [Test, Category("KnownIssue")]
    public void Solve_XAxisLimitedKnee_StaysWithinConfiguredBendRange()
    {
        Transform link = CreateChain(out Transform effector, out Transform target);
        effector.localPosition = new Vector3(0, 0, 1);
        target.position = new Vector3(0, 1, 0);
        var solver = new MMDPlayerForVR.Pose.Infrastructure.CcdIkSolver(
            new Dictionary<string, Transform> { ["IK"] = target, ["Effector"] = effector, ["Link"] = link });
        IkChain chain = CreateChainData(20);
        chain.Links[0] = new IkLinkData
        {
            BoneName = "Link", HasAngleLimit = true, IsXAxisOnlyLimit = true,
            LowerLimit = new Vector3(0, -180, -180), UpperLimit = new Vector3(90, 180, 180)
        };

        solver.Solve(chain, null);

        float angle = link.localRotation.eulerAngles.x;
        if (angle > 180) angle -= 360;
        Assert.That(angle, Is.InRange(0f, 90f));
    }

    private Transform CreateChain(out Transform effector, out Transform target)
    {
        _root = new GameObject("IKRoot");
        var linkObject = new GameObject("Link");
        linkObject.transform.SetParent(_root.transform, false);
        var effectorObject = new GameObject("Effector");
        effectorObject.transform.SetParent(linkObject.transform, false);
        effectorObject.transform.localPosition = Vector3.right;
        var targetObject = new GameObject("IK");
        targetObject.transform.SetParent(_root.transform, false);
        targetObject.transform.localPosition = Vector3.right;
        effector = effectorObject.transform;
        target = targetObject.transform;
        return linkObject.transform;
    }

    private static IkChain CreateChainData(int loops)
    {
        return new IkChain
        {
            IkBoneName = "IK", TargetBoneName = "Effector", LoopCount = loops,
            LimitAngleRadians = Mathf.PI, Links = new[] { new IkLinkData { BoneName = "Link" } }
        };
    }
}

public class AppendTransformSolverTests
{
    private GameObject _root;

    [TearDown]
    public void TearDown()
    {
        if (_root != null) Object.DestroyImmediate(_root);
    }

    [TestCase(1f, 90f, 2f)]
    [TestCase(0.5f, 45f, 1f)]
    public void Apply_RotationAndTranslationAppend_AppliesExpectedRatio(float ratio, float expectedDegrees, float expectedX)
    {
        _root = new GameObject("Root");
        var parent = new GameObject("Parent"); parent.transform.SetParent(_root.transform, false);
        var child = new GameObject("Child"); child.transform.SetParent(_root.transform, false);
        var map = new Dictionary<string, Transform> { ["Parent"] = parent.transform, ["Child"] = child.transform };
        var solver = new MMDPlayerForVR.Pose.Infrastructure.AppendTransformSolver(map);
        parent.transform.localPosition = new Vector3(2, 0, 0);
        parent.transform.localRotation = Quaternion.Euler(0, 0, 90);

        solver.Apply(new AppendTransform
        {
            BoneIndex = 1, BoneName = "Child", ParentBoneName = "Parent", ParentBoneIndex = 0,
            Ratio = ratio, AppliesRotation = true, AppliesTranslation = true
        });

        Assert.That(child.transform.localPosition.x, Is.EqualTo(expectedX).Within(1e-4f));
        Assert.That(Quaternion.Angle(child.transform.localRotation, Quaternion.Euler(0, 0, expectedDegrees)), Is.LessThan(1e-3f));
    }
}

public class PoseTransformEvaluatorTests
{
    [Test]
    public void Evaluate_AppendAndIkOnSameBone_AppliesAppendBeforeIk()
    {
        var order = new List<string>();
        var append = new RecordingAppendSolver(order);
        var ik = new RecordingIkSolver(order);
        var bones = new[]
        {
            new MMDPlayerForVR.PmxImporter.Core.PmxBone { Name = "Parent", DeformLayer = 0 },
            new MMDPlayerForVR.PmxImporter.Core.PmxBone
            {
                Name = "IKBone", DeformLayer = 1, AppendParentBoneIndex = 0, AppendRatio = 1,
                Flags = MMDPlayerForVR.PmxImporter.Core.PmxBoneFlags.RotationAppend
            }
        };
        var chain = new IkChain { IkBoneIndex = 1, IkBoneName = "IKBone" };
        var context = new MMDPlayerForVR.Pose.Infrastructure.PoseEvaluationContextAdapter(bones, new[] { chain });

        new MMDPlayerForVR.Pose.Infrastructure.PoseTransformEvaluator(append, ik, context).Evaluate(context, null);

        Assert.That(order, Is.EqualTo(new[] { "append:IKBone", "ik:IKBone" }));
    }

    [Test]
    public void Adapter_EvaluationSteps_SortsByDeformLayerThenBoneIndex()
    {
        var bones = new[]
        {
            new MMDPlayerForVR.PmxImporter.Core.PmxBone { Name = "Late", DeformLayer = 2 },
            new MMDPlayerForVR.PmxImporter.Core.PmxBone { Name = "First", DeformLayer = 0 },
            new MMDPlayerForVR.PmxImporter.Core.PmxBone { Name = "Second", DeformLayer = 0 }
        };
        var context = new MMDPlayerForVR.Pose.Infrastructure.PoseEvaluationContextAdapter(bones, null);

        Assert.That(context.EvaluationSteps[0].BoneName, Is.EqualTo("First"));
        Assert.That(context.EvaluationSteps[1].BoneName, Is.EqualTo("Second"));
        Assert.That(context.EvaluationSteps[2].BoneName, Is.EqualTo("Late"));
    }

    private sealed class RecordingAppendSolver : MMDPlayerForVR.Pose.Application.IAppendTransformSolver
    {
        private readonly List<string> _order;
        public RecordingAppendSolver(List<string> order) { _order = order; }
        public void Apply(AppendTransform value) { _order.Add("append:" + value.BoneName); }
    }

    private sealed class RecordingIkSolver : MMDPlayerForVR.Pose.Application.IIkSolver
    {
        private readonly List<string> _order;
        public RecordingIkSolver(List<string> order) { _order = order; }
        public void Solve(IReadOnlyList<IkChain> chains, IReadOnlyDictionary<string, bool> states) { }
        public void Solve(IkChain chain, IReadOnlyDictionary<string, bool> states) { _order.Add("ik:" + chain.IkBoneName); }
    }
}
