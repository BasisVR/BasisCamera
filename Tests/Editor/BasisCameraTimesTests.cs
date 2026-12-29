using NUnit.Framework;

namespace Basis.HandheldCameraSystem.Tests
{
    public sealed class BasisCameraTimesTests
    {
        [Test]
        public void AFileFromBeforeThemKeepsTheOldValues()
        {
            Assert.That(BasisCameraTimes.SanitizeCountdown(0), Is.EqualTo(5));
            Assert.That(BasisCameraTimes.SanitizeFadeAfter(0), Is.EqualTo(3));
            Assert.That(BasisCameraTimes.SanitizeFadeTo(0), Is.EqualTo(25));
            Assert.That(BasisCameraTimes.SanitizeCloseAfter(0), Is.EqualTo(6));
        }

        [Test]
        public void NothingOutsideTheListsComesThrough([Values(-7, 4, 999)] int broken)
        {
            Assert.That(BasisCameraTimes.SanitizeCountdown(broken), Is.EqualTo(5));
            Assert.That(BasisCameraTimes.SanitizeFadeAfter(broken), Is.EqualTo(3));
            Assert.That(BasisCameraTimes.SanitizeCloseAfter(broken), Is.EqualTo(6));
            Assert.That(BasisCameraTimes.SanitizeFadeTo(broken), Is.InRange(BasisCameraTimes.MinFadeTo, BasisCameraTimes.MaxFadeTo));
        }

        [Test]
        public void OffAndNeverNeverComeDue()
        {
            Assert.That(BasisCameraTimes.SanitizeFadeAfter(BasisCameraTimes.Never), Is.EqualTo(BasisCameraTimes.Never));
            Assert.That(BasisCameraTimes.IsPast(BasisCameraTimes.Never, 100000f), Is.False);
            Assert.That(BasisCameraTimes.IsPast(3, 2.9f), Is.False);
            Assert.That(BasisCameraTimes.IsPast(3, 3.1f), Is.True);
        }
    }
}
