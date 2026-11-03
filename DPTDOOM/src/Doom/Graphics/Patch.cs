//
// Copyright (C) 1993-1996 Id Software, Inc.
// Copyright (C) 2019-2020 Nobuaki Tanaka
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU General Public License for more details.
//



using System;
using System.Collections.Generic;

namespace DPTDOOM
{
    public sealed class Patch
    {
        /// <summary>
        /// A picture larger than this is not a picture, it is a broken header.
        ///
        /// The size in the lump is a signed 16-bit number, so a corrupt value can ask for thirty
        /// thousand columns; refusing it here costs one comparison and keeps a bad lump from
        /// reserving memory it can never use.
        /// </summary>
        private const int MaxWidth = 4096;
        private const int MaxHeight = 4096;

        private string name;
        private int width;
        private int height;
        private int leftOffset;
        private int topOffset;
        private Column[][] columns;

        public Patch(
            string name,
            int width,
            int height,
            int leftOffset,
            int topOffset,
            Column[][] columns)
        {
            this.name = name;
            this.width = width;
            this.height = height;
            this.leftOffset = leftOffset;
            this.topOffset = topOffset;
            this.columns = columns;
        }

        public static Patch FromData(string name, byte[] data)
        {
            if (data == null || data.Length < 8)
            {
                return Broken(name, "shorter than its own header");
            }

            var width = BitConverter.ToInt16(data, 0);
            var height = BitConverter.ToInt16(data, 2);
            var leftOffset = BitConverter.ToInt16(data, 4);
            var topOffset = BitConverter.ToInt16(data, 6);

            // The header is a set of signed shorts in a file that is edited by hand and by tools of
            // every vintage, so a negative or absurd size is a real possibility. `new Column[-3]` is
            // not a picture: it is an exception thrown from inside the loading path, where nothing
            // expects one and the whole WAD is lost instead of one sprite.
            if (width <= 0 || height <= 0 || width > MaxWidth || height > MaxHeight ||
                8 + 4 * width > data.Length)
            {
                return Broken(name, "declares " + width + "x" + height +
                                    " and the lump does not hold that");
            }

            PadData(ref data, width);

            var columns = new Column[width][];
            for (var x = 0; x < width; x++)
            {
                var cs = new List<Column>();
                var p = BitConverter.ToInt32(data, 8 + 4 * x);

                // A column offset outside the lump is a hole, not a reason to abandon the picture:
                // the other columns still draw.
                while (p >= 0 && p + 3 <= data.Length)
                {
                    var topDelta = data[p];
                    if (topDelta == Column.Last)
                    {
                        break;
                    }
                    var length = data[p + 1];
                    var offset = p + 3;

                    if (offset + length > data.Length)
                    {
                        break;
                    }

                    cs.Add(new Column(topDelta, data, offset, length));
                    p += length + 4;
                }
                columns[x] = cs.ToArray();
            }

            return new Patch(
                name,
                width,
                height,
                leftOffset,
                topOffset,
                columns);
        }

        /// <summary>
        /// A patch that draws nothing, plus the report line saying why.
        ///
        /// Returning an empty patch rather than null keeps every caller unchanged: they already
        /// loop over the columns they were given, and a picture with no columns is a picture that
        /// draws nothing. Null would have meant a null check in thirty places and one forgotten.
        /// </summary>
        private static Patch Broken(string name, string reason)
        {
            LoadReport.Add("bad patch", name + " (" + reason + ")",
                "it draws nothing; the rest of the WAD is loaded");

            return new Patch(name, 0, 0, 0, 0, new Column[0][]);
        }

        public static Patch FromWad(Wad wad, string name)
        {
            return FromData(name, wad.ReadLump(name));
        }

        private static void PadData(ref byte[] data, int width)
        {
            var need = 0;
            for (var x = 0; x < width; x++)
            {
                var p = BitConverter.ToInt32(data, 8 + 4 * x);

                // The same walk the column reader does, with the same bound: this pass only works
                // out how far past the last column start it has to pad, and a lump that lies about
                // its offsets must not take the loader with it.
                while (p >= 0 && p + 3 <= data.Length && data[p] != Column.Last)
                {
                    var length = data[p + 1];
                    need = Math.Max(p + 3 + Math.Max((int)length, 128), need);
                    p += length + 4;
                }
            }

            if (data.Length < need)
            {
                Array.Resize(ref data, need);
            }
        }

        public override string ToString()
        {
            return name;
        }

        public string Name => name;
        public int Width => width;
        public int Height => height;
        public int LeftOffset => leftOffset;
        public int TopOffset => topOffset;
        public Column[][] Columns => columns;
    }
}
