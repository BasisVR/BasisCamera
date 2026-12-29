using System;
using System.Collections.Generic;
using System.Linq;
using Basis.Cinematics;
using NUnit.Framework;
using Page = Basis.Cinematics.BasisCameraSliderPage;
using Table = Basis.Cinematics.BasisCameraFollowSliders.Table;

namespace Basis.Tests.Camera
{
    /// <summary>What the Position and the Rotation drawer offer: each choice has its own, everything reads back what it is set to, and a reset puts back one drawer and nothing of the other.</summary>
    public class BasisCameraFollowSlidersTests
    {
        private static readonly Table[] Tables = { BasisCameraFollowSliders.Position, BasisCameraFollowSliders.Rotation };

        private static BasisCameraModifierStack In(BasisCameraFollowMode mode, BasisCameraRotationModifier aim = BasisCameraRotationModifier.Hold)
        {
            BasisCameraModifierStack stack = new BasisCameraModifierStack { rotationModifier = aim };
            BasisCameraFollowModes.Apply(stack, mode);
            return stack;
        }
        private static IEnumerable<(BasisCameraFollowMode, BasisCameraRotationModifier)> Pairs() => BasisCameraFollowModes.Ordered.SelectMany(mode => BasisCameraModifiers.RotationModifiers.Select(aim => (mode, aim)));
        private static string Keys(Table table, BasisCameraModifierStack stack, Page page) => string.Join(" ", table.Sliders.Where(slider => slider.IsShown(stack) && slider.Page == page).Select(slider => slider.LabelKey.Substring("camera.".Length)));

        [TestCase(BasisCameraFollowMode.Free, "")]
        [TestCase(BasisCameraFollowMode.Follow, "distanceZ follow.height follow.side smoothing")]
        [TestCase(BasisCameraFollowMode.Dolly, "dollyPosition smoothing")]
        [TestCase(BasisCameraFollowMode.Anchor, "distanceZ follow.height follow.side")]
        public void EachModeStartsWithItsOwn(BasisCameraFollowMode mode, string keys)
        {
            BasisCameraModifierStack stack = In(mode);
            Assert.That(string.Join(" ", Keys(BasisCameraFollowSliders.Position, stack, Page.Main).Split(' ').OrderBy(key => key)), Is.EqualTo(string.Join(" ", keys.Split(' ').OrderBy(key => key))));
        }

        [Test]
        public void ASoftAimHasItsFraming_AndAFirmOneOnlyWhatItUses()
        {
            BasisCameraModifierStack stack = In(BasisCameraFollowMode.Free, BasisCameraRotationModifier.LookAtSubject);
            stack.lookAt.softness = 0f;
            Assert.That(BasisCameraFollowSliders.Rotation.Sliders.Count(slider => slider.IsShown(stack)), Is.EqualTo(7));
            stack.lookAt.softness = 0.5f;
            string[] hidden = BasisCameraFollowSliders.Rotation.Sliders.Where(slider => !slider.IsShown(stack)).Select(slider => slider.LabelKey).ToArray();
            Assert.That(hidden, Has.No.Member("camera.dampRotation"));
            stack.lookAt.softness = 1f;
            Assert.That(BasisCameraFollowSliders.Rotation.Sliders.Where(slider => !slider.IsShown(stack)).Select(slider => slider.LabelKey), Is.EquivalentTo(hidden.Append("camera.dampRotation")));
        }

        [TestCase(BasisCameraMoveStyle.Simple, "", "maxTurnSpeed", "")]
        [TestCase(BasisCameraMoveStyle.Smooth, "", "maxTurnSpeed", "")]
        [TestCase(BasisCameraMoveStyle.Steady, "freeDistance", "freeAngle maxTurnSpeed", "")]
        [TestCase(BasisCameraMoveStyle.Weighted, "rigWeightBounce", "maxTurnSpeed", "rigWeightBounce")]
        public void AStyleBringsItsOwnSliders(BasisCameraMoveStyle style, string place, string aim, string weight)
        {
            BasisCameraModifierStack stack = In(BasisCameraFollowMode.Follow, BasisCameraRotationModifier.LookAtSubject);
            stack.follow.moveStyle = stack.turn.style = style;
            Assert.That(Keys(BasisCameraFollowSliders.Position, stack, Page.Style), Is.EqualTo(place));
            Assert.That(Keys(BasisCameraFollowSliders.Rotation, stack, Page.Style), Is.EqualTo(aim));
            Assert.That(Keys(BasisCameraFollowSliders.Rotation, stack, Page.Weight), Is.EqualTo(weight));
        }

        /// <summary>An effect that works on the place and the aim at once has one switch, not one in each drawer.</summary>
        [Test]
        public void TheEffectsHaveASwitch_AndSlidersOnceTheyAreOn()
        {
            foreach ((BasisCameraFollowMode mode, BasisCameraRotationModifier aim) in Pairs())
            {
                foreach (BasisCameraEffectModifier effect in new[] { BasisCameraEffectModifier.LookAhead, BasisCameraEffectModifier.SteadySubject, BasisCameraEffectModifier.RigWeight })
                {
                    BasisCameraModifierStack stack = In(mode, aim);
                    BasisCameraFollowChoice[] switches = Tables.SelectMany(table => table.Choices).Where(choice => choice.LabelKey == BasisCameraModifiers.NameKey(effect) && choice.IsFor(stack)).ToArray();
                    Assert.That(switches.Length, Is.LessThanOrEqualTo(1), mode + " " + aim + " " + effect);
                    if (switches.Length == 0)
                    {
                        continue;
                    }
                    int before = Tables.Sum(table => table.Sliders.Count(slider => slider.IsShown(stack)));
                    switches[0].Set(stack, 1);
                    Assert.That(stack.HasEffect(effect), Is.True);
                    Assert.That(Tables.Sum(table => table.Sliders.Count(slider => slider.IsShown(stack))), Is.EqualTo(before + 2), mode + " " + aim + " " + effect);
                    switches[0].Set(stack, 0);
                    Assert.That(stack.EffectCount, Is.EqualTo(0));
                }
            }
        }

        /// <summary>The point to follow is offered with the position, while that goes after somebody.</summary>
        [Test]
        public void ThePointToFollowIsOffered_WhereItDoesSomething()
        {
            foreach ((BasisCameraFollowMode mode, BasisCameraRotationModifier aim) in Pairs())
            {
                BasisCameraModifierStack stack = In(mode, aim);
                bool moves = mode == BasisCameraFollowMode.Follow;
                bool[] offered = Tables.Select(table => table.Choices.Any(choice => choice.LabelKey == "camera.followPoint" && choice.IsFor(stack))).ToArray();
                Assert.That(offered, Is.EqualTo(new[] { moves, false }), mode + " " + aim);
            }
        }

        /// <summary>No page has more than stand below the buttons.</summary>
        [Test]
        public void EveryPageFitsBelowTheButtons()
        {
            foreach ((BasisCameraFollowMode mode, BasisCameraRotationModifier aim) in Pairs())
            {
                foreach (int dolly in new[] { 0, 1, 2 })
                {
                    BasisCameraModifierStack stack = In(mode, aim);
                    stack.dolly.mode = (BasisCameraDollyMode)dolly;
                    stack.lookAt.softness = 0.5f;
                    foreach (Table table in Tables)
                    {
                        foreach (Page page in Enum.GetValues(typeof(Page)))
                        {
                            Assert.That(table.Sliders.Count(slider => slider.IsShown(stack) && slider.Page == page), Is.LessThanOrEqualTo(4), mode + " " + aim + " " + page);
                        }
                    }
                }
            }
        }

        [Test]
        public void EverythingReadsBack_AndTheResetPutsBackOneDrawerAlone()
        {
            foreach ((BasisCameraFollowMode mode, BasisCameraRotationModifier aim) in Pairs())
            {
                foreach (Table table in Tables)
                {
                    BasisCameraModifierStack stack = In(mode, aim), fresh = In(mode, aim);
                    foreach (BasisCameraFollowSlider slider in table.Sliders.Where(slider => slider.IsFor(stack)))
                    {
                        foreach (float to in new[] { slider.Min * slider.Scale, slider.Max * slider.Scale })
                        {
                            BasisCameraModifierStack alone = In(mode, aim);
                            BasisCameraFollowSliders.Set(slider, alone, null, false, to);
                            alone.Sanitize();
                            Assert.That(BasisCameraFollowSliders.Get(slider, alone, null, false), Is.EqualTo(to).Within(0.01f), mode + " " + aim + " " + slider.LabelKey);
                            BasisCameraFollowSliders.Set(slider, stack, null, false, to);
                        }
                        Assert.That(BasisCameraFollowSliders.HasChanged(table, stack, fresh, null, false), Is.EqualTo(BasisCameraFollowSliders.CanReset(table, stack)));
                    }
                    foreach (BasisCameraFollowChoice choice in table.Choices.Where(choice => choice.IsFor(stack) && choice.LabelKey != "camera.bindingMode"))
                    {
                        int before = choice.Get(stack), other = choice.IsSwitch ? 1 - before : (before + 1) % choice.OptionKeys.Count;
                        choice.Set(stack, other);
                        Assert.That(choice.Get(stack), Is.EqualTo(other), mode + " " + aim + " " + choice.LabelKey);
                    }
                    if (BasisCameraFollowSliders.CanReset(table, stack))
                    {
                        BasisCameraFollowSliders.Reset(table, stack, fresh, null, false);
                        Assert.That(BasisCameraFollowSliders.HasChanged(table, stack, fresh, null, false), Is.False, mode + " " + aim);
                        Assert.That(BasisCameraModifierStack.Matches(stack, fresh), Is.True, mode + " " + aim);
                    }
                }
            }
        }

        [Test]
        public void EveryOffsetDirectionCanBeChosen_AndComesBack()
        {
            BasisCameraFollowChoice choice = BasisCameraFollowSliders.Position.Choices.Single(each => each.LabelKey == "camera.bindingMode");
            Assert.That(choice.OptionKeys.Count, Is.EqualTo(Enum.GetValues(typeof(BasisCameraBindingMode)).Length));
            foreach (BasisCameraBindingMode binding in Enum.GetValues(typeof(BasisCameraBindingMode)))
            {
                BasisCameraModifierStack stack = In(BasisCameraFollowMode.Follow);
                choice.Set(stack, (int)binding);
                Assert.That(choice.Get(stack), Is.EqualTo((int)binding));
                Assert.That(stack.follow.bindingMode, Is.EqualTo(binding));
            }
        }
    }
}
