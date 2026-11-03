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
    public sealed class DummySpriteLookup : ISpriteLookup
    {
        private SpriteDef[] spriteDefs;

        /// <summary>What an index outside the table draws: nothing.</summary>
        private static readonly SpriteDef Missing = new SpriteDef(new SpriteFrame[0]);

        public DummySpriteLookup(Wad wad)
        {
            // Same rule as the real lookup: the table has to know the WAD's names before
            // anything is sized from it, and a lookup built on its own - a unit test does
            // this - should still see them.
            SpriteTable.RegisterWad(wad);

            var temp = new Dictionary<string, List<SpriteInfo>>();
            for (var i = 0; i < SpriteTable.Count; i++)
            {
                temp.Add(SpriteTable.NameOf(i), new List<SpriteInfo>());
            }

            var cache = new Dictionary<int, Patch>();

            foreach (var lump in SpriteTable.EnumerateSprites(wad))
            {
                var name = wad.LumpInfos[lump].Name.Substring(0, 4);

                if (!temp.ContainsKey(name))
                {
                    continue;
                }

                var list = temp[name];

                {
                    var frame = wad.LumpInfos[lump].Name[4] - 'A';
                    var rotation = wad.LumpInfos[lump].Name[5] - '0';

                    while (list.Count < frame + 1)
                    {
                        list.Add(new SpriteInfo());
                    }

                    if (rotation == 0)
                    {
                        for (var i = 0; i < 8; i++)
                        {
                            if (list[frame].Patches[i] == null)
                            {
                                list[frame].Patches[i] = DummyData.GetPatch();
                                list[frame].Flip[i] = false;
                            }
                        }
                    }
                    else
                    {
                        if (list[frame].Patches[rotation - 1] == null)
                        {
                            list[frame].Patches[rotation - 1] = DummyData.GetPatch();
                            list[frame].Flip[rotation - 1] = false;
                        }
                    }
                }

                if (wad.LumpInfos[lump].Name.Length == 8)
                {
                    var frame = wad.LumpInfos[lump].Name[6] - 'A';
                    var rotation = wad.LumpInfos[lump].Name[7] - '0';

                    while (list.Count < frame + 1)
                    {
                        list.Add(new SpriteInfo());
                    }

                    if (rotation == 0)
                    {
                        for (var i = 0; i < 8; i++)
                        {
                            if (list[frame].Patches[i] == null)
                            {
                                list[frame].Patches[i] = DummyData.GetPatch();
                                list[frame].Flip[i] = true;
                            }
                        }
                    }
                    else
                    {
                        if (list[frame].Patches[rotation - 1] == null)
                        {
                            list[frame].Patches[rotation - 1] = DummyData.GetPatch();
                            list[frame].Flip[rotation - 1] = true;
                        }
                    }
                }
            }

            spriteDefs = new SpriteDef[SpriteTable.Count];
            for (var i = 0; i < spriteDefs.Length; i++)
            {
                var list = temp[SpriteTable.NameOf(i)];

                var frames = new SpriteFrame[list.Count];
                for (var j = 0; j < frames.Length; j++)
                {
                    list[j].CheckCompletion();

                    var frame = new SpriteFrame(list[j].HasRotation(), list[j].Patches, list[j].Flip);
                    frames[j] = frame;
                }

                spriteDefs[i] = new SpriteDef(frames);
            }
        }

        public SpriteDef this[Sprite sprite]
        {
            get
            {
                var index = (int)sprite;

                if (index < 0 || index >= spriteDefs.Length)
                {
                    return Missing;
                }

                return spriteDefs[index];
            }
        }



        private class SpriteInfo
        {
            public Patch[] Patches;
            public bool[] Flip;

            public SpriteInfo()
            {
                Patches = new Patch[8];
                Flip = new bool[8];
            }

            public void CheckCompletion()
            {
                for (var i = 0; i < Patches.Length; i++)
                {
                    if (Patches[i] == null)
                    {
                        throw new Exception("Missing sprite!");
                    }
                }
            }

            public bool HasRotation()
            {
                for (var i = 1; i < Patches.Length; i++)
                {
                    if (Patches[i] != Patches[0])
                    {
                        return true;
                    }
                }

                return false;
            }
        }
    }
}
