using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using CameraAnchorKind = BasisHandHeldCameraInteractable.CameraAnchorKind;
using CameraPinSpace = BasisHandHeldCameraInteractable.CameraPinSpace;

namespace Basis.Tests.Camera
{
    public class BasisCameraPropTargetTests
    {
        private const string Url = "test://camera-prop-target";

        private readonly List<GameObject> _spawned = new List<GameObject>();
        private BasisHandHeldCamera _camera;

        [SetUp]
        public void SetUp()
        {
            _camera = Track(new GameObject("HandHeldCameraUnderTest")).AddComponent<BasisHandHeldCamera>();
        }

        [TearDown]
        public void TearDown()
        {
            BasisRuntimeSpawnRegistry.ClearAll(Url);
            foreach (GameObject go in _spawned)
            {
                if (go != null)
                {
                    Object.DestroyImmediate(go);
                }
            }
            _spawned.Clear();
        }

        private GameObject Track(GameObject go)
        {
            _spawned.Add(go);
            return go;
        }

        private static void Register(GameObject go, string id)
        {
            BasisRuntimeSpawnRegistry.AddGameObject(Url, id, go, "tester", false, false, BasisRuntimeSpawnRegistry.SpawnMethod.Local, null, out _);
        }

        private GameObject SpawnProp(string id)
        {
            GameObject root = Track(new GameObject(id));
            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.name = "Body";
            body.transform.SetParent(root.transform, false);
            body.AddComponent<Rigidbody>();
            Register(root, id);
            return root;
        }

        [Test]
        public void TheListHoldsPropsAndNotTheCamera()
        {
            Register(_camera.gameObject, "camera");
            SpawnProp("monkey");
            SpawnProp("monkey-2");

            List<BasisCameraPropTargets.Entry> entries = new List<BasisCameraPropTargets.Entry>();
            BasisCameraPropTargets.Collect(entries);

            Assert.That(BasisCameraPropTargets.IndexOf(entries, "camera"), Is.EqualTo(-1));
            int first = BasisCameraPropTargets.IndexOf(entries, "monkey");
            int second = BasisCameraPropTargets.IndexOf(entries, "monkey-2");
            Assert.That(first, Is.GreaterThanOrEqualTo(0));
            Assert.That(second, Is.GreaterThanOrEqualTo(0));
            Assert.That(entries[first].Label, Is.Not.EqualTo(entries[second].Label), "Two of the same prop have to be told apart.");
        }

        [Test]
        public void AnchoringToAPropRidesThePartThatMoves()
        {
            Transform body = SpawnProp("monkey").transform.Find("Body");

            Assert.That(_camera.SetAnchorToProp("monkey"), Is.True);
            body.position = new Vector3(3f, 1f, -2f);

            Assert.That(_camera.PinSpace, Is.EqualTo(CameraPinSpace.Attached));
            Assert.That(_camera.AnchorKind, Is.EqualTo(CameraAnchorKind.Object));
            Assert.That(_camera.AnchorPropId, Is.EqualTo("monkey"));
            Assert.That(_camera.TryResolveAnchorPose(out Vector3 position, out _), Is.True);
            Assert.That(Vector3.Distance(position, body.position), Is.LessThan(1e-4f));

            _camera.ClearAnchorTarget();
            Assert.That(_camera.AnchorPropId, Is.Null);
        }

        [Test]
        public void AnUnknownPropChangesNothing()
        {
            Assert.That(_camera.SetAnchorToProp("missing"), Is.False);
            Assert.That(_camera.SetFollowTargetProp("missing"), Is.False);
            Assert.That(_camera.AnchorKind, Is.EqualTo(CameraAnchorKind.None));
            Assert.That(_camera.IsFollowingProp, Is.False);
        }

        [Test]
        public void AFollowedPropIsFilmedAtItsCentre()
        {
            Transform body = SpawnProp("monkey").transform.Find("Body");
            body.localScale = Vector3.one * 2f;
            Assert.That(_camera.SetFollowTargetProp("monkey"), Is.True);
            body.position = new Vector3(5f, 2f, 1f);

            Assert.That(_camera.TryGetFollowFocusPoint(out Vector3 point), Is.True);
            Assert.That(Vector3.Distance(point, body.position), Is.LessThan(1e-4f));
        }

        [Test]
        public void APlayerAndAPropAreNeverBothFollowed()
        {
            SpawnProp("monkey");
            _camera.SetFollowTargetProp("monkey");
            _camera.SetFollowTargetPlayer(4);
            Assert.That(_camera.IsFollowingProp, Is.False);

            _camera.SetFollowTargetProp("monkey");
            Assert.That(_camera.TryGetFollowTargetPlayer(out _), Is.False);
            Assert.That(_camera.FollowTargetPropId, Is.EqualTo("monkey"));
        }

        [Test]
        public void ADestroyedPropHandsTheShotBack()
        {
            GameObject prop = SpawnProp("monkey");
            _camera.SetFollowTargetProp("monkey");
            Object.DestroyImmediate(prop);

            _camera.TryGetFollowFocusPoint(out _);
            Assert.That(_camera.IsFollowingProp, Is.False);
        }
    }
}
