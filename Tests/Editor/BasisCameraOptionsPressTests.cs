using Basis.HandheldCameraSystem;
using NUnit.Framework;

namespace Basis.Tests.Camera
{
    /// <summary>When a press of the options button belongs to a control of the camera's screen, and when it is a click.</summary>
    public class BasisCameraOptionsPressTests
    {
        [Test]
        public void APress_GoesToWhatItBeganOn()
        {
            OptionsPress press = new OptionsPress();
            Assert.That(press.IsHeld(false, true), Is.False);
            Assert.That(press.IsHeld(true, true), Is.False);
            // The pointer leaves while it is held.
            Assert.That(press.IsHeld(true, false), Is.False);
            Assert.That(press.IsTaken, Is.True);
            Assert.That(press.IsHeld(false, false), Is.False);
            Assert.That(press.IsHeld(true, false), Is.True);
            // It arrives over a control while it is held.
            Assert.That(press.IsHeld(true, true), Is.True);
            Assert.That(press.IsTaken, Is.False);
        }

        [Test]
        public void AClick_IsShortAndStaysOnOneControl()
        {
            object one = new object(), two = new object();
            OptionsClick click = new OptionsClick();
            Assert.That(click.Tick(one, true, 0f), Is.False);
            Assert.That(click.Tick(one, false, 0.2f), Is.True);
            Assert.That(click.Tick(one, false, 0.3f), Is.False);

            click.Tick(one, true, 1f);
            Assert.That(click.Tick(one, false, 1f + OptionsClick.LongestHold + 0.1f), Is.False);

            click.Tick(one, true, 3f);
            click.Tick(two, true, 3.1f);
            Assert.That(click.Tick(two, false, 3.2f), Is.False);

            // Away and back again is not a click either.
            click.Tick(one, true, 4f);
            click.Tick(null, true, 4.1f);
            Assert.That(click.Tick(one, false, 4.2f), Is.False);

            click.Tick(null, true, 5f);
            Assert.That(click.Tick(one, false, 5.1f), Is.False);
        }

        [Test]
        public void AQuestion_IsAboutWhatTheControlStandsForAndNeverAReset()
        {
            string preset = null;
            bool removed = false;
            ControlDefault question = ControlDefault.Question("camera.userMode.remove", () => preset, "library.remove", () => removed = true);
            Assert.That(question.Named(), Is.Null, "a button without a preset of the player's asks nothing");
            preset = "Evening";
            Assert.That(question.Named(), Is.EqualTo("Evening"));
            Assert.That((question.Accept, removed), Is.EqualTo(("library.remove", false)));
            question.Reset();
            Assert.That(removed, Is.True);
        }

        [Test]
        public void ADefault_IsOnlyOfferedWhileTheValueIsOffIt()
        {
            float value = 0.8f;
            float? usual = 0.5f;
            ControlDefault slider = ControlDefault.Slider("Smoothing", () => value, () => usual, to => value = to);
            Assert.That(slider.TryDescribe(out string now, out string standard), Is.True);
            Assert.That(now, Is.EqualTo("0.8"));
            Assert.That(standard, Is.EqualTo("0.5"));
            slider.Reset();
            Assert.That(value, Is.EqualTo(0.5f));
            Assert.That(slider.TryDescribe(out _, out _), Is.False);

            value = 0.8f;
            usual = null;
            Assert.That(slider.TryDescribe(out _, out _), Is.False);
            slider.Reset();
            Assert.That(value, Is.EqualTo(0.8f));
        }
    }
}
