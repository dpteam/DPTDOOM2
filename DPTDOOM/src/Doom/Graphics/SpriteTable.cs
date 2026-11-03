//
// Copyright (C) 2026 DartPower Team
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
    /// <summary>
    /// The sprite names this run can draw: the stock ones first, then whatever the loaded WAD
    /// brings.
    ///
    /// Doom's original sprite list is an <c>enum</c>, which is exactly right for an engine that
    /// ships one IWAD and exactly wrong for a mod that adds a monster with its own four letters.
    /// A fixed list turned every new name into "no such sprite", so a PWAD's whole new bestiary
    /// lost its frames while the pictures sat in the WAD unread - which is what ademo1.wad showed:
    /// 683 frames dropped as unknown names the file itself contains.
    ///
    /// The table is a name list plus a lookup, grown once per load, before anything is sized from
    /// it. The <see cref="Sprite"/> enum is still used as the value type - C# enums are integers
    /// and casting one past <see cref="Sprite.Count"/> is legal - so state tables, saves and the
    /// world hash keep referring to sprites by number exactly as before, and a stock game's values
    /// do not move by one.
    /// </summary>
    public static class SpriteTable
    {
        private static readonly List<string> names = new List<string>();
        private static readonly Dictionary<string, int> indices =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        static SpriteTable()
        {
            ResetToStock();
        }

        public static int Count
        {
            get { return names.Count; }
        }

        /// <summary>
        /// Drops every name a previous load added and starts from the stock list.
        ///
        /// Called at the beginning of a load rather than at the end, because the table is read
        /// while the load is still going on: the DECORATE converter runs after the sprites are
        /// read and asks this table what a frame names. Without the reset, a process that loads
        /// two WADs in a row - the test suite does this constantly - would carry the first WAD's
        /// names into the second, and a test would pass or fail depending on what ran before it.
        /// </summary>
        public static void ResetToStock()
        {
            names.Clear();
            indices.Clear();

            for (var i = 0; i < DoomInfo.SpriteNames.Length; i++)
            {
                var name = DoomInfo.SpriteNames[i].ToString();

                // A repeated name would shift every index after it, and indices are what states
                // and saves store, so the first entry keeps the number.
                if (!indices.ContainsKey(name))
                {
                    indices.Add(name, names.Count);
                    names.Add(name);
                }
            }
        }

        /// <summary>The four letters at an index, or an empty string outside the table.</summary>
        public static string NameOf(int index)
        {
            if (index < 0 || index >= names.Count)
            {
                return "";
            }

            return names[index];
        }

        public static bool TryGetIndex(string name, out int index)
        {
            index = -1;

            if (name == null || name.Length != 4)
            {
                return false;
            }

            return indices.TryGetValue(name, out index);
        }

        /// <summary>
        /// Adds a name if it is new and returns its index, or -1 for something that is not a
        /// sprite name.
        ///
        /// Appending rather than sorting is deliberate: an index already handed out to a state
        /// table must keep pointing at the same sprite.
        /// </summary>
        public static int Register(string name)
        {
            if (name == null || name.Length != 4)
            {
                return -1;
            }

            int existing;

            if (indices.TryGetValue(name, out existing))
            {
                return existing;
            }

            existing = names.Count;
            indices.Add(name, existing);
            names.Add(name);

            return existing;
        }

        /// <summary>
        /// Adds every four-letter name this WAD uses: sprite lumps inside a section, and PNG
        /// sprites inside a PK3.
        ///
        /// Idempotent, and deliberately not paired with <see cref="ResetToStock"/>: the load resets
        /// the table once, before any name is needed, and then registers. A lookup built on its own
        /// - a unit test does this - can call this and get the names without wiping a table the
        /// load has already filled.
        /// </summary>
        public static void RegisterWad(Wad wad)
        {
            foreach (var lump in EnumerateSprites(wad))
            {
                var name = wad.LumpInfos[lump].Name;

                if (name.Length >= 4)
                {
                    Register(name.Substring(0, 4));
                }
            }

            if (wad.Graphics == null)
            {
                return;
            }

            foreach (var graphic in wad.Graphics)
            {
                var name = Pk3Graphics.ParseSpriteName(graphic.Path);

                if (name != null && name.Length >= 4)
                {
                    Register(name.Substring(0, 4));
                }
            }
        }

        /// <summary>
        /// Every lump that holds a sprite picture.
        ///
        /// Walked backwards from the end of the WAD so that a later WAD's marker pair is met first;
        /// this is the same order the two sprite lookups used before the table existed, moved here
        /// so that the names and the pictures cannot disagree about which lumps are sprites.
        /// </summary>
        public static IEnumerable<int> EnumerateSprites(Wad wad)
        {
            var spriteSection = false;

            for (var lump = wad.LumpInfos.Count - 1; lump >= 0; lump--)
            {
                var name = wad.LumpInfos[lump].Name;

                if (name.StartsWith("S"))
                {
                    if (name.EndsWith("_END"))
                    {
                        spriteSection = true;
                        continue;
                    }
                    else if (name.EndsWith("_START"))
                    {
                        spriteSection = false;
                        continue;
                    }
                }

                if (spriteSection && wad.LumpInfos[lump].Size > 0)
                {
                    yield return lump;
                }
            }
        }
    }
}