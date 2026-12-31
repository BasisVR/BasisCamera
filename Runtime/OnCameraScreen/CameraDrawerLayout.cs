using System;

namespace Basis.HandheldCameraSystem
{
    /// <summary>
    /// Where the controls of a drawer go. The buttons stand at the top left and the sliders below them, spread over the width of the buttons, so that
    /// the drawer covers the edge of the picture and not its middle. Sliders that do not fit there stand to the right. Places are measured from the
    /// top left corner inside the drawer, y down, to the middle of the control. They are the viewer's: on a camera held on its side the whole drawer is
    /// turned, and gets an arrangement of its own.
    /// </summary>
    public static class CameraDrawerLayout
    {
        public enum Kind { Slider, Small, Wide, Reset, Other, Caption, Option }

        public struct Cell
        {
            public Kind Kind;
            /// <summary>Cells with the same number belong together, and the numbers go up from left to right.</summary>
            public int Group;
            public bool Shown;
            /// <summary>For a slider with two numbers side by side: it takes the room of two sliders.</summary>
            public bool Double;
            /// <summary>For wide buttons that come and go: they fill rows from the left instead of standing in the column of their group.</summary>
            public bool InRows;
            /// <summary>With <see cref="InRows"/>: it starts a row.</summary>
            public bool NewRow;
            /// <summary>For wide buttons that stand in rows of two to the right of everything else, where they push nothing down.</summary>
            public bool Beside;
            /// <summary>For an option: how many stand in a full row of its choice.</summary>
            public int Columns;
            internal bool Held;
            public float Width, Height;
            public float X, Y;
        }

        public const float Spacing = 4f, RowGap = 16f, BlockGap = 8f, Padding = 6f;
        public const float FieldWidth = 116f, FieldHeight = 600f, LeastFieldHeight = 456f;
        public const float WideWidth = 236f, WideHeight = 84f, ResetSide = 92f, StripHeight = 44f, BesideGap = 16f;
        /// <summary>A drawer of choices whose options all show: a caption above each, and rows as wide as the drawer.</summary>
        public const float TableWidth = 720f, OptionHeight = 62f, OptionGap = 8f, CaptionHeight = 30f, CaptionGap = 4f, TableMargin = 14f;
        private const int UprightColumns = 3, RowColumns = 2;
        /// <summary>What a drawer can hold before it reaches the buttons at the bottom of the screen.</summary>
        public const float Room = 916f;

        /// <summary>Fills in where each cell goes, and how large the sliders, the reset and the buttons beside it are.</summary>
        /// <param name="upright">The camera is held on its side.</param>
        public static (float Width, float Height) Arrange(Cell[] cells, int count, bool upright = false)
        {
            for (int i = 0; i < count; i++)
            {
                if (cells[i].Kind == Kind.Option)
                {
                    return ArrangeTable(cells, count);
                }
            }
            if (upright)
            {
                return ArrangeUpright(cells, count);
            }
            bool beside = false;
            for (int i = 0; i < count; i++)
            {
                ref var cell = ref cells[i];
                cell.Held = cell.Beside && cell.Shown;
                cell.Shown &= !cell.Beside;
                beside |= cell.Held;
            }
            var (width, height) = ArrangeLevel(cells, count);
            if (!beside)
            {
                return (width, height);
            }
            int next = 0;
            for (int i = 0; i < count; i++)
            {
                ref var cell = ref cells[i];
                if (cell.Held)
                {
                    (cell.Shown, cell.Width, cell.Height) = (true, WideWidth, WideHeight);
                    cell.X = width + BesideGap + next % RowColumns * (WideWidth + Spacing) + WideWidth * 0.5f;
                    cell.Y = next / RowColumns * (WideHeight + RowGap) + WideHeight * 0.5f;
                    next++;
                }
            }
            return (width + BesideGap + RowColumns * (WideWidth + Spacing) - Spacing, Math.Max(height, (next + RowColumns - 1) / RowColumns * (WideHeight + RowGap) - RowGap));
        }

        /// <summary>Captions and their options from top to bottom. Options that are missing leave no hole, and a row that is not full keeps the width of the others.</summary>
        private static (float Width, float Height) ArrangeTable(Cell[] cells, int count)
        {
            float top = TableMargin;
            int inRow = 0, columns = 1;
            for (int i = 0; i < count; i++)
            {
                ref var cell = ref cells[i];
                if (!cell.Shown)
                {
                    continue;
                }
                if (cell.Kind == Kind.Caption)
                {
                    top += inRow > 0 ? OptionHeight + OptionGap : 0f;
                    inRow = 0;
                    (cell.Width, cell.Height) = (Math.Min(cell.Width, TableWidth), CaptionHeight);
                    (cell.X, cell.Y) = (TableMargin + cell.Width * 0.5f + CaptionGap, top + CaptionHeight * 0.5f);
                    top += CaptionHeight + CaptionGap;
                }
                else if (cell.Kind == Kind.Option)
                {
                    if (inRow > 0 && (inRow == columns || cell.Columns != columns))
                    {
                        top += OptionHeight + OptionGap;
                        inRow = 0;
                    }
                    columns = cell.Columns;
                    (cell.Width, cell.Height) = ((TableWidth - (columns - 1) * OptionGap) / columns, OptionHeight);
                    (cell.X, cell.Y) = (TableMargin + inRow * (cell.Width + OptionGap) + cell.Width * 0.5f, top + OptionHeight * 0.5f);
                    inRow++;
                }
            }
            return (TableWidth + 2f * TableMargin, top + (inRow > 0 ? OptionHeight : 0f) + TableMargin);
        }

        private static (float Width, float Height) ArrangeLevel(Cell[] cells, int count)
        {
            int sliders = 0, everySlider = 0, reset = -1;
            bool wide = false, rows = false;
            for (int i = 0; i < count; i++)
            {
                ref var cell = ref cells[i];
                rows |= cell.InRows;
                if (cell.Kind == Kind.Slider)
                {
                    everySlider += cell.Double ? 2 : 1;
                    sliders += cell.Shown ? 1 : 0;
                }
                else if (cell.Shown)
                {
                    reset = cell.Kind == Kind.Reset ? i : reset;
                    wide |= cell.Kind == Kind.Wide;
                }
            }

            if (everySlider == 0 && !rows)
            {
                return PlaceBeside(cells, count);
            }

            // The buttons, and the reset when there is room for it beside them.
            float width = 0f, top = 0f;
            int columns = 0, lastRow = 0;
            if (wide)
            {
                PlaceWide(cells, count, ref width, ref top, ref columns, ref lastRow);
            }
            else
            {
                // The buttons keep their rows while sliders come and go, so every slider counts here.
                width = everySlider * (FieldWidth + Spacing) - Spacing;
            }
            bool besideButtons = reset >= 0 && columns > 1;
            if (besideButtons)
            {
                PlaceInLastRow(cells, count, reset, lastRow, width, columns);
            }
            PlaceSmall(cells, count, ref width, ref top);

            bool strip = reset >= 0 && !besideButtons;
            float over = top > 0f ? top + BlockGap : 0f, field = Math.Min(FieldHeight, Room - over - (strip ? StripHeight + BlockGap : 0f));
            if (sliders > 0 && field < LeastFieldHeight)
            {
                return PlaceBeside(cells, count);
            }

            int fits = Math.Max(1, (int)((width + Spacing) / (FieldWidth + Spacing))), below = Math.Min(sliders, fits), slider = 0;
            float height = sliders > 0 ? over + field : top, across = width;
            for (int i = 0; i < count; i++)
            {
                ref var cell = ref cells[i];
                if (!cell.Shown)
                {
                    continue;
                }
                if (cell.Kind == Kind.Slider)
                {
                    cell.Width = FieldWidth;
                    if (slider < below)
                    {
                        cell.Width = FieldIn(width / below);
                        cell.Height = field;
                        cell.X = width * (slider + 0.5f) / below;
                        cell.Y = over + field * 0.5f;
                    }
                    else
                    {
                        cell.Height = FieldHeight;
                        cell.X = across + Spacing + FieldWidth * 0.5f;
                        cell.Y = FieldHeight * 0.5f;
                        across += Spacing + FieldWidth;
                        height = Math.Max(height, FieldHeight);
                    }
                    slider++;
                }
                else if (cell.Kind == Kind.Other)
                {
                    cell.X = across + Spacing + cell.Width * 0.5f;
                    cell.Y = cell.Height * 0.5f;
                    across += Spacing + cell.Width;
                    height = Math.Max(height, cell.Height);
                }
            }
            if (strip)
            {
                float from = height + BlockGap;
                ref var cell = ref cells[reset];
                cell.Width = width;
                cell.Height = StripHeight;
                cell.X = cell.Width * 0.5f;
                cell.Y = from + StripHeight * 0.5f;
                height = from + StripHeight;
            }
            return (across, height);
        }

        /// <summary>
        /// For a camera held on its side: a drawer as wide as the viewer has room for and as low as it can be, since its height is what reaches into the
        /// picture. The buttons stand in up to three columns and the sliders always below them.
        /// </summary>
        private static (float Width, float Height) ArrangeUpright(Cell[] cells, int count)
        {
            int wide = 0, small = 0, sliders = 0, everySlider = 0, reset = -1;
            for (int i = 0; i < count; i++)
            {
                ref var cell = ref cells[i];
                everySlider += cell.Kind != Kind.Slider ? 0 : cell.Double ? 2 : 1;
                if (cell.Shown)
                {
                    wide += cell.Kind == Kind.Wide ? 1 : 0;
                    small += cell.Kind == Kind.Small ? 1 : 0;
                    sliders += cell.Kind == Kind.Slider ? 1 : 0;
                    reset = cell.Kind == Kind.Reset ? i : reset;
                }
            }

            float width = 0f, top = 0f;
            if (wide > 0)
            {
                int rows = PlaceRows(cells, count, UprightColumns), columns = UprightColumns, next = 0;
                bool inRows = rows > 0;
                if (!inRows)
                {
                    rows = (wide + UprightColumns - 1) / UprightColumns;
                    columns = (wide + rows - 1) / rows;
                }
                for (int i = 0; !inRows && i < count; i++)
                {
                    ref var cell = ref cells[i];
                    if (cell.Kind == Kind.Wide && cell.Shown)
                    {
                        (cell.Width, cell.Height) = (WideWidth, WideHeight);
                        cell.X = next / rows * (WideWidth + Spacing) + WideWidth * 0.5f;
                        cell.Y = next % rows * (WideHeight + RowGap) + WideHeight * 0.5f;
                        next++;
                    }
                }
                width = columns * (WideWidth + Spacing) - Spacing;
                top = rows * (WideHeight + RowGap) - RowGap;
                if (reset >= 0)
                {
                    PlaceInLastRow(cells, count, reset, rows - 1, width, columns);
                }
            }
            // The drawer keeps its width while sliders come and go.
            int inRow = Math.Max(1, Math.Min(wide > 0 ? sliders : everySlider, (int)((Room + Spacing) / (FieldWidth + Spacing))));
            width = everySlider > 0 ? Math.Max(width, inRow * (FieldWidth + Spacing) - Spacing) : width;
            if (small > 0)
            {
                float row = -RowGap;
                for (int i = 0; i < count; i++)
                {
                    row += cells[i].Kind == Kind.Small && cells[i].Shown ? cells[i].Width + RowGap : 0f;
                }
                width = Math.Max(width, Math.Min(row, Room));
                PlaceSmall(cells, count, ref width, ref top, true);
            }
            for (int i = 0, slider = 0; i < count; i++)
            {
                ref var cell = ref cells[i];
                if (cell.Kind == Kind.Slider && cell.Shown)
                {
                    int column = slider % inRow, inThisRow = Math.Min(inRow, sliders - slider + column);
                    float from = top + (top > 0f ? BlockGap : 0f);
                    (cell.Width, cell.Height) = (FieldIn(width / inThisRow), LeastFieldHeight);
                    cell.X = width * (column + 0.5f) / inThisRow;
                    cell.Y = from + LeastFieldHeight * 0.5f;
                    slider++;
                    top = slider == sliders || slider % inRow == 0 ? from + LeastFieldHeight : top;
                }
            }
            for (int i = 0; i < count; i++)
            {
                width = cells[i].Kind == Kind.Other && cells[i].Shown ? Math.Max(width, cells[i].Width) : width;
            }
            for (int i = 0; i < count; i++)
            {
                ref var cell = ref cells[i];
                if (cell.Kind == Kind.Other && cell.Shown)
                {
                    float from = top + (top > 0f ? BlockGap : 0f);
                    (cell.X, cell.Y) = (width * 0.5f, from + cell.Height * 0.5f);
                    top = from + cell.Height;
                }
            }
            if (reset >= 0 && wide == 0)
            {
                float from = top + (top > 0f ? BlockGap : 0f);
                width = Math.Max(width, ResetSide);
                ref var cell = ref cells[reset];
                (cell.Width, cell.Height, cell.X, cell.Y) = (width, StripHeight, width * 0.5f, from + StripHeight * 0.5f);
                top = from + StripHeight;
            }
            return (width, top);
        }

        /// <summary>The wide buttons that fill rows.</summary>
        /// <returns>How many rows they take, 0 when there are none.</returns>
        private static int PlaceRows(Cell[] cells, int count, int columns)
        {
            int next = 0;
            for (int i = 0; i < count; i++)
            {
                ref var cell = ref cells[i];
                if (cell.Kind != Kind.Wide || !cell.Shown || !cell.InRows)
                {
                    continue;
                }
                if (cell.NewRow)
                {
                    next = (next + columns - 1) / columns * columns;
                }
                (cell.Width, cell.Height) = (WideWidth, WideHeight);
                cell.X = next % columns * (WideWidth + Spacing) + WideWidth * 0.5f;
                cell.Y = next / columns * (WideHeight + RowGap) + WideHeight * 0.5f;
                next++;
            }
            return (next + columns - 1) / columns;
        }

        /// <summary>A slider with room beside it gives that to its name.</summary>
        private static float FieldIn(float room) => Math.Min(Math.Max(room - Spacing, FieldWidth), 2f * FieldWidth);

        private static void PlaceWide(Cell[] cells, int count, ref float width, ref float top, ref int columns, ref int lastRow)
        {
            int group = -1, row = 0;
            float left = 0f, down = 0f;
            int rows = PlaceRows(cells, count, RowColumns);
            if (rows > 0)
            {
                (columns, lastRow) = (RowColumns, rows - 1);
                (width, top) = (RowColumns * (WideWidth + Spacing) - Spacing, rows * (WideHeight + RowGap) - RowGap);
                return;
            }
            for (int i = 0; i < count; i++)
            {
                ref var cell = ref cells[i];
                if (cell.Kind != Kind.Wide || !cell.Shown)
                {
                    continue;
                }
                if (cell.Group != group)
                {
                    left = columns > 0 ? width + Spacing : 0f;
                    (group, row, down) = (cell.Group, 0, 0f);
                    columns++;
                }
                (cell.Width, cell.Height) = (WideWidth, WideHeight);
                cell.X = left + cell.Width * 0.5f;
                cell.Y = down + cell.Height * 0.5f;
                width = Math.Max(width, left + cell.Width);
                top = Math.Max(top, down + cell.Height);
                lastRow = Math.Max(lastRow, row);
                down += cell.Height + RowGap;
                row++;
            }
        }

        /// <summary>The buttons of the last row give up a little width each, and the reset stands at its end.</summary>
        private static void PlaceInLastRow(Cell[] cells, int count, int reset, int lastRow, float width, int columns)
        {
            float middle = lastRow * (WideHeight + RowGap) + WideHeight * 0.5f, each = (width - ResetSide - columns * Spacing) / columns, left = 0f;
            int inRow = 0;
            for (int i = 0; i < count; i++)
            {
                ref var cell = ref cells[i];
                if (cell.Kind == Kind.Wide && cell.Shown && cell.Y == middle)
                {
                    inRow++;
                }
            }
            bool full = inRow == columns;
            for (int i = 0; full && i < count; i++)
            {
                ref var cell = ref cells[i];
                if (cell.Kind == Kind.Wide && cell.Shown && cell.Y == middle)
                {
                    cell.Width = each;
                    cell.X = left + each * 0.5f;
                    left += each + Spacing;
                }
            }
            ref var button = ref cells[reset];
            (button.Width, button.Height, button.X, button.Y) = (ResetSide, WideHeight, width - ResetSide * 0.5f, middle);
        }

        /// <summary>Square buttons and switches, in rows as wide as what is there already.</summary>
        /// <param name="mixed">Lists may share a row.</param>
        private static void PlaceSmall(Cell[] cells, int count, ref float width, ref float top, bool mixed = false)
        {
            for (int i = 0; i < count; i++)
            {
                if (cells[i].Kind == Kind.Small && cells[i].Shown)
                {
                    width = Math.Max(width, cells[i].Width);
                }
            }
            for (int first = 0; first < count;)
            {
                if (cells[first].Kind != Kind.Small || !cells[first].Shown)
                {
                    first++;
                    continue;
                }
                int end = first;
                float row = 0f, tall = 0f;
                for (int i = first; i < count; i++)
                {
                    ref var cell = ref cells[i];
                    if (cell.Kind != Kind.Small || !cell.Shown)
                    {
                        continue;
                    }
                    float wider = row > 0f ? row + RowGap + cell.Width : cell.Width;
                    if ((!mixed && cell.Group != cells[first].Group) || wider > width)
                    {
                        break;
                    }
                    (row, tall, end) = (wider, Math.Max(tall, cell.Height), i + 1);
                }
                float from = top > 0f ? top + RowGap : 0f, left = (width - row) * 0.5f;
                for (int i = first; i < end; i++)
                {
                    ref var cell = ref cells[i];
                    if (cell.Kind == Kind.Small && cell.Shown)
                    {
                        cell.X = left + cell.Width * 0.5f;
                        cell.Y = from + tall * 0.5f;
                        left += cell.Width + RowGap;
                    }
                }
                top = from + tall;
                first = end;
            }
        }

        /// <summary>Everything from left to right in the order it was added: a drawer without sliders, and buttons that leave no height for them.</summary>
        private static (float Width, float Height) PlaceBeside(Cell[] cells, int count)
        {
            float height = 0f, across = 0f;
            for (int i = 0; i < count; i++)
            {
                ref var cell = ref cells[i];
                bool listed = i > 0 && cells[i - 1].Group == cell.Group && cells[i - 1].Width == WideWidth;
                (cell.Width, cell.Height) = cell.Kind switch
                {
                    Kind.Slider => (cell.Double ? 2f * FieldWidth : FieldWidth, FieldHeight),
                    Kind.Wide => (WideWidth, WideHeight),
                    Kind.Reset => listed ? (WideWidth, WideHeight) : (ResetSide, ResetSide),
                    _ => (cell.Width, cell.Height),
                };
            }
            for (int i = 0; i < count; i++)
            {
                height = Math.Max(height, GroupSize(cells, count, i).Height);
            }
            for (int first = 0; first < count;)
            {
                var (wide, tall) = GroupSize(cells, count, first);
                float down = cells[first].Kind == Kind.Wide ? 0f : (height - tall) * 0.5f;
                across += across > 0f && wide > 0f ? Spacing : 0f;
                int i = first;
                for (; i < count && cells[i].Group == cells[first].Group; i++)
                {
                    ref var cell = ref cells[i];
                    if (cell.Shown)
                    {
                        cell.X = across + wide * 0.5f;
                        cell.Y = down + cell.Height * 0.5f;
                        down += cell.Height + RowGap;
                    }
                }
                across += wide;
                first = i;
            }
            return (across, height);
        }

        private static (float Width, float Height) GroupSize(Cell[] cells, int count, int first)
        {
            float width = 0f, height = 0f;
            for (int i = first; i < count && cells[i].Group == cells[first].Group; i++)
            {
                if (cells[i].Shown)
                {
                    width = Math.Max(width, cells[i].Width);
                    height += (height > 0f ? RowGap : 0f) + cells[i].Height;
                }
            }
            return (width, height);
        }
    }
}
