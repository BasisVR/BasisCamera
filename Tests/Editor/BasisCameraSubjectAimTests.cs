using Basis.Cinematics;
using NUnit.Framework;
using UnityEngine;

namespace Basis.Tests.Camera
{
    public class BasisCameraSubjectAimTests
    {
        private static readonly Vector3 Normal = new Vector3(1f, 1.6f, 2f);
        private static readonly Vector3 Head = new Vector3(1.1f, 1.55f, 2.2f);
        private static readonly Vector3 Part = new Vector3(0.6f, 0.9f, 2.1f);

        [Test]
        public void NormalAimsAtTheHeadHeightPointFollowAlwaysUsed()
        {
            Assert.That(BasisCameraSubjectAim.LookPoint(BasisCameraAimPoint.Normal, Normal, Head, Part, 0f), Is.EqualTo(Normal));
        }

        [Test]
        public void HeadAimsAtTheHeadItself()
        {
            Assert.That(BasisCameraSubjectAim.LookPoint(BasisCameraAimPoint.Head, Normal, Head, Part, 0f), Is.EqualTo(Head));
        }

        [Test]
        public void ABodyPartIsAimedAtWhereItIsAndFallsBackToNormalWhileItCannotBeRead()
        {
            foreach (BasisCameraAimPoint aim in BasisCameraModifiers.AimPoints)
            {
                if (!BasisCameraSubjectAim.IsBodyPart(aim))
                {
                    continue;
                }
                Assert.That(BasisCameraSubjectAim.LookPoint(aim, Normal, Head, Part, 0f), Is.EqualTo(Part), aim.ToString());
                Assert.That(BasisCameraSubjectAim.LookPoint(aim, Normal, Head, null, 0f), Is.EqualTo(Normal), aim.ToString());
            }
        }

        [Test]
        public void HipsReadsWhatFullBodyWasSavedAs()
        {
            Assert.That((int)BasisCameraAimPoint.Hips, Is.EqualTo(2));
            Assert.That(BasisCameraModifiers.AimPoints.Length, Is.EqualTo(7));
        }

        [Test]
        public void TheHeightOffsetMovesEveryAimPoint()
        {
            foreach (BasisCameraAimPoint aim in BasisCameraModifiers.AimPoints)
            {
                Vector3 plain = BasisCameraSubjectAim.LookPoint(aim, Normal, Head, Part, 0f);
                Vector3 raised = BasisCameraSubjectAim.LookPoint(aim, Normal, Head, Part, 0.3f);

                Assert.That((raised - plain - Vector3.up * 0.3f).magnitude, Is.LessThan(1e-5f), aim.ToString());
            }
        }

        [Test]
        public void TheSubjectSizeIsTheAuthoredOneDownToAMinimum()
        {
            Assert.That(BasisCameraSubjectAim.FramingRadius(0.45f), Is.EqualTo(0.45f).Within(1e-4f));
            Assert.That(BasisCameraSubjectAim.FramingRadius(0f), Is.EqualTo(BasisCameraSubjectAim.MinimumRadius).Within(1e-4f));
        }
    }
}
