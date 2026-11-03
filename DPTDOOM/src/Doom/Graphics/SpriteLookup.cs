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
using System.Runtime.ExceptionServices;

namespace DPTDOOM
{
    public sealed class SpriteLookup : ISpriteLookup
    {
        private SpriteDef[] spriteDefs;

        /// <summary>What an index outside the table draws: nothing.</summary>
        private static readonly SpriteDef Missing = new SpriteDef(new SpriteFrame[0]);

        public SpriteLookup(Wad wad)
        {
            try
            {
                ConsoleUi.Begin("sprites");

                // Names first, pictures second. The table is normally filled by the load, before
                // the scripts phase converts any DECORATE; registering here as well means a lookup
                // built on its own still knows the WAD's own names.
                SpriteTable.RegisterWad(wad);

                var temp = new Dictionary<string, List<SpriteInfo>>();
                for (var i = 0; i < SpriteTable.Count; i++)
                {
                    temp.TryAdd(SpriteTable.NameOf(i), new List<SpriteInfo>());
                }

                var cache = new Dictionary<int, Patch>();

                foreach (var lump in SpriteTable.EnumerateSprites(wad))
                {
                    var name = wad.LumpInfos[lump].Name.Substring(0, 4);

                    if (!temp.ContainsKey(name))
                    {
                        continue;
                    }

                    var index = lump;

                    RegisterSprite(
                        temp, wad.LumpInfos[lump].Name,
                        () => CachedRead(index, wad, cache),
                        false);
                }

                // Sprites from a PK3 come last, so they replace the IWAD's. That
                // is the point of loading a mod.
                var replaced = AddPk3Sprites(wad, temp);

                spriteDefs = new SpriteDef[SpriteTable.Count];
                for (var i = 0; i < spriteDefs.Length; i++)
                {
                    var list = temp[SpriteTable.NameOf(i)];

                    var frames = new SpriteFrame[list.Count];
                    for (var j = 0; j < frames.Length; j++)
                    {
                        // A PWAD often draws the front view of a new monster and forgets
                        // the rest. Throwing here meant the whole game refused to start
                        // over one incomplete sprite; vanilla draws nothing for the
                        // missing rotations, which makes the monster vanish when it
                        // turns. The front view from every angle is the least wrong of
                        // the three, so the gaps are filled and reported.
                        var missing = list[j].MissingRotations();

                        if (missing.Count > 0)
                        {
                            if (!list[j].FillMissingRotations())
                            {
                                // Nothing at all to copy from: the frame has no patches
                                // and drawing it would mean indexing an empty array.
                                // Reported rather than thrown, and the frame is left
                                // out by giving it the previous frame's view.
                                LoadReport.Add(
                                    "empty sprite frame",
                                    SpriteTable.NameOf(i) + " frame " + j,
                                    "uses the previous frame");

                                if (j == 0)
                                {
                                    throw new Exception(
                                        "Sprite " + SpriteTable.NameOf(i) +
                                        " has no frames at all.");
                                }

                                frames[j] = frames[j - 1];
                                continue;
                            }

                            LoadReport.Add(
                                "incomplete sprite rotation",
                                SpriteTable.NameOf(i) + " frame " + j +
                                " (" + missing.Count + " of 8)",
                                "the front view is used for the missing angles");
                        }

                        var frame = new SpriteFrame(list[j].HasRotation(), list[j].Patches, list[j].Flip);
                        frames[j] = frame;
                    }

                    spriteDefs[i] = new SpriteDef(frames);
                }

                ConsoleUi.Ok(cache.Count + " sprites" +
                             (replaced > 0 ? ", " + replaced + " from PK3" : ""));
            }
            catch (Exception e)
            {
                ConsoleUi.Failed("see below");
                ExceptionDispatchInfo.Throw(e);
            }
        }

        /// <summary>
        /// Registers one sprite lump under its name.
        ///
        /// A lump name is four letters of sprite, a frame letter and a rotation
        /// digit, optionally followed by a second frame and rotation for the
        /// mirrored variant. Rotation 0 means "every rotation".
        ///
        /// Extracted from the loading loop so that a PNG from a PK3 goes through
        /// exactly the same rules as a lump from a WAD. Duplicating those rules
        /// would have been a reliable way to make the two behave differently.
        /// </summary>
        private static void RegisterSprite(
            Dictionary<string, List<SpriteInfo>> temp,
            string lumpName,
            Func<Patch> read,
            bool replaceExisting)
        {
            if (lumpName.Length < 6)
            {
                return;
            }

            var list = temp[lumpName.Substring(0, 4)];

            RegisterFrame(list, lumpName[4], lumpName[5], false, read, replaceExisting);

            if (lumpName.Length == 8)
            {
                // The second pair is the mirrored rotation, which Doom draws by
                // flipping the picture horizontally.
                RegisterFrame(list, lumpName[6], lumpName[7], true, read, replaceExisting);
            }
        }

        private static void RegisterFrame(
            List<SpriteInfo> list, char frameChar, char rotationChar, bool flip,
            Func<Patch> read, bool replaceExisting)
        {
            var frame = frameChar - 'A';
            var rotation = rotationChar - '0';

            if (frame < 0 || frame > 28 || rotation < 0 || rotation > 8)
            {
                return;
            }

            while (list.Count < frame + 1)
            {
                list.Add(new SpriteInfo());
            }

            if (rotation == 0)
            {
                for (var i = 0; i < 8; i++)
                {
                    if (replaceExisting || list[frame].Patches[i] == null)
                    {
                        list[frame].Patches[i] = read();
                        list[frame].Flip[i] = flip;
                    }
                }
            }
            else if (replaceExisting || list[frame].Patches[rotation - 1] == null)
            {
                list[frame].Patches[rotation - 1] = read();
                list[frame].Flip[rotation - 1] = flip;
            }
        }

        /// <summary>
        /// Loads sprite pictures from a PK3.
        ///
        /// PK3 sprites are PNG files under <c>sprites/</c>, named either
        /// <c>POSSA1.png</c> or <c>POSS A1.png</c>. They are decoded and converted
        /// to patches with the anchor in the middle of the bottom edge, which is
        /// how a sprite standing on the floor has to be positioned.
        /// </summary>
        private static int AddPk3Sprites(Wad wad, Dictionary<string, List<SpriteInfo>> temp)
        {
            if (wad.Graphics == null || wad.Graphics.Count == 0)
            {
                return 0;
            }

            var playpal = wad.ReadLump("PLAYPAL");
            var replaced = 0;

            foreach (var graphic in wad.Graphics)
            {
                var name = Pk3Graphics.ParseSpriteName(graphic.Path);

                if (name == null || !temp.ContainsKey(name.Substring(0, 4)))
                {
                    continue;
                }

                var source = graphic;
                Patch decoded = null;
                var failed = false;

                Func<Patch> read = () =>
                {
                    if (decoded != null || failed)
                    {
                        return decoded;
                    }

                    try
                    {
                        var image = PngImage.Decode(source.Data);
                        decoded = Pk3Graphics.ToPatch(image, playpal, name, true);
                    }
                    catch (Exception e)
                    {
                        // A broken PNG must not stop the game: the IWAD sprite
                        // stays in place.
                        ConsoleUi.Detail("skipping " + source.Path + ": " + e.Message);
                        failed = true;
                    }

                    return decoded;
                };

                RegisterSprite(temp, name, read, true);

                if (decoded != null)
                {
                    replaced++;
                }
            }

            return replaced;
        }

        private static Patch CachedRead(int lump, Wad wad, Dictionary<int, Patch> cache)
        {
            if (!cache.ContainsKey(lump))
            {
                var name = wad.LumpInfos[lump].Name;
                cache.Add(lump, Patch.FromData(name, wad.ReadLump(lump)));
            }

            return cache[lump];
        }

        public SpriteDef this[Sprite sprite]
        {
            get
            {
                var index = (int)sprite;

                // A save made with a mod and loaded without it refers to sprites this run does
                // not have. Drawing nothing is the honest outcome; indexing past the end would
                // turn a missing WAD into a crash inside the renderer, which is the last place
                // anyone would look for it.
                if (index < 0 || index >= spriteDefs.Length)
                {
                    return Missing;
                }

                return spriteDefs[index];
            }
        }



        internal class SpriteInfo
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

            /// <summary>
            /// The rotations this sprite is missing.
            ///
            /// A PWAD that adds a monster often draws the front view and forgets the
            /// rest. Vanilla Doom draws nothing for a missing rotation - the monster
            /// simply vanishes when it turns - which is worse than showing the front
            /// view from every angle. So the caller fills the gaps and reports them.
            /// </summary>
            public List<int> MissingRotations()
            {
                var missing = new List<int>();

                for (var i = 0; i < Patches.Length; i++)
                {
                    if (Patches[i] == null)
                    {
                        missing.Add(i);
                    }
                }

                return missing;
            }

            /// <summary>
            /// Fills every missing rotation with the first one that exists.
            ///
            /// Returns false when the whole set is empty, which is a different problem:
            /// there is nothing to copy from, and the frame should be dropped rather
            /// than drawn as a blank.
            /// </summary>
            public bool FillMissingRotations()
            {
                Patch source = null;

                for (var i = 0; i < Patches.Length; i++)
                {
                    if (Patches[i] != null)
                    {
                        source = Patches[i];
                        break;
                    }
                }

                if (source == null)
                {
                    return false;
                }

                for (var i = 0; i < Patches.Length; i++)
                {
                    if (Patches[i] == null)
                    {
                        Patches[i] = source;
                    }
                }

                return true;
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
