using System;
using System.Collections.Generic;
using System.Linq;
using Basis.HandheldCameraSystem;
using NUnit.Framework;
using Cell = Basis.HandheldCameraSystem.CameraDrawerLayout.Cell;
using Kind = Basis.HandheldCameraSystem.CameraDrawerLayout.Kind;

namespace Basis.Tests.Camera
{
    public class BasisCameraDrawerLayoutTests
    {
        /// <summary>Wide buttons in columns, then sliders, then a reset, as the drawers add them.</summary>
        private static Cell[] Drawer(int columns, int rows, int sliders, int shown, bool reset)
        {
            var cells = new List<Cell>();
            int group = 0;
            for (int column = 0; column < columns; column++, group++)
            {
                for (int row = 0; row < rows; row++)
                {
                    cells.Add(new Cell { Kind = Kind.Wide, Group = group, Shown = true });
                }
            }
            for (int i = 0; i < sliders; i++)
            {
                cells.Add(new Cell { Kind = Kind.Slider, Group = group++, Shown = i < shown });
            }
            if (reset)
            {
                cells.Add(new Cell { Kind = Kind.Reset, Group = group, Shown = true, Width = 92f, Height = 92f });
            }
            return cells.ToArray();
        }

        private static Cell[] Small(params (int Group, float Width, float Height)[] parts) =>
            parts.Select(part => new Cell { Kind = part.Height == 600f ? Kind.Slider : Kind.Small, Group = part.Group, Shown = true, Width = part.Width, Height = part.Height }).ToArray();

        private static void NothingOverlapsOrSticksOut(Cell[] cells, float width, float height)
        {
            for (int i = 0; i < cells.Length; i++)
            {
                var a = cells[i];
                if (!a.Shown)
                {
                    continue;
                }
                Assert.IsTrue(a.X - a.Width * 0.5f >= -0.01f && a.X + a.Width * 0.5f <= width + 0.01f && a.Y - a.Height * 0.5f >= -0.01f && a.Y + a.Height * 0.5f <= height + 0.01f, $"{i} {a.Kind} {a.X} {a.Y} in {width} x {height}");
                for (int j = 0; j < i; j++)
                {
                    var b = cells[j];
                    Assert.IsFalse(b.Shown && Math.Abs(a.X - b.X) < (a.Width + b.Width) * 0.5f - 0.01f && Math.Abs(a.Y - b.Y) < (a.Height + b.Height) * 0.5f - 0.01f, $"{j} {b.Kind} and {i} {a.Kind}");
                }
            }
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        public void FollowSlidersStandBelowTheButtons_WhichDoNotMove(int shown)
        {
            var cells = Drawer(2, 4, 10, shown, true);
            var (width, height) = CameraDrawerLayout.Arrange(cells, cells.Length);
            Assert.That(width, Is.EqualTo(476f));
            Assert.That(height, Is.EqualTo(shown == 0 ? 384f : CameraDrawerLayout.Room));
            NothingOverlapsOrSticksOut(cells, width, height);
            var none = Drawer(2, 4, 10, 0, true);
            CameraDrawerLayout.Arrange(none, none.Length);
            Assert.That(cells.Where(cell => cell.Kind != Kind.Slider), Is.EqualTo(none.Where(cell => cell.Kind != Kind.Slider)));
            foreach (Cell cell in cells.Where(cell => cell.Kind == Kind.Slider && cell.Shown))
            {
                Assert.That((cell.Height, cell.Y - cell.Height * 0.5f), Is.EqualTo((524f, 392f)));
            }
            Assert.That((cells[cells.Length - 1].Width, cells[cells.Length - 1].Height, cells[cells.Length - 1].X, cells[cells.Length - 1].Y), Is.EqualTo((92f, 84f, 430f, 342f)));
            Assert.That(cells[3].Width, Is.EqualTo(188f));
            Assert.That(cells[2].Width, Is.EqualTo(236f));
        }

        /// <summary>The fly drawer: six sliders in VR, one fewer at the desk, and the reset.</summary>
        [Test]
        public void SixSliders_StandInOneRow([Values(5, 6)] int shown, [Values] bool upright)
        {
            var cells = Drawer(0, 0, 6, shown, true);
            var (width, height) = CameraDrawerLayout.Arrange(cells, cells.Length, upright);
            Assert.That(width, Is.EqualTo(716f));
            Assert.That(height, Is.LessThanOrEqualTo(CameraDrawerLayout.Room));
            Assert.That(cells.Where(cell => cell.Kind == Kind.Slider && cell.Shown).Select(cell => cell.Y).Distinct().Count(), Is.EqualTo(1));
            NothingOverlapsOrSticksOut(cells, width, height);
        }

        /// <summary>Buttons that come and go fill rows, whatever is hidden between them, and the drawer keeps its width.</summary>
        [Test]
        public void ButtonsInRows_LeaveNoGaps([Values(1, 2, 3, 5, 8)] int buttons, [Values(0, 1, 4)] int sliders, [Values] bool upright)
        {
            var cells = Drawer(3, 6, 6, sliders, true);
            int shown = 0;
            for (int i = 0; i < cells.Length; i++)
            {
                if (cells[i].Kind == Kind.Wide)
                {
                    cells[i].InRows = true;
                    cells[i].Shown = i % 2 == 1 && shown++ < buttons;
                }
            }
            var (width, height) = CameraDrawerLayout.Arrange(cells, cells.Length, upright);
            int columns = upright ? 3 : 2, at = 0;
            Assert.That(width, Is.EqualTo(upright ? 716f : 476f));
            Assert.That(height, Is.LessThanOrEqualTo(CameraDrawerLayout.Room));
            foreach (Cell cell in cells.Where(cell => cell.Kind == Kind.Wide && cell.Shown))
            {
                Assert.That(cell.Y, Is.EqualTo(at++ / columns * 100f + 42f));
            }
            NothingOverlapsOrSticksOut(cells, width, height);
        }

        /// <summary>The button that opens a list stands above it.</summary>
        [Test]
        public void AnOpenList_StartsBelowItsButton([Values] bool upright)
        {
            var cells = Drawer(2, 6, 4, 0, false);
            for (int i = 0; i < cells.Length; i++)
            {
                cells[i].InRows = cells[i].Kind == Kind.Wide;
            }
            cells[1].NewRow = true;
            var (width, height) = CameraDrawerLayout.Arrange(cells, cells.Length, upright);
            Assert.That((cells[0].X, cells[0].Y, cells[1].X, cells[1].Y), Is.EqualTo((118f, 42f, 118f, 142f)));
            NothingOverlapsOrSticksOut(cells, width, height);
        }

        /// <summary>The presets: twelve buttons that fill rows and one below them, without any slider.</summary>
        [Test]
        public void WithoutSliders_ButtonsInRowsStillStandInTwoColumns()
        {
            var cells = Drawer(1, 13, 0, 0, false);
            for (int i = 0; i < cells.Length; i++)
            {
                cells[i].InRows = true;
            }
            cells[12].NewRow = true;
            var (width, height) = CameraDrawerLayout.Arrange(cells, cells.Length);
            Assert.That((width, height), Is.EqualTo((476f, 684f)));
            Assert.That((cells[12].X, cells[12].Y), Is.EqualTo((118f, 642f)));
            NothingOverlapsOrSticksOut(cells, width, height);
        }

        [Test]
        public void SlidersThatDoNotFitBelowStandBeside()
        {
            var cells = Drawer(2, 4, 6, 6, true);
            var (width, height) = CameraDrawerLayout.Arrange(cells, cells.Length);
            Assert.That(width, Is.EqualTo(476f + 2f * 120f));
            NothingOverlapsOrSticksOut(cells, width, height);
            Assert.That(cells.Count(cell => cell.Kind == Kind.Slider && cell.Y > 392f), Is.EqualTo(4));
        }

        [Test]
        public void AShortLastRowTakesTheReset()
        {
            var cells = Drawer(2, 3, 2, 2, true);
            cells[5].Shown = false;
            var (width, height) = CameraDrawerLayout.Arrange(cells, cells.Length);
            Assert.That(cells[2].Width, Is.EqualTo(236f));
            Assert.That(cells[cells.Length - 1].Y, Is.EqualTo(cells[2].Y));
            NothingOverlapsOrSticksOut(cells, width, height);
        }

        [Test]
        public void SlidersAlone_HaveTheResetBelowThem()
        {
            var cells = Drawer(0, 0, 3, 3, true);
            var (width, height) = CameraDrawerLayout.Arrange(cells, cells.Length);
            Assert.That((width, height), Is.EqualTo((356f, 652f)));
            Assert.That((cells[3].Width, cells[3].Height), Is.EqualTo((356f, 44f)));
            NothingOverlapsOrSticksOut(cells, width, height);
        }

        /// <summary>The exposure slider is there before the buttons.</summary>
        [TestCase(4, false, 236f, 916f)]
        [TestCase(4, true, 236f, 916f)]
        [TestCase(5, false, 356f, 600f)]
        [TestCase(5, true, 476f, 600f)]
        public void Exposure_IsBesideOnlyWithTheFlash(int buttons, bool automatic, float wantedWidth, float wantedHeight)
        {
            var cells = new List<Cell> { new Cell { Kind = Kind.Slider, Shown = true } };
            for (int i = 0; i < buttons; i++)
            {
                cells.Add(new Cell { Kind = Kind.Wide, Group = 1, Shown = true });
            }
            cells.Add(new Cell { Kind = Kind.Reset, Group = 1, Shown = true, Width = 92f, Height = 92f });
            cells.Add(new Cell { Kind = Kind.Slider, Group = 2, Shown = automatic });
            var all = cells.ToArray();
            var (width, height) = CameraDrawerLayout.Arrange(all, all.Length);
            Assert.That((width, height), Is.EqualTo((wantedWidth, wantedHeight)));
            NothingOverlapsOrSticksOut(all, width, height);
        }

        [Test]
        public void ZoomAndFocus_KeepTheirWholeTracks()
        {
            var zoom = Small((0, 116f, 600f), (1, 92f, 92f), (1, 92f, 92f), (1, 92f, 92f));
            var (width, height) = CameraDrawerLayout.Arrange(zoom, zoom.Length);
            Assert.That((width, height, zoom[0].Height), Is.EqualTo((116f, 916f, 600f)));
            NothingOverlapsOrSticksOut(zoom, width, height);

            var focus = Small((0, 116f, 112f), (1, 92f, 92f), (1, 92f, 92f), (2, 116f, 600f), (3, 116f, 600f));
            (width, height) = CameraDrawerLayout.Arrange(focus, focus.Length);
            Assert.That((width, height, focus[3].Height), Is.EqualTo((236f, 828f, 600f)));
            Assert.That(focus[2].Y, Is.EqualTo(focus[1].Y));
            NothingOverlapsOrSticksOut(focus, width, height);
            float before = focus[1].X;
            focus[3].Shown = focus[4].Shown = false;
            Assert.That(CameraDrawerLayout.Arrange(focus, focus.Length), Is.EqualTo((236f, 220f)));
            Assert.That(focus[1].X, Is.EqualTo(before));
        }

        [Test]
        public void WithoutSliders_ButtonsKeepTheirColumns()
        {
            var cells = Small((0, 92f, 92f), (0, 92f, 92f), (0, 92f, 92f), (0, 92f, 92f), (1, 92f, 92f));
            Assert.That(CameraDrawerLayout.Arrange(cells, cells.Length), Is.EqualTo((188f, 416f)));
            cells = Drawer(2, 6, 0, 0, false);
            Assert.That(CameraDrawerLayout.Arrange(cells, cells.Length), Is.EqualTo((476f, 584f)));
            NothingOverlapsOrSticksOut(cells, 476f, 584f);
        }

        /// <summary>Held on its side: no wider than the viewer has room for, the sliders below the buttons, and back again as it was.</summary>
        [TestCase(2, 4, 10, 4, true, 716f, 748f)]
        [TestCase(2, 4, 10, 0, true, 716f, 284f)]
        [TestCase(3, 3, 0, 0, false, 716f, 284f)]
        [TestCase(2, 6, 0, 0, false, 716f, 384f)]
        [TestCase(1, 4, 2, 2, false, 476f, 648f)]
        [TestCase(0, 0, 3, 3, true, 356f, 508f)]
        [TestCase(0, 0, 9, 9, false, 836f, 920f)]
        public void HeldOnItsSide_TheDrawerIsWideAndLow(int columns, int rows, int sliders, int shown, bool reset, float width, float height)
        {
            var cells = Drawer(columns, rows, sliders, shown, reset);
            var flat = CameraDrawerLayout.Arrange(cells, cells.Length);
            var before = (Cell[])cells.Clone();
            Assert.That(CameraDrawerLayout.Arrange(cells, cells.Length, true), Is.EqualTo((width, height)));
            Assert.That(width, Is.LessThanOrEqualTo(CameraDrawerLayout.Room));
            NothingOverlapsOrSticksOut(cells, width, height);
            float buttons = cells.Where(cell => cell.Shown && cell.Kind == Kind.Wide).Select(cell => cell.Y + cell.Height * 0.5f).DefaultIfEmpty().Max();
            Assert.IsTrue(cells.Where(cell => cell.Shown && cell.Kind == Kind.Slider).All(cell => cell.Y - cell.Height * 0.5f >= buttons));
            Assert.That(CameraDrawerLayout.Arrange(cells, cells.Length), Is.EqualTo(flat));
            CollectionAssert.AreEqual(before.Where(cell => cell.Shown), cells.Where(cell => cell.Shown));
        }

        [Test]
        public void HeldOnItsSide_SmallButtonsShareARow()
        {
            var focus = Small((0, 116f, 112f), (1, 92f, 92f), (1, 92f, 92f), (2, 116f, 600f), (3, 116f, 600f));
            var (width, height) = CameraDrawerLayout.Arrange(focus, focus.Length, true);
            Assert.That((width, height), Is.EqualTo((332f, 576f)));
            Assert.That((focus[1].Y, focus[2].Y), Is.EqualTo((focus[0].Y, focus[0].Y)));
            NothingOverlapsOrSticksOut(focus, width, height);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AChoiceWithEveryOptionShown_KeepsItsRowsUnderItsCaption(bool upright)
        {
            var cells = new List<Cell>();
            foreach (int columns in new[] { 4, 4, 3, 4 })
            {
                cells.Add(new Cell { Kind = Kind.Caption, Shown = true, Width = 150f, Height = CameraDrawerLayout.CaptionHeight });
                for (int i = 0; i < (columns == 3 ? 6 : 4); i++)
                {
                    cells.Add(new Cell { Kind = Kind.Option, Columns = columns, Shown = true });
                }
            }
            var all = cells.ToArray();
            var (width, height) = CameraDrawerLayout.Arrange(all, all.Length, upright);
            NothingOverlapsOrSticksOut(all, width, height);
            Assert.That(width, Is.EqualTo(CameraDrawerLayout.TableWidth + 2f * CameraDrawerLayout.TableMargin));
            Assert.That(height, Is.LessThanOrEqualTo(CameraDrawerLayout.Room));
            Assert.That(all[14].Y > all[13].Y && all[14].X == all[11].X, Is.True, "six in rows of three");
            all[^2].Shown = false; // a format this computer cannot write leaves no hole
            float last = all[^2].X;
            CameraDrawerLayout.Arrange(all, all.Length, upright);
            Assert.That(all[^1].X, Is.EqualTo(last));
        }
    }
}
